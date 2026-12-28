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

        private static readonly Guid ElementId = Guid.Parse("55555555-5555-5555-5555-000000000001");

        private ServiceMocks serviceMocks;

        private Mock<ILogger<ElementNavigationService>> logger;

        private Mock<IDataRepository> dataRepository;

        private Mock<IProjectDataVersioningService> versioningService;

        private ElementNavigationService service;

        [SetUp]
        public void SetUp()
        {
            this.serviceMocks = new ServiceMocks(ProjectId);
            this.logger = new Mock<ILogger<ElementNavigationService>>();
            this.logger.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
            this.dataRepository = new Mock<IDataRepository>();
            this.versioningService = new Mock<IProjectDataVersioningService>();

            this.serviceMocks.AddCommit(CommitId, ProjectId);
            this.serviceMocks.AddCommit(ForeignCommitId, Guid.NewGuid());

            this.dataRepository.Setup(repository => repository.ReadByIdAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("element.notFound"));

            this.service = new ElementNavigationService(this.serviceMocks.DatabaseHandler.Object, this.serviceMocks.ProjectScope.Object,
                this.serviceMocks.ProjectRepository.Object, this.serviceMocks.CommitRepository.Object, this.dataRepository.Object, this.versioningService.Object,
                this.serviceMocks.PermissionService.Object, this.logger.Object);
        }

        [Test]
        public async Task VerifyGetElementsAsync()
        {
            var page = new PagedResult<IElement> { Records = [new PartUsage { Id = ElementId }] };

            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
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

            IElement[] elements =
            [
                package, member, membership, general, specific, specialization, sourceFeature, targetFeature, connector, sourceEnd, sourceEndMembership, sourceReference,
                targetEnd, targetEndMembership, targetReference, client, supplier, dependency
            ];

            var page = new PagedResult<IRelationship> { Records = [membership] };
            IReadOnlyCollection<Guid> selectedIds = [];

            this.dataRepository.Setup(repository => repository.ReadByIdAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId,
                It.Is<Guid>(id => elements.Any(element => element.Id == id)), It.IsAny<CancellationToken>())).ReturnsAsync((IDataStoreTransaction _, Guid _, Guid id,
                CancellationToken _) => ErrorOrFactory.From(elements.Single(element => element.Id == id)));

            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(new PagedResult<IElement> { Records = elements });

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

            var unknownElement = await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, CommitId, Guid.NewGuid(), Direction.@out, new QueryParameters(),
                CancellationToken.None);

            Assert.That(unknownElement.FirstError.Code, Is.EqualTo("element.notFound"));

            var foreignCommit = await this.service.GetRelationshipsByRelatedElementAsync(ProjectId, ForeignCommitId, package.Id, Direction.@out, new QueryParameters(),
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreignCommit.FirstError.Type, Is.EqualTo(ErrorType.Validation));

                this.dataRepository.Verify(repository => repository.ReadPageByIdsAsync<IRelationship>(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()), Times.Exactly(9));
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
    }
}
