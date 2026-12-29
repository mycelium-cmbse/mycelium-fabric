// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphServiceTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Graph
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;

    [TestFixture]
    public class ElementGraphServiceTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-000000000000");

        private static readonly Guid CommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid ForeignCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        [Test]
        public async Task VerifyGetElementGraphAsync()
        {
            var serviceMocks = new ServiceMocks(ProjectId);
            serviceMocks.AddCommit(CommitId, ProjectId);
            serviceMocks.AddCommit(ForeignCommitId, Guid.NewGuid());

            var graph = ElementGraph.Assemble(CommitId, [], LibraryGraph.Empty).Value;
            var provider = new Mock<IElementGraphProvider>(MockBehavior.Strict);

            provider.Setup(graphs => graphs.GetAsync(serviceMocks.Transaction.Object, ProjectId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(graph);

            var service = new ElementGraphService(serviceMocks.DatabaseHandler.Object, serviceMocks.ProjectScope.Object, serviceMocks.ProjectRepository.Object,
                serviceMocks.CommitRepository.Object, Mock.Of<IDataRepository>(MockBehavior.Strict), Mock.Of<IProjectDataVersioningService>(MockBehavior.Strict), provider.Object,
                serviceMocks.PermissionService.Object, new FakeLogger<ElementGraphService>());

            var foreign = await service.GetElementGraphAsync(ProjectId, ForeignCommitId, CancellationToken.None);
            var unknown = await service.GetElementGraphAsync(ProjectId, Guid.NewGuid(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreign.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(unknown.IsError, Is.True);
            }

            provider.Verify(graphs => graphs.GetAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

            var own = await service.GetElementGraphAsync(ProjectId, CommitId, CancellationToken.None);

            Assert.That(own.Value, Is.SameAs(graph));
        }
    }
}
