// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphProvider.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Caching.Memory;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.SDK.Library;

    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    using ZiggyCreatures.Caching.Fusion;

    /// <summary>
    /// Provides the <see cref="ElementGraph"/> of a commit from a cache shared by every request, layered on the <see cref="LibraryGraph"/>s of its used
    /// commits, each assembled once however many requests ask for it at the same time.
    /// </summary>
    /// <remarks>
    /// The graphs of the standard library commits are kept in the <see cref="ILibraryGraphRegistry"/>, warmed up at startup or on first use, and those
    /// of the other used commits are layered on them. A commit is immutable, so a cached graph needs no invalidation. The factories read through the
    /// transaction of the request that runs them, so neither may outlive that request: no factory timeout, eager refresh or fail-safe is enabled on the cache.
    /// </remarks>
    public sealed class ElementGraphProvider : IElementGraphProvider
    {
        /// <summary>
        /// The name of the <see cref="IFusionCache"/> of the graphs.
        /// </summary>
        public const string CacheName = "ElementGraph";

        /// <summary>
        /// The prefix of the cache key of the combined <see cref="LibraryGraph"/> of a set of standard library commits.
        /// </summary>
        private const string CombinedKeyPrefix = "combined:";

        /// <summary>
        /// The prefix of the cache key of the <see cref="ElementGraph"/> of a commit.
        /// </summary>
        private const string CommitKeyPrefix = "commit:";

        /// <summary>
        /// The prefix of the cache key of the <see cref="LibraryGraph"/> of a set of used commits.
        /// </summary>
        private const string LibraryKeyPrefix = "library:";

        /// <summary>
        /// Initializes a new instance of the <see cref="ElementGraphProvider"/> class.
        /// </summary>
        /// <param name="dataRepository">The <see cref="IDataRepository"/> the elements and project usages are read from.</param>
        /// <param name="cache">The <see cref="IFusionCache"/> of the graphs.</param>
        /// <param name="registry">The <see cref="ILibraryGraphRegistry"/> of the standard library graphs.</param>
        /// <param name="catalog">The <see cref="IStandardLibraryCatalog"/> that tells the standard library projects.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that records the assembled graphs.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public ElementGraphProvider(IDataRepository dataRepository, [FromKeyedServices(CacheName)] IFusionCache cache, ILibraryGraphRegistry registry,
            IStandardLibraryCatalog catalog, ILogger<ElementGraphProvider> logger)
        {
            this.DataRepository = dataRepository ?? throw new ArgumentNullException(nameof(dataRepository));
            this.Cache = cache ?? throw new ArgumentNullException(nameof(cache));
            this.Registry = registry ?? throw new ArgumentNullException(nameof(registry));
            this.LibraryProjectIds = [.. (catalog ?? throw new ArgumentNullException(nameof(catalog))).Projects.Select(project => project.Id)];
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the <see cref="IFusionCache"/> of the graphs.
        /// </summary>
        private IFusionCache Cache { get; }

        /// <summary>
        /// Gets the <see cref="IDataRepository"/> the elements and project usages are read from.
        /// </summary>
        private IDataRepository DataRepository { get; }

        /// <summary>
        /// Gets the identifiers of the standard library projects.
        /// </summary>
        private HashSet<Guid> LibraryProjectIds { get; }

        /// <summary>
        /// Gets the <see cref="ILogger{TCategoryName}"/> that records the assembled graphs.
        /// </summary>
        private ILogger<ElementGraphProvider> Logger { get; }

        /// <summary>
        /// Gets the <see cref="ILibraryGraphRegistry"/> of the standard library graphs.
        /// </summary>
        private ILibraryGraphRegistry Registry { get; }

        /// <summary>
        /// Gets the graph of a commit, assembling it when it is not cached yet.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project of the request.</param>
        /// <param name="commitId">The identifier of the commit, which the caller has verified to belong to the project of the request.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented reading or assembling it.</returns>
        /// <remarks>
        /// The graph of a standard library commit is a view of its registered <see cref="LibraryGraph"/>, so the library is never held twice.
        /// </remarks>
        public async Task<ErrorOr<ElementGraph>> GetAsync(IDataStoreTransaction transaction, Guid projectId, Guid commitId, CancellationToken cancellationToken)
        {
            if (this.LibraryProjectIds.Contains(projectId))
            {
                var library = await this.WarmUpAsync(transaction, commitId, cancellationToken);

                return library.Then(ElementGraph.FromLibrary);
            }

            return await this.Cache.GetOrSetAsync<ErrorOr<ElementGraph>>($"{CommitKeyPrefix}{commitId}", async (context, token) =>
            {
                var graph = await this.AssembleAsync(transaction, commitId, token);
                Admit(context.Options, graph.IsError, graph.IsError ? 0 : graph.Value.Size, CacheItemPriority.Normal);

                return graph;
            }, token: cancellationToken);
        }

        /// <summary>
        /// Assembles the graph of a standard library commit over those of the libraries it uses, and keeps it in the <see cref="ILibraryGraphRegistry"/>.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="libraryCommitId">The identifier of the library commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The registered graph, or the errors that prevented reading or assembling it.</returns>
        public Task<ErrorOr<LibraryGraph>> WarmUpAsync(IDataStoreTransaction transaction, Guid libraryCommitId, CancellationToken cancellationToken)
        {
            return this.GetLibraryCommitAsync(transaction, libraryCommitId, [], cancellationToken);
        }

        /// <summary>
        /// Sets how an assembled graph enters the cache: by its size, or not at all when it failed so that the next request tries again.
        /// </summary>
        /// <param name="options">The <see cref="FusionCacheEntryOptions"/> of the entry.</param>
        /// <param name="isError">Whether reading or assembling the graph failed.</param>
        /// <param name="size">The number of POCOs of the graph.</param>
        /// <param name="priority">The <see cref="CacheItemPriority"/> of the entry when the cache is compacted.</param>
        private static void Admit(FusionCacheEntryOptions options, bool isError, long size, CacheItemPriority priority)
        {
            options.SetSkipMemoryCacheWrite(isError);
            options.Size = size;
            options.Priority = priority;
        }

        /// <summary>
        /// Reads and assembles the graph of a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented reading or assembling it.</returns>
        /// <remarks>
        /// A commit that holds an element of its used commits in a version of its own is assembled together with them, since the shared graph must not change.
        /// </remarks>
        private async Task<ErrorOr<ElementGraph>> AssembleAsync(IDataStoreTransaction transaction, Guid commitId, CancellationToken cancellationToken)
        {
            var commitElements = await this.ReadElementsAsync(transaction, commitId, cancellationToken);

            if (commitElements.IsError)
            {
                return commitElements.Errors;
            }

            var usages = await this.ReadUsagesAsync(transaction, commitId, cancellationToken);

            if (usages.IsError)
            {
                return usages.Errors;
            }

            List<Guid> usedCommitIds = [.. usages.Value.Select(usage => usage.UsedProjectCommit)];
            var library = await this.GetLibraryAsync(transaction, usages.Value, cancellationToken);

            if (library.IsError)
            {
                return library.Errors;
            }

            ErrorOr<ElementGraph> graph;

            if (library.Value.HoldsAny(commitElements.Value))
            {
                var usedElements = await this.ReadUsedElementsAsync(transaction, usedCommitIds, cancellationToken);
                graph = usedElements.IsError ? usedElements.Errors : ElementGraph.Assemble(commitId, commitElements.Value, usedCommitIds, usedElements.Value);
            }
            else
            {
                graph = ElementGraph.Assemble(commitId, commitElements.Value, library.Value);
            }

            if (!graph.IsError && this.Logger.IsEnabled(LogLevel.Debug))
            {
                this.Logger.LogDebug("Element graph of commit {CommitId} assembled from {ElementCount} elements over {UsedElementCount} elements of {UsedCommitCount} used commits",
                    commitId, commitElements.Value.Count, library.Value.ElementCount, usedCommitIds.Count);
            }

            return graph;
        }

        /// <summary>
        /// Gets the shared graph of used commits: the combined registered graphs of the used standard libraries, warmed up when they are not yet, with the
        /// other used commits layered on them in a cached graph.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="usages">The project usages that pin the used commits, in the order their elements take precedence.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented reading or assembling it.</returns>
        /// <remarks>
        /// The cached graph is compacted after the commit graphs, which hold POCOs of it and would keep it in memory after its eviction.
        /// </remarks>
        private async Task<ErrorOr<LibraryGraph>> GetLibraryAsync(IDataStoreTransaction transaction, List<ProjectUsage> usages, CancellationToken cancellationToken)
        {
            List<LibraryGraph> libraries = [];

            foreach (var usage in usages.Where(usage => this.LibraryProjectIds.Contains(usage.UsedProject)))
            {
                var library = await this.WarmUpAsync(transaction, usage.UsedProjectCommit, cancellationToken);

                if (library.IsError)
                {
                    return library.Errors;
                }

                libraries.Add(library.Value);
            }

            var warmed = this.CombineLibraries(libraries, cancellationToken);
            List<Guid> usedCommitIds = [.. usages.Select(usage => usage.UsedProjectCommit)];
            List<Guid> unwarmedCommitIds = [.. usedCommitIds.Where(usedCommitId => !warmed.CommitIds.Contains(usedCommitId))];

            if (unwarmedCommitIds.Count == 0)
            {
                return warmed;
            }

            return await this.Cache.GetOrSetAsync<ErrorOr<LibraryGraph>>($"{LibraryKeyPrefix}{string.Join(',', usedCommitIds)}", async (context, token) =>
            {
                var library = await this.AssembleLibraryAsync(transaction, unwarmedCommitIds, warmed, token);
                Admit(context.Options, library.IsError, library.IsError ? 0 : library.Value.Size, CacheItemPriority.High);

                return library;
            }, token: cancellationToken);
        }

        /// <summary>
        /// Reads and assembles the graph of used commits on the graph of warmed libraries, or together with them when a used commit holds one of their elements.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="usedCommitIds">The identifiers of the used commits that are not warmed, in the order their elements take precedence.</param>
        /// <param name="warmed">The combined <see cref="LibraryGraph"/> of the warmed libraries.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented reading or assembling it.</returns>
        private async Task<ErrorOr<LibraryGraph>> AssembleLibraryAsync(IDataStoreTransaction transaction, List<Guid> usedCommitIds, LibraryGraph warmed,
            CancellationToken cancellationToken)
        {
            var usedElements = await this.ReadUsedElementsAsync(transaction, usedCommitIds, cancellationToken);

            if (usedElements.IsError || !warmed.HoldsAny(usedElements.Value))
            {
                return usedElements.IsError ? usedElements.Errors : LibraryGraph.Assemble(usedCommitIds, usedElements.Value, warmed);
            }

            var warmedElements = await this.ReadUsedElementsAsync(transaction, warmed.CommitIds, cancellationToken);

            return warmedElements.IsError
                ? warmedElements.Errors
                : LibraryGraph.Assemble([.. usedCommitIds, .. warmed.CommitIds], usedElements.Value.Concat(warmedElements.Value), LibraryGraph.Empty);
        }

        /// <summary>
        /// Combines the registered graphs of the used standard libraries, in a cached graph when none of them covers the others.
        /// </summary>
        /// <param name="libraries">The graphs, in the order their elements take precedence.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph of all their commits.</returns>
        /// <remarks>
        /// A combined graph assembles no POCO but indexes those of every library, so it is sized by its <see cref="LibraryGraph.ElementCount"/>.
        /// </remarks>
        private LibraryGraph CombineLibraries(List<LibraryGraph> libraries, CancellationToken cancellationToken)
        {
            var covering = LibraryGraph.FindCovering(libraries);

            if (covering != null)
            {
                return covering;
            }

            var key = $"{CombinedKeyPrefix}{string.Join(',', libraries.SelectMany(library => library.CommitIds).Distinct())}";

            return this.Cache.GetOrSet<LibraryGraph>(key, (context, _) =>
            {
                var combined = LibraryGraph.Combine(libraries);
                Admit(context.Options, false, combined.ElementCount, CacheItemPriority.High);

                return combined;
            }, token: cancellationToken);
        }

        /// <summary>
        /// Gets the registered graph of a standard library commit, registering those of the libraries it uses first when it is not registered yet.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="libraryCommitId">The identifier of the library commit.</param>
        /// <param name="pendingCommitIds">The identifiers of the library commits whose used libraries are being registered.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The registered graph, or the errors that prevented reading or assembling it.</returns>
        /// <remarks>
        /// The used libraries are registered before the warm-up of the commit starts, so that no warm-up waits for another.
        /// </remarks>
        private async Task<ErrorOr<LibraryGraph>> GetLibraryCommitAsync(IDataStoreTransaction transaction, Guid libraryCommitId, HashSet<Guid> pendingCommitIds,
            CancellationToken cancellationToken)
        {
            if (this.Registry.TryGet(libraryCommitId, out var registered))
            {
                return registered;
            }

            if (!pendingCommitIds.Add(libraryCommitId))
            {
                return Error.Unexpected("elementGraph.usageCycle", $"The library commit {libraryCommitId} uses itself through its project usages.");
            }

            var usages = await this.DataRepository.ReadAsync<ProjectUsage>(transaction, libraryCommitId, new QueryParameters(), cancellationToken);

            if (usages.IsError)
            {
                return usages.Errors;
            }

            List<LibraryGraph> usedGraphs = [];

            foreach (var usedCommitId in usages.Value.Records.Select(usage => usage.UsedProjectCommit).Distinct())
            {
                var used = await this.GetLibraryCommitAsync(transaction, usedCommitId, pendingCommitIds, cancellationToken);

                if (used.IsError)
                {
                    return used.Errors;
                }

                usedGraphs.Add(used.Value);
            }

            return await this.Registry.GetOrWarmUpAsync(libraryCommitId, token => this.AssembleLibraryCommitAsync(transaction, libraryCommitId, usedGraphs, token),
                cancellationToken);
        }

        /// <summary>
        /// Reads and assembles the graph of a standard library commit over the registered graphs of the libraries it uses.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="libraryCommitId">The identifier of the library commit.</param>
        /// <param name="usedGraphs">The registered graphs of the libraries it uses, in the order their elements take precedence.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented reading or assembling it.</returns>
        private async Task<ErrorOr<LibraryGraph>> AssembleLibraryCommitAsync(IDataStoreTransaction transaction, Guid libraryCommitId, List<LibraryGraph> usedGraphs,
            CancellationToken cancellationToken)
        {
            var elements = await this.ReadElementsAsync(transaction, libraryCommitId, cancellationToken);

            if (elements.IsError)
            {
                return elements.Errors;
            }

            var library = LibraryGraph.Assemble([libraryCommitId], elements.Value, LibraryGraph.Combine(usedGraphs));

            if (!library.IsError && this.Logger.IsEnabled(LogLevel.Debug))
            {
                this.Logger.LogDebug("Element graph of standard library commit {CommitId} assembled from {ElementCount} elements over {UsedElementCount} elements",
                    libraryCommitId, library.Value.Size, library.Value.ElementCount - library.Value.Size);
            }

            return library;
        }

        /// <summary>
        /// Reads every element of a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The elements, or the errors that prevented reading them.</returns>
        private async Task<ErrorOr<IReadOnlyList<IElement>>> ReadElementsAsync(IDataStoreTransaction transaction, Guid commitId, CancellationToken cancellationToken)
        {
            var elements = await this.DataRepository.ReadAsync<IElement>(transaction, commitId, new QueryParameters(), cancellationToken);

            return elements.Then(page => page.Records);
        }

        /// <summary>
        /// Reads the project usages that pin the used commits, directly or through the usages at a used commit, level by level and each commit once.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The usage that first pins each used commit, in the order their elements take precedence, or the errors that prevented reading them.</returns>
        private async Task<ErrorOr<List<ProjectUsage>>> ReadUsagesAsync(IDataStoreTransaction transaction, Guid commitId, CancellationToken cancellationToken)
        {
            HashSet<Guid> visitedCommitIds = [commitId];
            List<ProjectUsage> usedCommits = [];
            List<Guid> level = [commitId];

            while (level.Count > 0)
            {
                List<ProjectUsage> nextLevel = [];

                foreach (var levelCommitId in level)
                {
                    var usages = await this.DataRepository.ReadAsync<ProjectUsage>(transaction, levelCommitId, new QueryParameters(), cancellationToken);

                    if (usages.IsError)
                    {
                        return usages.Errors;
                    }

                    nextLevel.AddRange(usages.Value.Records.Where(usage => visitedCommitIds.Add(usage.UsedProjectCommit)));
                }

                usedCommits.AddRange(nextLevel);
                level = [.. nextLevel.Select(usage => usage.UsedProjectCommit)];
            }

            return usedCommits;
        }

        /// <summary>
        /// Reads every element of used commits.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="usedCommitIds">The identifiers of the used commits, in the order their elements take precedence.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The elements, in the order of <paramref name="usedCommitIds"/>, or the errors that prevented reading them.</returns>
        private async Task<ErrorOr<List<IElement>>> ReadUsedElementsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> usedCommitIds, CancellationToken cancellationToken)
        {
            List<IElement> usedElements = [];

            foreach (var usedCommitId in usedCommitIds)
            {
                var elements = await this.ReadElementsAsync(transaction, usedCommitId, cancellationToken);

                if (elements.IsError)
                {
                    return elements.Errors;
                }

                usedElements.AddRange(elements.Value);
            }

            return usedElements;
        }
    }
}
