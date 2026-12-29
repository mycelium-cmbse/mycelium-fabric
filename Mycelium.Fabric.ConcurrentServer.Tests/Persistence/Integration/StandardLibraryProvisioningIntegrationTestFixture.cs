// ------------------------------------------------------------------------------------------------
//  <copyright file="StandardLibraryProvisioningIntegrationTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Integration
{
    using System;
    using System.Data.Common;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.ConcurrentServer.Extensions;
    using Mycelium.Fabric.ConcurrentServer.Hosting;
    using Mycelium.Fabric.ConcurrentServer.Library;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.SDK.Library;

    using SysML2.NET.Core.DTO.Kernel.DataTypes;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class StandardLibraryProvisioningIntegrationTestFixture
    {
        private static readonly string Release = Path.GetFileName(Directory.EnumerateDirectories(StandardLibraryProvisioner.LibraryDirectory).Single());

        private static readonly Guid RealId = Guid.Parse("14c0aa22-5489-59b5-b438-ded26e83ba31");

        private ServiceProvider services;

        private StandardLibraryCatalog catalog;

        private FakeLogger<StandardLibraryProvisioner> logger;

        private StandardLibraryProvisioner provisioner;

        private int firstProvisionedCount;

        [OneTimeSetUp]
        public async Task OneTimeSetUp()
        {
            this.services = new ServiceCollection()
                .AddSingleton<DbDataSource>(PostgreSqlTestHost.DataSource)
                .AddLogging()
                .AddFakeLogging()
                .AddRequiredServices()
                .AddCoreDataAccess()
                .AddCoreDataServices()
                .AddPimServices()
                .AddStandardLibraries()
                .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

            this.catalog = new StandardLibraryCatalog();
            this.logger = new FakeLogger<StandardLibraryProvisioner>();

            this.provisioner = new StandardLibraryProvisioner(this.services.GetRequiredService<IServiceScopeFactory>(),
                this.services.GetRequiredService<IStandardLibraryReader>(), this.catalog, this.logger);

            this.firstProvisionedCount = await this.provisioner.ProvisionAsync(CancellationToken.None);
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.services.DisposeAsync();
        }

        [Test]
        public async Task VerifyProvisionAsync()
        {
            var failures = this.logger.Collector.GetSnapshot().Where(record => record.Level >= LogLevel.Warning).Select(record => record.Message);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failures, Is.Empty);
                Assert.That(this.firstProvisionedCount, Is.EqualTo(this.catalog.Projects.Count));
            }

            var kernelLibraries = this.catalog.GetProject(StandardLibraryNames.KernelLibraries);
            var systemsLibrary = this.catalog.GetProject(StandardLibraryNames.SystemsLibrary);

            foreach (var library in this.catalog.Projects)
            {
                await using var scope = this.services.CreateAsyncScope();
                using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(library.Id);

                var project = await scope.ServiceProvider.GetRequiredService<IProjectService>().GetProjectByIdAsync(library.Id, CancellationToken.None);
                var tagged = await scope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>()
                    .GetTaggedCommitAsync(library.Id, library.QueryTagId(Release), CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(project.Value.Name, Is.EqualTo(library.Name));
                    Assert.That(project.Value.DefaultBranch, Is.EqualTo(library.DefaultBranchId));
                    Assert.That(tagged.Value.Id, Is.EqualTo(library.QueryCommitId(Release)));
                }
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await this.UsedCommitIdsAsync(kernelLibraries), Is.Empty);
                Assert.That(await this.UsedCommitIdsAsync(systemsLibrary), Is.EqualTo([kernelLibraries.QueryCommitId(Release)]));
            }

            await using (var scope = this.services.CreateAsyncScope())
            {
                using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(kernelLibraries.Id);

                var commit = await scope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>().CreateCommitAsync(
                    [new DataVersion { Payload = new Namespace { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString() } }], null,
                    new Commit { OwningProject = kernelLibraries.Id }, CancellationToken.None);

                var deletion = await scope.ServiceProvider.GetRequiredService<IProjectService>().DeleteProjectAsync(kernelLibraries.Id, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(commit.FirstError.Type, Is.EqualTo(ErrorType.Forbidden));
                    Assert.That(deletion.FirstError.Type, Is.EqualTo(ErrorType.Forbidden));
                }
            }

            Assert.That(await this.provisioner.ProvisionAsync(CancellationToken.None), Is.Zero);
        }

        [Test]
        public async Task CreateCommitAsync_VersioningALibraryElementInAUsingProject_IsRefused()
        {
            var kernelLibraries = this.catalog.GetProject(StandardLibraryNames.KernelLibraries);
            var systemsLibrary = this.catalog.GetProject(StandardLibraryNames.SystemsLibrary);

            await using var scope = this.services.CreateAsyncScope();

            var project = await scope.ServiceProvider.GetRequiredService<IProjectService>()
                .CreateProjectAsync(new Project { Name = $"library user {Guid.NewGuid()}" }, CancellationToken.None);

            using (scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(project.Value.Id))
            {
                var usage = await scope.ServiceProvider.GetRequiredService<IProjectUsageService>().CreateProjectUsageAsync(project.Value.Id, null,
                    new ProjectUsage { UsedProjectCommit = systemsLibrary.QueryCommitId(Release) }, CancellationToken.None);

                Assert.That(usage.IsError, Is.False, () => usage.FirstError.Description);

                var shadowing = new DataType { Id = RealId, ElementId = RealId.ToString(), DeclaredName = "Real" };

                var shadowed = await scope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>().CreateCommitAsync(
                    [new DataVersion { Payload = shadowing }], null, new Commit { OwningProject = project.Value.Id }, CancellationToken.None);

                Assert.That(shadowed.Errors.Select(error => error.Code), Does.Contain("dataVersion.identity.project"));
            }

            using (scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(kernelLibraries.Id))
            {
                var real = await scope.ServiceProvider.GetRequiredService<IElementNavigationService>()
                    .GetElementByIdAsync(kernelLibraries.Id, kernelLibraries.QueryCommitId(Release), RealId, CancellationToken.None);

                Assert.That(real.Value.OwningRelationship, Is.Not.Null);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DependingOnAKernelTypeThroughTheSystemsLibrary_ResolvesTheUsedProjectsTransitively()
        {
            var systemsLibrary = this.catalog.GetProject(StandardLibraryNames.SystemsLibrary);

            var throughSystems = await this.CommitDependingOnRealAsync(systemsLibrary.QueryCommitId(Release));
            var withoutUsage = await this.CommitDependingOnRealAsync(null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(throughSystems.IsError, Is.False, () => throughSystems.FirstError.Description);
                Assert.That(withoutUsage.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(withoutUsage.Errors.Select(error => error.Description), Has.Some.Contains(RealId.ToString()));
            }
        }

        private async Task<ErrorOr<Commit>> CommitDependingOnRealAsync(Guid? usedCommitId)
        {
            await using var scope = this.services.CreateAsyncScope();

            var project = await scope.ServiceProvider.GetRequiredService<IProjectService>()
                .CreateProjectAsync(new Project { Name = $"library user {Guid.NewGuid()}" }, CancellationToken.None);

            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(project.Value.Id);

            if (usedCommitId.HasValue)
            {
                var usage = await scope.ServiceProvider.GetRequiredService<IProjectUsageService>()
                    .CreateProjectUsageAsync(project.Value.Id, null, new ProjectUsage { UsedProjectCommit = usedCommitId.Value }, CancellationToken.None);

                Assert.That(usage.IsError, Is.False, () => usage.FirstError.Description);
            }

            var client = new Namespace { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString() };

            var dependency = new Dependency
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = client.Id, Client = [client.Id], Supplier = [RealId]
            };

            client.OwnedRelationship.Add(dependency.Id);

            return await scope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>().CreateCommitAsync(
                [new DataVersion { Payload = client }, new DataVersion { Payload = dependency }], null, new Commit { OwningProject = project.Value.Id },
                CancellationToken.None);
        }

        private async Task<Guid[]> UsedCommitIdsAsync(StandardLibraryProject library)
        {
            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(library.Id);

            var usages = await scope.ServiceProvider.GetRequiredService<IProjectUsageService>()
                .GetProjectUsagesAsync(library.Id, library.QueryCommitId(Release), new QueryParameters(), CancellationToken.None);

            Assert.That(usages.IsError, Is.False, () => usages.FirstError.Description);

            return [.. usages.Value.Records.Select(usage => usage.UsedProjectCommit)];
        }
    }
}
