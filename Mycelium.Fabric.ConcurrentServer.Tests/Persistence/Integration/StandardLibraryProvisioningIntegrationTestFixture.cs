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
    using System.Collections.Generic;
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
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.SDK.Library;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Kernel.Connectors;
    using SysML2.NET.Core.DTO.Kernel.DataTypes;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM;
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
                .AddElementGraphs()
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
        public async Task VerifyWarmUpAsync()
        {
            var warmedCount = await this.provisioner.WarmUpAsync(CancellationToken.None);
            var registry = this.services.GetRequiredService<ILibraryGraphRegistry>();
            var quantitiesAndUnits = this.catalog.GetProject(StandardLibraryNames.QuantitiesAndUnits);
            var kernelLibraries = this.catalog.GetProject(StandardLibraryNames.KernelLibraries);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(warmedCount, Is.EqualTo(this.catalog.Projects.Count));
                Assert.That(this.logger.Collector.GetSnapshot().Where(record => record.Level >= LogLevel.Warning).Select(record => record.Message), Is.Empty);
                Assert.That(this.logger.LatestRecord.Message, Does.StartWith($"Warmed up the element graphs of {this.catalog.Projects.Count} standard libraries"));
                Assert.That(registry.TryGet(quantitiesAndUnits.QueryCommitId(Release), out var quantitiesAndUnitsGraph), Is.True);
                Assert.That(quantitiesAndUnitsGraph.CommitIds, Does.Contain(kernelLibraries.QueryCommitId(Release)));
                Assert.That(quantitiesAndUnitsGraph.ElementCount, Is.GreaterThan(quantitiesAndUnitsGraph.Size));
            }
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

        [Test]
        public async Task GetRelationshipsByRelatedElementAsync_WithTheFirstEndOfASuccessionInTheSystemsLibrary_KeepsTheElementATarget()
        {
            var systemsLibrary = this.catalog.GetProject(StandardLibraryNames.SystemsLibrary);
            var start = await this.FindActionStartAsync(systemsLibrary);

            var package = new Namespace { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = "demo" };
            List<IData> payloads = [package];

            void Own(IElement owned)
            {
                var membership = new OwningMembership { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = package.Id, OwnedRelatedElement = [owned.Id] };
                owned.OwningRelationship = membership.Id;
                package.OwnedRelationship.Add(membership.Id);
                payloads.AddRange([membership, owned]);
            }

            Succession CreateSuccession(Guid firstId, Guid thenId)
            {
                var succession = new Succession { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString() };
                Own(succession);

                foreach (var referencedId in (Guid[])[firstId, thenId])
                {
                    var end = new Feature { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), IsEnd = true };
                    var endMembership = new EndFeatureMembership
                    {
                        Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = succession.Id, OwnedRelatedElement = [end.Id]
                    };
                    var reference = new ReferenceSubsetting { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = end.Id, ReferencedFeature = referencedId };

                    end.OwningRelationship = endMembership.Id;
                    end.OwnedRelationship = [reference.Id];
                    succession.OwnedRelationship.Add(endMembership.Id);
                    payloads.AddRange([endMembership, end, reference]);
                }

                return succession;
            }

            var a = new Feature { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = "a" };
            var b = new Feature { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = "b" };
            Own(a);
            Own(b);
            var fromStart = CreateSuccession(start, a.Id);
            var fromLocal = CreateSuccession(b.Id, a.Id);

            var (projectId, commit) = await this.CommitInNewProjectAsync(systemsLibrary.QueryCommitId(Release), [.. payloads]);

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(projectId);
            var navigation = scope.ServiceProvider.GetRequiredService<IElementNavigationService>();

            async Task<Guid[]> RelationshipIdsAsync(Guid elementId, Direction direction, bool excludeUsed)
            {
                var relationships = await navigation.GetRelationshipsByRelatedElementAsync(projectId, commit.Value.Id, elementId, direction, excludeUsed, new QueryParameters(),
                    CancellationToken.None);

                Assert.That(relationships.IsError, Is.False, () => relationships.FirstError.Description);

                return [.. relationships.Value.Records.Select(relationship => relationship.Id)];
            }

            var incoming = await RelationshipIdsAsync(a.Id, Direction.@in, false);
            var outgoing = await RelationshipIdsAsync(a.Id, Direction.@out, false);
            var incomingInCommit = await RelationshipIdsAsync(a.Id, Direction.@in, true);
            var fromLibraryStart = await RelationshipIdsAsync(start, Direction.@out, false);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(incoming, Is.SupersetOf([fromStart.Id, fromLocal.Id]));
                Assert.That(outgoing, Does.Not.Contain(fromStart.Id).And.Not.Contain(fromLocal.Id));
                Assert.That(incomingInCommit, Is.SupersetOf([fromStart.Id, fromLocal.Id]));
                Assert.That(fromLibraryStart, Does.Contain(fromStart.Id));
            }
        }

        [Test]
        public async Task GetElementGraphAsync_TypingAFeatureByAKernelTypeThroughTheSystemsLibrary_DerivesItsPropertiesAtEachCommit()
        {
            var systemsLibrary = this.catalog.GetProject(StandardLibraryNames.SystemsLibrary);

            var root = new Namespace { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString() };
            var packageMembership = new OwningMembership { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = root.Id };
            var package = new Namespace { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = "Vehicle", OwningRelationship = packageMembership.Id };
            var massMembership = new OwningMembership { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = package.Id };
            var mass = new Feature { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = "mass", OwningRelationship = massMembership.Id };
            var typing = new FeatureTyping { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = mass.Id, TypedFeature = mass.Id, Type = RealId };
            root.OwnedRelationship = [packageMembership.Id];
            packageMembership.OwnedRelatedElement = [package.Id];
            package.OwnedRelationship = [massMembership.Id];
            massMembership.OwnedRelatedElement = [mass.Id];
            mass.OwnedRelationship = [typing.Id];
            IElement[] elements = [root, packageMembership, package, massMembership, mass, typing];

            var (projectId, commit) = await this.CommitInNewProjectAsync(systemsLibrary.QueryCommitId(Release), [.. elements]);

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            var graph = await this.ElementGraphAsync(projectId, commit.Value.Id);
            var sameGraph = await this.ElementGraphAsync(projectId, commit.Value.Id);
            var derived = DeriveMass(graph);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(derived.type, Is.EqualTo([RealId]));
                Assert.That(derived.qualifiedName, Is.EqualTo("Vehicle::mass"));
                Assert.That(derived.owner, Is.EqualTo(package.Id));
                Assert.That(graph.CommitElementCount, Is.EqualTo(elements.Length));
                Assert.That(graph.WithDerivedProperties<IElement>([new DataType { Id = RealId }], CancellationToken.None)[0].qualifiedName, Is.EqualTo("ScalarValues::Real"));
                Assert.That(sameGraph, Is.SameAs(graph));
            }

            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(projectId);

            var commitOnly = await scope.ServiceProvider.GetRequiredService<IElementNavigationService>()
                .GetElementsAsync(projectId, commit.Value.Id, true, new QueryParameters(), CancellationToken.None);
            var derivedCommitOnly = graph.WithDerivedProperties(commitOnly.Value.Records, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(derivedCommitOnly.Select(element => element.Id), Is.EquivalentTo(elements.Select(element => element.Id)));
                Assert.That(derivedCommitOnly.OfType<Feature>().Single().type, Is.EqualTo([RealId]));
            }

            package.DeclaredName = "Truck";

            var renaming = await scope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>().CreateCommitAsync([new DataVersion { Payload = package }], null,
                new Commit { OwningProject = projectId }, CancellationToken.None);

            Assert.That(renaming.IsError, Is.False, () => renaming.FirstError.Description);

            var renamedGraph = await this.ElementGraphAsync(projectId, renaming.Value.Id);
            var earlierGraph = await this.ElementGraphAsync(projectId, commit.Value.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(DeriveMass(renamedGraph).qualifiedName, Is.EqualTo("Truck::mass"));
                Assert.That(DeriveMass(earlierGraph).qualifiedName, Is.EqualTo("Vehicle::mass"));
            }

            Feature DeriveMass(ElementGraph elementGraph) =>
                (Feature)elementGraph.WithDerivedProperties<IElement>([new Feature { Id = mass.Id }], CancellationToken.None)[0];
        }

        private async Task<ErrorOr<Commit>> CommitDependingOnRealAsync(Guid? usedCommitId)
        {
            var client = new Namespace { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString() };
            var dependency = new Dependency { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Client = [client.Id], Supplier = [RealId] };

            var (_, commit) = await this.CommitInNewProjectAsync(usedCommitId, client, dependency);

            return commit;
        }

        private async Task<Guid> FindActionStartAsync(StandardLibraryProject systemsLibrary)
        {
            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(systemsLibrary.Id);

            var elements = await scope.ServiceProvider.GetRequiredService<IElementNavigationService>()
                .GetElementsAsync(systemsLibrary.Id, systemsLibrary.QueryCommitId(Release), true, new QueryParameters(), CancellationToken.None);
            var elementsById = elements.Value.Records.ToDictionary(element => element.Id);

            IElement Owner(IElement element) =>
                element?.OwningRelationship is { } membershipId && elementsById[membershipId] is IRelationship { OwningRelatedElement: { } ownerId } ? elementsById[ownerId] : null;

            return elements.Value.Records.OfType<IFeature>()
                .Single(feature => feature.DeclaredName == "start" && Owner(feature)?.DeclaredName == "Action" && Owner(Owner(feature))?.DeclaredName == "Actions").Id;
        }

        private async Task<ElementGraph> ElementGraphAsync(Guid projectId, Guid commitId)
        {
            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(projectId);

            var graph = await scope.ServiceProvider.GetRequiredService<IElementGraphService>().GetElementGraphAsync(projectId, commitId, CancellationToken.None);

            Assert.That(graph.IsError, Is.False, () => graph.FirstError.Description);

            return graph.Value;
        }

        private async Task<(Guid ProjectId, ErrorOr<Commit> Commit)> CommitInNewProjectAsync(Guid? usedCommitId, params IData[] payloads)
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

            var commit = await scope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>().CreateCommitAsync(
                [.. payloads.Select(payload => new DataVersion { Payload = payload })], null, new Commit { OwningProject = project.Value.Id }, CancellationToken.None);

            return (project.Value.Id, commit);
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
