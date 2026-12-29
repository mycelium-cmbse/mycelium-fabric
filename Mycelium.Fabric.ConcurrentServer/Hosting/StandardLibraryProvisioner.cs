// ------------------------------------------------------------------------------------------------
//  <copyright file="StandardLibraryProvisioner.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Hosting
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Library;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.SDK.Library;

    using SysML2.NET.Common;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Provisions, outside any request, every standard library release shipped under <see cref="LibraryDirectory"/> that the database does not hold yet:
    /// each library project of a release is created, committed and tagged in one transaction, after the library projects it uses.
    /// </summary>
    /// <remarks>
    /// A release folder is read only when a library project lacks the tag of its release, so a provisioned database never reads it again.
    /// </remarks>
    public class StandardLibraryProvisioner : BackgroundService
    {
        /// <summary>
        /// The folder, under the folder of the application, that holds one folder per standard library release, named as the release.
        /// </summary>
        public const string LibraryFolder = "Resources/StandardLibrary";

        /// <summary>
        /// The prefix that, followed by the name of the used library, names the project usage of a library project in its own name space.
        /// </summary>
        private const string UsageNamePrefix = "usage/";

        /// <summary>
        /// The host <see cref="Actor"/> the provisioning acts as, the only one the standard library projects accept changes from.
        /// </summary>
        private static readonly Actor HostActor = new(nameof(StandardLibraryProvisioner), ActorKind.Host);

        /// <summary>
        /// Initializes a new instance of the <see cref="StandardLibraryProvisioner"/> class.
        /// </summary>
        /// <param name="scopeFactory">The <see cref="IServiceScopeFactory"/> that gives each library project its own scope and transaction.</param>
        /// <param name="reader">The <see cref="IStandardLibraryReader"/> that reads a release folder.</param>
        /// <param name="catalog">The <see cref="IStandardLibraryCatalog"/> of the library projects.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that records the provisioned and failed library projects.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public StandardLibraryProvisioner(IServiceScopeFactory scopeFactory, IStandardLibraryReader reader, IStandardLibraryCatalog catalog,
            ILogger<StandardLibraryProvisioner> logger)
        {
            this.ScopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            this.Reader = reader ?? throw new ArgumentNullException(nameof(reader));
            this.Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the folder that holds one folder per standard library release, named as the release.
        /// </summary>
        public static string LibraryDirectory => Path.Combine(AppContext.BaseDirectory, LibraryFolder);

        /// <summary>
        /// Gets the <see cref="IStandardLibraryCatalog"/> of the library projects.
        /// </summary>
        private IStandardLibraryCatalog Catalog { get; }

        /// <summary>
        /// Gets the <see cref="ILogger{TCategoryName}"/> that records the provisioned and failed library projects.
        /// </summary>
        private ILogger<StandardLibraryProvisioner> Logger { get; }

        /// <summary>
        /// Gets the <see cref="IStandardLibraryReader"/> that reads a release folder.
        /// </summary>
        private IStandardLibraryReader Reader { get; }

        /// <summary>
        /// Gets the <see cref="IServiceScopeFactory"/> that gives each library project its own scope and transaction.
        /// </summary>
        private IServiceScopeFactory ScopeFactory { get; }

        /// <summary>
        /// Provisions every release under <see cref="LibraryDirectory"/>, in release order, stopping a release at its first library project that fails.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the provisioning.</param>
        /// <returns>The number of library projects provisioned.</returns>
        public async Task<int> ProvisionAsync(CancellationToken cancellationToken)
        {
            if (!Directory.Exists(LibraryDirectory))
            {
                if (this.Logger.IsEnabled(LogLevel.Warning))
                {
                    this.Logger.LogWarning("No standard library release is shipped under {LibraryFolder}", LibraryFolder);
                }

                return 0;
            }

            var provisionedCount = 0;

            foreach (var releaseDirectory in Directory.EnumerateDirectories(LibraryDirectory).Order(StringComparer.Ordinal))
            {
                provisionedCount += await this.ProvisionReleaseAsync(releaseDirectory, cancellationToken);
            }

            return provisionedCount;
        }

        /// <summary>
        /// Assembles the element graphs of every standard library of the latest release shipped, which the server then keeps for its lifetime.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The number of library graphs warmed up.</returns>
        public async Task<int> WarmUpAsync(CancellationToken cancellationToken)
        {
            var release = Directory.Exists(LibraryDirectory)
                ? Directory.EnumerateDirectories(LibraryDirectory).Select(Path.GetFileName).Order(StringComparer.Ordinal).LastOrDefault()
                : null;

            if (release == null)
            {
                return 0;
            }

            await using var scope = this.ScopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var opened = await services.GetRequiredService<IDatabaseHandler>().BeginTransactionAsync(TransactionMode.ReadOnly, cancellationToken);

            if (opened.IsError)
            {
                this.LogWarmUpFailure(release, opened.Errors);
                return 0;
            }

            await using var transactionScope = opened.Value;
            var graphProvider = services.GetRequiredService<IElementGraphProvider>();
            List<LibraryGraph> graphs = [];

            foreach (var project in this.Catalog.Projects)
            {
                var graph = await graphProvider.WarmUpAsync(transactionScope.Transaction, project.QueryCommitId(release), cancellationToken);

                if (graph.IsError)
                {
                    this.LogWarmUpFailure(release, graph.Errors);
                    return graphs.Count;
                }

                graphs.Add(graph.Value);
            }

            var completed = await transactionScope.CommitAsync(cancellationToken);

            if (completed.IsError)
            {
                this.LogWarmUpFailure(release, completed.Errors);
            }
            else if (this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation("Warmed up the element graphs of {LibraryCount} standard libraries of release {Release} with {ElementCount} elements",
                    graphs.Count, release, graphs.Sum(graph => graph.Size));
            }

            return graphs.Count;
        }

        /// <summary>
        /// Provisions the standard library releases once, then warms up the graphs of the latest one, logging each failure and leaving the host running.
        /// </summary>
        /// <param name="stoppingToken">The <see cref="CancellationToken"/> that signals the host stops.</param>
        /// <returns>A <see cref="Task"/> that completes when the warm-up ends.</returns>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await this.ProvisionAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                if (this.Logger.IsEnabled(LogLevel.Error))
                {
                    this.Logger.LogError(exception, "Provisioning the standard libraries failed");
                }
            }

            try
            {
                await this.WarmUpAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                if (this.Logger.IsEnabled(LogLevel.Error))
                {
                    this.Logger.LogError(exception, "Warming up the element graphs of the standard libraries failed");
                }
            }
        }

        /// <summary>
        /// Logs why the graphs of a standard library release could not be warmed up.
        /// </summary>
        /// <param name="release">The release.</param>
        /// <param name="errors">The errors.</param>
        private void LogWarmUpFailure(string release, List<Error> errors)
        {
            if (this.Logger.IsEnabled(LogLevel.Error))
            {
                this.Logger.LogError("Warming up the element graphs of standard library release {Release} failed with {ErrorCodes}: {ErrorDescriptions}", release,
                    string.Join(", ", errors.Select(error => error.Code)), string.Join(" ", errors.Select(error => error.Description)));
            }
        }

        /// <summary>
        /// Gives the change that commits the content of a library project: its elements, and a project usage of each library project it uses, at the
        /// commit of the same release.
        /// </summary>
        /// <param name="content">The <see cref="StandardLibraryContent"/> of the library project.</param>
        /// <param name="release">The release.</param>
        /// <returns>The <see cref="DataVersion"/>s of the change.</returns>
        private static List<DataVersion> ChangeOf(StandardLibraryContent content, string release)
        {
            var usages = content.UsedProjects.Select(used => new ProjectUsage
            {
                Id = content.Project.Id.CreateNameBasedUuid(UsageNamePrefix + used.Name),
                UsedProject = used.Id,
                UsedProjectCommit = used.QueryCommitId(release)
            });

            return [.. content.Elements.Cast<IData>().Concat(usages).Select(data => new DataVersion { Payload = data })];
        }

        /// <summary>
        /// Provisions the library projects of a release that lack its tag.
        /// </summary>
        /// <param name="releaseDirectory">The folder of the release.</param>
        /// <param name="release">The release.</param>
        /// <param name="unprovisioned">The identifiers of the library projects without the tag of <paramref name="release"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The number of library projects provisioned.</returns>
        private async Task<int> ProvisionLibrariesAsync(string releaseDirectory, string release, HashSet<Guid> unprovisioned, CancellationToken cancellationToken)
        {
            var provisionedCount = 0;

            foreach (var content in this.Reader.Read(releaseDirectory).Where(content => unprovisioned.Contains(content.Project.Id)))
            {
                var commit = await this.ProvisionLibraryAsync(content, release, cancellationToken);

                if (commit.IsError)
                {
                    if (this.Logger.IsEnabled(LogLevel.Error))
                    {
                        this.Logger.LogError("Provisioning release {Release} of standard library {LibraryName} failed with {ErrorCodes}: {ErrorDescriptions}", release,
                            content.Project.Name, string.Join(", ", commit.Errors.Select(error => error.Code)), string.Join(" ", commit.Errors.Select(error => error.Description)));
                    }

                    return provisionedCount;
                }

                provisionedCount++;

                if (this.Logger.IsEnabled(LogLevel.Information))
                {
                    this.Logger.LogInformation(
                        "Provisioned release {Release} of standard library {LibraryName} as commit {CommitId} of project {ProjectId} with {VersionCount} versions", release,
                        content.Project.Name, commit.Value.Id, content.Project.Id, commit.Value.Change.Count);
                }
            }

            return provisionedCount;
        }

        /// <summary>
        /// Creates, commits and tags one library project of a release, in a transaction of its own.
        /// </summary>
        /// <param name="content">The <see cref="StandardLibraryContent"/> of the library project.</param>
        /// <param name="release">The release.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The commit of the release, or the errors that prevented provisioning it.</returns>
        private async Task<ErrorOr<Commit>> ProvisionLibraryAsync(StandardLibraryContent content, string release, CancellationToken cancellationToken)
        {
            await using var scope = this.ScopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var actor = services.GetRequiredService<IActorScope>().Enter(HostActor);

            var opened = await services.GetRequiredService<IDatabaseHandler>().BeginTransactionAsync(TransactionMode.ReadWrite, cancellationToken);

            if (opened.IsError)
            {
                return opened.Errors;
            }

            await using var transactionScope = opened.Value;

            var project = await services.GetRequiredService<IProjectService>().ProvisionStandardLibraryProjectAsync(content.Project, cancellationToken);

            var commit = project.IsError
                ? project.Errors
                : await services.GetRequiredService<IProjectDataVersioningService>()
                    .ProvisionStandardLibraryReleaseAsync(content.Project, release, ChangeOf(content, release), cancellationToken);

            if (commit.IsError)
            {
                var rollback = await transactionScope.RollbackAsync(cancellationToken);

                return rollback.IsError ? commit.Errors.Concat(rollback.Errors).ToList() : commit;
            }

            var committed = await transactionScope.CommitAsync(cancellationToken);

            return committed.IsError ? committed.Errors : commit;
        }

        /// <summary>
        /// Provisions the library projects of a release that lack its tag, reading the release folder only when one does.
        /// </summary>
        /// <param name="releaseDirectory">The folder of the release, named as the release.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The number of library projects provisioned.</returns>
        private async Task<int> ProvisionReleaseAsync(string releaseDirectory, CancellationToken cancellationToken)
        {
            var release = Path.GetFileName(releaseDirectory);
            var unprovisioned = await this.QueryUnprovisionedAsync(release, cancellationToken);

            if (unprovisioned.IsError)
            {
                if (this.Logger.IsEnabled(LogLevel.Error))
                {
                    this.Logger.LogError("Reading the tags of standard library release {Release} failed with {ErrorCodes}: {ErrorDescriptions}", release,
                        string.Join(", ", unprovisioned.Errors.Select(error => error.Code)), string.Join(" ", unprovisioned.Errors.Select(error => error.Description)));
                }

                return 0;
            }

            return unprovisioned.Value.Count == 0 ? 0 : await this.ProvisionLibrariesAsync(releaseDirectory, release, unprovisioned.Value, cancellationToken);
        }

        /// <summary>
        /// Gives the library projects that lack the tag of a release.
        /// </summary>
        /// <param name="release">The release.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The identifiers of the library projects without the tag of <paramref name="release"/>, or the errors that prevented reading the tags.</returns>
        private async Task<ErrorOr<HashSet<Guid>>> QueryUnprovisionedAsync(string release, CancellationToken cancellationToken)
        {
            await using var scope = this.ScopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;

            var opened = await services.GetRequiredService<IDatabaseHandler>().BeginTransactionAsync(TransactionMode.ReadOnly, cancellationToken);

            if (opened.IsError)
            {
                return opened.Errors;
            }

            await using var transactionScope = opened.Value;
            var tagRepository = services.GetRequiredService<ITagRepository>();
            HashSet<Guid> unprovisioned = [];

            foreach (var project in this.Catalog.Projects)
            {
                var tag = await tagRepository.ReadByIdAsync(transactionScope.Transaction, project.QueryTagId(release), cancellationToken);

                if (tag.IsError && tag.FirstError.Type != ErrorType.NotFound)
                {
                    return tag.Errors;
                }

                if (tag.IsError)
                {
                    unprovisioned.Add(project.Id);
                }
            }

            var completed = await transactionScope.CommitAsync(cancellationToken);

            return completed.IsError ? completed.Errors : unprovisioned;
        }
    }
}
