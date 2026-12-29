// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementNavigationServiceTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Pim
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;

    using SysML2.NET.Core.DTO.Core.Classifiers;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Core.Types;
    using SysML2.NET.Core.DTO.Kernel.Connectors;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    public class ElementNavigationServiceTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid UnknownProjectId = Guid.Parse("11111111-1111-1111-1111-999999999999");

        private static readonly Guid CommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid ForeignCommitId = Guid.Parse("44444444-4444-4444-4444-333333333333");

        private static readonly Guid LibraryCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        private static readonly Guid ElementId = Guid.Parse("55555555-5555-5555-5555-000000000001");

        private ServiceMocks serviceMocks;

        private Mock<ILogger<ElementNavigationService>> logger;

        private Mock<IDataRepository> dataRepository;

        private Mock<IProjectDataVersioningService> versioningService;

        private Mock<IElementGraphProvider> elementGraphProvider;

        private ElementNavigationService service;

        [SetUp]
        public void SetUp()
        {
            this.serviceMocks = new ServiceMocks(ProjectId);
            this.logger = new Mock<ILogger<ElementNavigationService>>();
            this.logger.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
            this.dataRepository = new Mock<IDataRepository>();
            this.versioningService = new Mock<IProjectDataVersioningService>();
            this.elementGraphProvider = new Mock<IElementGraphProvider>();

            this.serviceMocks.AddCommit(CommitId, ProjectId);
            this.serviceMocks.AddCommit(ForeignCommitId, Guid.NewGuid());

            this.dataRepository.Setup(repository =>
                    repository.ReadByIdAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("element.notFound"));

            this.service = new ElementNavigationService(this.serviceMocks.DatabaseHandler.Object, this.serviceMocks.ProjectScope.Object,
                this.serviceMocks.ProjectRepository.Object, this.serviceMocks.CommitRepository.Object, this.dataRepository.Object, this.versioningService.Object,
                this.elementGraphProvider.Object, this.serviceMocks.PermissionService.Object, this.logger.Object);
        }

        [Test]
        public async Task VerifyGetElementsAsync()
        {
            var page = new PagedResult<IElement> { Records = [new PartUsage { Id = ElementId }] };

            this.dataRepository.Setup(repository =>
                    repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(page);

            var elements = await this.service.GetElementsAsync(ProjectId, CommitId, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(elements.Value, Is.SameAs(page));
                this.serviceMocks.VerifyCommitted(TransactionMode.ReadOnly);
            }

            var foreignCommit = await this.service.GetElementsAsync(ProjectId, ForeignCommitId, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreignCommit.FirstError.Code, Is.EqualTo("commit.invalid"));
                this.dataRepository.Verify(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), ForeignCommitId, It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()),
                    Times.Never);
            }

            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(UnknownProjectId);

            var unknownProject = await this.service.GetElementsAsync(UnknownProjectId, CommitId, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unknownProject.FirstError.Code, Is.EqualTo("project.notFound"));
                this.dataRepository.Verify(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()), Times.Once);
            }

            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(ProjectId);
            var model = this.SetUpModel();
            var modelPage = new PagedResult<IElement> { Records = [model.Package] };
            var read = this.SetUpModelRead(modelPage);

            var withUsed = await this.service.GetElementsAsync(ProjectId, CommitId, false, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(withUsed.Value, Is.SameAs(modelPage));
                Assert.That(read.CommitIds, Is.EqualTo([CommitId, LibraryCommitId]));
                Assert.That(read.DataIds, Is.EquivalentTo(model.Elements.Select(element => element.Id)));
            }

            this.elementGraphProvider.Setup(provider => provider.GetAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, CommitId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("elementGraph.referenceUnresolved"));

            var unassembled = await this.service.GetElementsAsync(ProjectId, CommitId, false, new QueryParameters(), CancellationToken.None);

            Assert.That(unassembled.FirstError.Code, Is.EqualTo("elementGraph.referenceUnresolved"));
        }

        [Test]
        public async Task VerifyGetElementByIdAsync()
        {
            var model = this.SetUpModel();
            var read = this.SetUpModelRead(new PagedResult<IElement> { Records = [model.LibraryFeature] });

            this.dataRepository.Setup(repository => repository.ReadByIdAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, model.Package.Id,
                It.IsAny<CancellationToken>())).ReturnsAsync(model.Package);

            var local = await this.service.GetElementByIdAsync(ProjectId, CommitId, model.Package.Id, CancellationToken.None);
            var localWithUsed = await this.service.GetElementByIdAsync(ProjectId, CommitId, model.Package.Id, false, CancellationToken.None);
            var usedExcluded = await this.service.GetElementByIdAsync(ProjectId, CommitId, model.LibraryFeature.Id, true, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(local.Value, Is.SameAs(model.Package));
                Assert.That(localWithUsed.Value, Is.SameAs(model.Package));
                Assert.That(usedExcluded.FirstError.Code, Is.EqualTo("element.notFound"));
                this.elementGraphProvider.Verify(provider =>
                        provider.GetAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
                    Times.Never);
            }

            var used = await this.service.GetElementByIdAsync(ProjectId, CommitId, model.LibraryFeature.Id, false, CancellationToken.None);
            var unknown = await this.service.GetElementByIdAsync(ProjectId, CommitId, Guid.NewGuid(), false, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(used.Value, Is.SameAs(model.LibraryFeature));
                Assert.That(read.CommitIds, Is.EqualTo([LibraryCommitId]));
                Assert.That(read.DataIds, Is.EqualTo([model.LibraryFeature.Id]));
                Assert.That(unknown.FirstError.Code, Is.EqualTo("element.notFound"));
                this.dataRepository.Verify(repository => repository.ReadPageByIdsAsync<IElement>(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Test]
        public async Task VerifyGetRootElementsAsync()
        {
            var model = this.SetUpModel();
            var page = new PagedResult<IElement> { Records = [model.Package] };
            var read = this.SetUpModelRead(page);

            this.dataRepository.Setup(repository => repository.ReadRootElementsAsync(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(page);

            var roots = await this.service.GetRootElementsAsync(ProjectId, CommitId, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(roots.Value, Is.SameAs(page));
                Assert.That(read.DataIds, Is.Null);
            }

            var withUsed = await this.service.GetRootElementsAsync(ProjectId, CommitId, false, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(withUsed.Value, Is.SameAs(page));
                Assert.That(read.CommitIds, Is.EqualTo([CommitId, LibraryCommitId]));
                Assert.That(read.DataIds, Is.EquivalentTo([model.Package.Id, model.LibraryPackage.Id]));
            }
        }

        [Test]
        public async Task VerifyGetRelationshipsByRelatedElementAsync()
        {
            var package = new Namespace { Id = Guid.NewGuid() };
            var member = new Namespace { Id = Guid.NewGuid() };
            var membership = new OwningMembership { Id = Guid.NewGuid(), OwningRelatedElement = package.Id, OwnedRelatedElement = [member.Id] };
            package.OwnedRelationship = [membership.Id];
            member.OwningRelationship = membership.Id;

            var general = new Classifier { Id = Guid.NewGuid() };
            var specific = new Classifier { Id = Guid.NewGuid() };
            var specialization = new Specialization { Id = Guid.NewGuid(), General = general.Id, Specific = specific.Id };

            var sourceFeature = new Feature { Id = Guid.NewGuid() };
            var targetFeature = new Feature { Id = Guid.NewGuid() };
            var connector = new Connector { Id = Guid.NewGuid() };
            var (sourceEnd, sourceEndMembership, sourceReference) = CreateConnectorEnd(connector, sourceFeature);
            var (targetEnd, targetEndMembership, targetReference) = CreateConnectorEnd(connector, targetFeature);
            connector.OwnedRelationship = [sourceEndMembership.Id, targetEndMembership.Id];

            var client = new Namespace { Id = Guid.NewGuid() };
            var supplier = new Namespace { Id = Guid.NewGuid() };
            var dependency = new Dependency { Id = Guid.NewGuid(), Client = [client.Id], Supplier = [supplier.Id] };

            var libraryFeature = new Feature { Id = Guid.NewGuid() };
            var libraryOther = new Feature { Id = Guid.NewGuid() };
            var libraryDependency = new Dependency { Id = Guid.NewGuid(), Client = [libraryFeature.Id], Supplier = [libraryOther.Id] };
            var localFeature = new Feature { Id = Guid.NewGuid() };
            var usingConnector = new Connector { Id = Guid.NewGuid() };
            var (libraryEnd, libraryEndMembership, libraryReference) = CreateConnectorEnd(usingConnector, libraryFeature);
            var (localEnd, localEndMembership, localReference) = CreateConnectorEnd(usingConnector, localFeature);
            usingConnector.OwnedRelationship = [libraryEndMembership.Id, localEndMembership.Id];

            IElement[] elements =
            [
                package, member, membership, general, specific, specialization, sourceFeature, targetFeature, connector, sourceEnd, sourceEndMembership, sourceReference,
                targetEnd, targetEndMembership, targetReference, client, supplier, dependency, localFeature, usingConnector, libraryEnd, libraryEndMembership,
                libraryReference, localEnd, localEndMembership, localReference
            ];

            var library = LibraryGraph.Assemble([LibraryCommitId], [libraryFeature, libraryOther, libraryDependency], LibraryGraph.Empty).Value;

            var page = new PagedResult<IRelationship> { Records = [membership] };
            IReadOnlyCollection<Guid> selectedIds = [];

            this.dataRepository.Setup(repository => repository.ReadByIdAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId,
                It.Is<Guid>(id => elements.Any(element => element.Id == id)), It.IsAny<CancellationToken>())).ReturnsAsync((IDataStoreTransaction _, Guid _, Guid id,
                CancellationToken _) => ErrorOrFactory.From(elements.Single(element => element.Id == id)));

            this.elementGraphProvider.Setup(provider => provider.GetAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, CommitId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(ElementGraph.Assemble(CommitId, elements, library));

            this.dataRepository.Setup(repository => repository.ReadPageByIdsAsync<IRelationship>(It.IsAny<IDataStoreTransaction>(), CommitId,
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .Callback((IDataStoreTransaction _, Guid _, IReadOnlyCollection<Guid> ids, QueryParameters _, CancellationToken _) => selectedIds = ids)
                .ReturnsAsync(page);

            Assert.That(() => this.service.GetRelationshipsByRelatedElementAsync(Guid.NewGuid(), CommitId, package.Id, Direction.@out, new QueryParameters(),
                CancellationToken.None), Throws.TypeOf<InvalidOperationException>());

            var relationships = await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, package.Id, Direction.@out, new QueryParameters(),
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(relationships.Value, Is.SameAs(page));
                Assert.That(selectedIds, Is.EquivalentTo([membership.Id]));
                this.serviceMocks.VerifyCommitted(TransactionMode.ReadOnly);
            }

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, package.Id, Direction.@in, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.Empty);

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, member.Id, Direction.@in, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.EquivalentTo([membership.Id]));

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, general.Id, Direction.@in, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.EquivalentTo([specialization.Id]));

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, specific.Id, Direction.@out, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.EquivalentTo([specialization.Id]));

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, sourceFeature.Id, Direction.@out, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.EquivalentTo([connector.Id]));

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, targetFeature.Id, Direction.both, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.EquivalentTo([connector.Id, targetReference.Id]));

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, client.Id, Direction.both, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.EquivalentTo([dependency.Id]));

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, supplier.Id, Direction.@out, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.Empty);

            // The first end of the connector is a feature of the used commit, so it stays the source.
            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, localFeature.Id, Direction.@in, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.EquivalentTo([usingConnector.Id, localReference.Id]));

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, localFeature.Id, Direction.@out, new QueryParameters(), CancellationToken.None);

            Assert.That(selectedIds, Is.Empty);

            IReadOnlyList<Guid> modelCommitIds = null;

            this.dataRepository.Setup(repository => repository.ReadPageByIdsAsync<IRelationship>(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .Callback((IDataStoreTransaction _, IReadOnlyList<Guid> commitIds, IReadOnlyCollection<Guid> ids, QueryParameters _, CancellationToken _) =>
                    (modelCommitIds, selectedIds) = (commitIds, ids))
                .ReturnsAsync(page);

            await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, libraryFeature.Id, Direction.@out, false, new QueryParameters(),
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(selectedIds, Is.EquivalentTo([usingConnector.Id, libraryDependency.Id]));
                Assert.That(modelCommitIds, Is.EqualTo([CommitId, LibraryCommitId]));
            }

            var usedExcluded = await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, libraryFeature.Id, Direction.@out, true,
                new QueryParameters(), CancellationToken.None);

            Assert.That(usedExcluded.FirstError.Code, Is.EqualTo("element.notFound"));

            var unknownElement = await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, Guid.NewGuid(), Direction.@out, new QueryParameters(),
                CancellationToken.None);

            Assert.That(unknownElement.FirstError.Code, Is.EqualTo("element.notFound"));

            this.elementGraphProvider.Setup(provider => provider.GetAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, CommitId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("elementGraph.conjugationCycle"));

            var unassembled = await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, package.Id, Direction.@out, new QueryParameters(),
                CancellationToken.None);

            Assert.That(unassembled.FirstError.Code, Is.EqualTo("elementGraph.conjugationCycle"));

            var foreignCommit = await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, ForeignCommitId, package.Id, Direction.@out, new QueryParameters(),
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreignCommit.FirstError.Type, Is.EqualTo(ErrorType.Validation));

                this.dataRepository.Verify(repository => repository.ReadPageByIdsAsync<IRelationship>(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()), Times.Exactly(11));
            }
        }

        private static (Feature End, EndFeatureMembership Membership, ReferenceSubsetting Reference) CreateConnectorEnd(Connector connector, Feature connectedFeature)
        {
            var end = new Feature { Id = Guid.NewGuid(), IsEnd = true };
            var membership = new EndFeatureMembership { Id = Guid.NewGuid(), OwningRelatedElement = connector.Id, OwnedRelatedElement = [end.Id] };
            var reference = new ReferenceSubsetting { Id = Guid.NewGuid(), OwningRelatedElement = end.Id, ReferencedFeature = connectedFeature.Id };
            end.OwningRelationship = membership.Id;
            end.OwnedRelationship = [reference.Id];

            return (end, membership, reference);
        }

        private Model SetUpModel()
        {
            var package = new Namespace { Id = Guid.NewGuid() };
            var member = new Namespace { Id = Guid.NewGuid() };
            var membership = new OwningMembership { Id = Guid.NewGuid(), OwningRelatedElement = package.Id, OwnedRelatedElement = [member.Id] };
            package.OwnedRelationship = [membership.Id];
            member.OwningRelationship = membership.Id;

            var libraryPackage = new Namespace { Id = Guid.NewGuid() };
            var libraryFeature = new Feature { Id = Guid.NewGuid() };
            var libraryMembership = new OwningMembership { Id = Guid.NewGuid(), OwningRelatedElement = libraryPackage.Id, OwnedRelatedElement = [libraryFeature.Id] };
            libraryPackage.OwnedRelationship = [libraryMembership.Id];
            libraryFeature.OwningRelationship = libraryMembership.Id;

            var library = LibraryGraph.Assemble([LibraryCommitId], [libraryPackage, libraryFeature, libraryMembership], LibraryGraph.Empty).Value;

            this.elementGraphProvider.Setup(provider => provider.GetAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, CommitId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(ElementGraph.Assemble(CommitId, [package, member, membership], library));

            return new Model(package, libraryPackage, libraryFeature, [package, member, membership, libraryPackage, libraryFeature, libraryMembership]);
        }

        private ModelRead SetUpModelRead(PagedResult<IElement> page)
        {
            var read = new ModelRead();

            this.dataRepository.Setup(repository => repository.ReadPageByIdsAsync<IElement>(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .Callback((IDataStoreTransaction _, IReadOnlyList<Guid> commitIds, IReadOnlyCollection<Guid> ids, QueryParameters _, CancellationToken _) =>
                    (read.CommitIds, read.DataIds) = (commitIds, ids))
                .ReturnsAsync(page);

            return read;
        }

        private sealed record Model(Namespace Package, Namespace LibraryPackage, Feature LibraryFeature, IElement[] Elements);

        private sealed class ModelRead
        {
            public IReadOnlyList<Guid> CommitIds { get; set; }

            public IReadOnlyCollection<Guid> DataIds { get; set; }
        }
    }
}
