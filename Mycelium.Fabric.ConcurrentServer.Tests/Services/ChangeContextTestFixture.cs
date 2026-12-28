// ------------------------------------------------------------------------------------------------
//  <copyright file="ChangeContextTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    public class ChangeContextTestFixture
    {
        private static readonly Guid UsedCommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid TransitiveCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        private static readonly Guid UnchangedId = Guid.Parse("55555555-5555-5555-5555-000000000001");

        private static readonly Guid UpdatedId = Guid.Parse("55555555-5555-5555-5555-000000000002");

        private static readonly Guid DeletedId = Guid.Parse("55555555-5555-5555-5555-000000000003");

        private static readonly Guid CreatedId = Guid.Parse("55555555-5555-5555-5555-000000000004");

        private static readonly Guid UsageId = Guid.Parse("55555555-5555-5555-5555-000000000005");

        private static readonly Guid LibraryId = Guid.Parse("66666666-6666-6666-6666-000000000001");

        private static readonly Guid MissingId = Guid.Parse("66666666-6666-6666-6666-000000000002");

        private static readonly Guid TransitiveId = Guid.Parse("66666666-6666-6666-6666-000000000003");

        private static readonly Guid[] UnresolvedIds = [LibraryId, TransitiveId, MissingId];

        private static readonly Guid[] UnresolvedAtTransitiveIds = [TransitiveId, MissingId];

        private static readonly Guid[] LibraryIds = [LibraryId];

        private static readonly Guid[] MissingIds = [MissingId];

        private IDataStoreTransaction transaction;

        private Mock<IDataRepository> dataRepository;

        private Mock<IPreviousState> previousState;

        private PartUsage library;

        private PartUsage transitive;

        [SetUp]
        public void SetUp()
        {
            this.transaction = new Mock<IDataStoreTransaction>().Object;
            this.library = new PartUsage { Id = LibraryId };
            this.transitive = new PartUsage { Id = TransitiveId };

            this.dataRepository = new Mock<IDataRepository>(MockBehavior.Strict);

            this.dataRepository.Setup(repository => repository.ReadByIdsAsync<IData>(this.transaction, UsedCommitId,
                    It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(UnresolvedIds) || identityIds.SequenceEqual(LibraryIds)
                                                                    || identityIds.SequenceEqual(MissingIds)),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IData>>([this.library]));

            this.dataRepository.Setup(repository => repository.ReadByIdsAsync<IData>(this.transaction, TransitiveCommitId,
                    It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(UnresolvedAtTransitiveIds) || identityIds.SequenceEqual(MissingIds)),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IData>>([this.transitive]));

            this.dataRepository.Setup(repository => repository.ReadAsync<ProjectUsage>(this.transaction, UsedCommitId, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<ProjectUsage> { Records = [new ProjectUsage { Id = Guid.NewGuid(), UsedProjectCommit = TransitiveCommitId }] });

            this.dataRepository.Setup(repository => repository.ReadAsync<ProjectUsage>(this.transaction, TransitiveCommitId, It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<ProjectUsage> { Records = [new ProjectUsage { Id = Guid.NewGuid(), UsedProjectCommit = UsedCommitId }] });

            this.previousState = PreviousStateMocks.Of(new Dictionary<Guid, DataVersion>
            {
                [UnchangedId] = Version(UnchangedId, new PartUsage { Id = UnchangedId }),
                [UpdatedId] = Version(UpdatedId, new PartUsage { Id = UpdatedId, DeclaredName = "before" }),
                [DeletedId] = Version(DeletedId, new PartUsage { Id = DeletedId }),
                [UsageId] = Version(UsageId, new ProjectUsage { Id = UsageId, UsedProjectCommit = UsedCommitId })
            });
        }

        [Test]
        public void VerifyConstructor()
        {
            List<DataVersion> change = [Version(CreatedId, new PartUsage { Id = CreatedId })];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ChangeContext(null, change, this.previousState.Object, this.dataRepository.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ChangeContext(this.transaction, null, this.previousState.Object, this.dataRepository.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ChangeContext(this.transaction, change, null, this.dataRepository.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ChangeContext(this.transaction, change, this.previousState.Object, null), Throws.TypeOf<ArgumentNullException>());
            }

            var context = new ChangeContext(this.transaction, change, this.previousState.Object, this.dataRepository.Object);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(context.Change, Is.SameAs(change));
                Assert.That(context.PreviousState, Is.SameAs(this.previousState.Object));
            }
        }

        [Test]
        public async Task VerifyGetDataAsync()
        {
            var unchanged = this.previousState.Object.Find(UnchangedId).Payload;
            var updated = new PartUsage { Id = UpdatedId, DeclaredName = "after" };
            var created = new PartUsage { Id = CreatedId };

            List<DataVersion> change = [Version(UpdatedId, updated), Version(DeletedId, null), Version(CreatedId, created)];
            var context = new ChangeContext(this.transaction, change, this.previousState.Object, this.dataRepository.Object);

            Assert.That(() => context.GetDataAsync(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            var local = await context.GetDataAsync([UnchangedId, UpdatedId, DeletedId, CreatedId], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(local.Value, Has.Count.EqualTo(3));
                Assert.That(local.Value[UnchangedId], Is.SameAs(unchanged));
                Assert.That(local.Value[UpdatedId], Is.SameAs(updated));
                Assert.That(local.Value[CreatedId], Is.SameAs(created));
            }

            this.dataRepository.Verify(repository => repository.ReadByIdsAsync<IData>(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);

            this.previousState.Verify(state => state.ReadAsync(It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(new[] { UnchangedId })),
                It.IsAny<CancellationToken>()), Times.Once);

            var throughUsage = await context.GetDataAsync([UnchangedId, DeletedId, LibraryId, TransitiveId, MissingId, LibraryId], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(throughUsage.Value.Keys, Is.EquivalentTo([UnchangedId, LibraryId, TransitiveId]));
                Assert.That(throughUsage.Value[LibraryId], Is.SameAs(this.library));
                Assert.That(throughUsage.Value[TransitiveId], Is.SameAs(this.transitive));
            }

            // The used commits are read level by level, each once, whatever the cycle between their usages.
            this.dataRepository.Verify(repository => repository.ReadByIdsAsync<IData>(this.transaction, UsedCommitId, It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<CancellationToken>()), Times.Once);

            this.dataRepository.Verify(repository => repository.ReadByIdsAsync<IData>(this.transaction, TransitiveCommitId, It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<CancellationToken>()), Times.Once);

            this.dataRepository.Verify(repository => repository.ReadAsync<ProjectUsage>(this.transaction, It.IsAny<Guid>(), It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>()), Times.Exactly(2));

            this.previousState.Verify(state => state.ReadAsync(
                It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(new[] { UnchangedId, LibraryId, TransitiveId, MissingId })),
                It.IsAny<CancellationToken>()), Times.Once);

            var atFirstLevel = await context.GetDataAsync([LibraryId], CancellationToken.None);
            var pastFirstLevelAgain = await context.GetDataAsync([MissingId], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atFirstLevel.Value.Keys, Is.EquivalentTo([LibraryId]));
                Assert.That(pastFirstLevelAgain.Value, Does.Not.ContainKey(MissingId));
            }

            // The usage levels read by the first lookup serve every later one.
            this.dataRepository.Verify(repository => repository.ReadAsync<ProjectUsage>(this.transaction, It.IsAny<Guid>(), It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>()), Times.Exactly(2));

            var usageDeleted = new ChangeContext(this.transaction, [Version(UsageId, null)], this.previousState.Object, this.dataRepository.Object);

            Assert.That((await usageDeleted.GetDataAsync([LibraryId], CancellationToken.None)).Value, Has.Count.EqualTo(0));

            this.dataRepository.Setup(repository => repository.ReadByIdsAsync<IData>(this.transaction, UsedCommitId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IData>>(Array.Empty<IData>()));

            this.dataRepository.Setup(repository => repository.ReadAsync<ProjectUsage>(this.transaction, UsedCommitId, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("usages.failed"));

            var unreadUsages = new ChangeContext(this.transaction, change, this.previousState.Object, this.dataRepository.Object);

            Assert.That((await unreadUsages.GetDataAsync([MissingId], CancellationToken.None)).FirstError.Code, Is.EqualTo("usages.failed"));

            this.dataRepository.Setup(repository => repository.ReadByIdsAsync<IData>(It.IsAny<IDataStoreTransaction>(), UsedCommitId,
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("store.failed"));

            Assert.That((await context.GetDataAsync([LibraryId], CancellationToken.None)).FirstError.Code, Is.EqualTo("store.failed"));

            this.previousState.Setup(state => state.ReadAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("state.read"));

            Assert.That((await context.GetDataAsync([UnchangedId], CancellationToken.None)).FirstError.Code, Is.EqualTo("state.read"));
        }

        private static DataVersion Version(Guid identityId, IData payload)
        {
            return new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = identityId }, Payload = payload };
        }
    }
}
