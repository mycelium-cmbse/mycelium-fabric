// ------------------------------------------------------------------------------------------------
//  <copyright file="PreviousStateTestFixture.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services;

    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class PreviousStateTestFixture
    {
        private static readonly Guid BranchId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid HeadCommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid OtherCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        private static readonly Guid AtHeadId = Guid.Parse("55555555-5555-5555-5555-000000000001");

        private static readonly Guid InOtherHistoryId = Guid.Parse("55555555-5555-5555-5555-000000000002");

        private static readonly Guid InHeadHistoryId = Guid.Parse("55555555-5555-5555-5555-000000000003");

        private static readonly Guid AbsentId = Guid.Parse("55555555-5555-5555-5555-000000000004");

        private static readonly Guid UnreadId = Guid.Parse("55555555-5555-5555-5555-000000000005");

        private IDataStoreTransaction transaction;

        private Mock<ICommitGraphRepository> commitGraphRepository;

        private Dictionary<Guid, DataVersion> versions;

        private List<(string Read, Guid ReadAt, Guid[] IdentityIds)> reads;

        private DataVersion usage;

        private DataVersion otherUsage;

        [SetUp]
        public void SetUp()
        {
            this.transaction = new Mock<IDataStoreTransaction>().Object;
            this.commitGraphRepository = new Mock<ICommitGraphRepository>(MockBehavior.Strict);
            this.versions = new[] { AtHeadId, InOtherHistoryId, InHeadHistoryId }.ToDictionary(identityId => identityId, VersionOf);
            this.reads = [];
            this.usage = new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = Guid.NewGuid() }, Payload = new ProjectUsage() };
            this.otherUsage = new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = Guid.NewGuid() }, Payload = new ProjectUsage() };
            var usageSeenFromOther = new DataVersion { Id = Guid.NewGuid(), Identity = this.usage.Identity, Payload = new ProjectUsage() };

            this.commitGraphRepository.Setup(repository => repository.ReadHeadVersionsOfKindsAsync(this.transaction, BranchId,
                    It.Is<IReadOnlyCollection<ClassKind>>(classKinds => classKinds.SequenceEqual(new[] { ClassKind.ProjectUsage })), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>([this.usage]));

            this.commitGraphRepository.Setup(repository => repository.ReadVersionsOfKindsAsync(this.transaction, OtherCommitId,
                    It.Is<IReadOnlyCollection<ClassKind>>(classKinds => classKinds.SequenceEqual(new[] { ClassKind.ProjectUsage })), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>([usageSeenFromOther, this.otherUsage]));

            this.commitGraphRepository.Setup(repository => repository.ReadHeadVersionsByIdsAsync(this.transaction, BranchId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid branchId, IReadOnlyCollection<Guid> identityIds, CancellationToken _) =>
                    this.Read(nameof(ICommitGraphRepository.ReadHeadVersionsByIdsAsync), branchId, identityIds, AtHeadId));

            this.commitGraphRepository.Setup(repository => repository.ReadVersionsByIdsInHistoryAsync(this.transaction, HeadCommitId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, IReadOnlyCollection<Guid> identityIds, CancellationToken _) =>
                    this.Read(nameof(ICommitGraphRepository.ReadVersionsByIdsInHistoryAsync), commitId, identityIds, AtHeadId, InHeadHistoryId));

            this.commitGraphRepository.Setup(repository => repository.ReadVersionsByIdsInHistoryAsync(this.transaction, OtherCommitId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, IReadOnlyCollection<Guid> identityIds, CancellationToken _) =>
                    this.Read(nameof(ICommitGraphRepository.ReadVersionsByIdsInHistoryAsync), commitId, identityIds, InOtherHistoryId));
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => PreviousState.CreateAsync(null, BranchId, [HeadCommitId], [], this.commitGraphRepository.Object, CancellationToken.None),
                    Throws.TypeOf<ArgumentNullException>());

                Assert.That(() => PreviousState.CreateAsync(this.transaction, BranchId, null, [], this.commitGraphRepository.Object, CancellationToken.None),
                    Throws.TypeOf<ArgumentNullException>());

                Assert.That(() => PreviousState.CreateAsync(this.transaction, BranchId, [HeadCommitId], null, this.commitGraphRepository.Object, CancellationToken.None),
                    Throws.TypeOf<ArgumentNullException>());

                Assert.That(() => PreviousState.CreateAsync(this.transaction, BranchId, [HeadCommitId], [], null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
            }

            var state = await this.CreateAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(state.IsError, Is.False);
                Assert.That(state.Value.ProjectUsages, Is.EqualTo([this.usage, this.otherUsage]));
                Assert.That(state.Value.Find(AtHeadId), Is.SameAs(this.versions[AtHeadId]));
                Assert.That(state.Value.Find(InOtherHistoryId), Is.SameAs(this.versions[InOtherHistoryId]));
                Assert.That(state.Value.Find(AbsentId), Is.Null);

                Assert.That(this.reads, Is.EqualTo([
                    (nameof(ICommitGraphRepository.ReadHeadVersionsByIdsAsync), BranchId, new[] { AtHeadId, InOtherHistoryId, AbsentId }),
                    (nameof(ICommitGraphRepository.ReadVersionsByIdsInHistoryAsync), OtherCommitId, new[] { InOtherHistoryId, AbsentId })
                ]).Using<(string Read, Guid ReadAt, Guid[] IdentityIds)>(SameRead));

                this.commitGraphRepository.Verify(repository => repository.ReadHeadVersionsOfKindsAsync(this.transaction, BranchId, It.IsAny<IReadOnlyCollection<ClassKind>>(),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.commitGraphRepository.Verify(repository => repository.ReadVersionsOfKindsAsync(this.transaction, HeadCommitId, It.IsAny<IReadOnlyCollection<ClassKind>>(),
                    It.IsAny<CancellationToken>()), Times.Never);
            }

            this.commitGraphRepository.Setup(repository => repository.ReadHeadVersionsByIdsAsync(this.transaction, BranchId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("state.read"));

            Assert.That((await this.CreateAsync()).FirstError.Code, Is.EqualTo("state.read"));

            this.commitGraphRepository.Setup(repository => repository.ReadVersionsOfKindsAsync(this.transaction, OtherCommitId, It.IsAny<IReadOnlyCollection<ClassKind>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("usages.read"));

            Assert.That((await this.CreateAsync()).FirstError.Code, Is.EqualTo("usages.read"));
        }

        [Test]
        public async Task VerifyFind()
        {
            var state = (await this.CreateAsync()).Value;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(state.Find(AtHeadId), Is.SameAs(this.versions[AtHeadId]));
                Assert.That(state.Find(AbsentId), Is.Null);
                Assert.That(() => state.Find(UnreadId), Throws.TypeOf<InvalidOperationException>().With.Message.Contains(UnreadId.ToString()));
            }
        }

        [Test]
        public async Task VerifyContains()
        {
            var state = (await this.CreateAsync()).Value;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(state.Contains(AtHeadId), Is.True);
                Assert.That(state.Contains(AbsentId), Is.False);
                Assert.That(() => state.Contains(UnreadId), Throws.TypeOf<InvalidOperationException>());
            }
        }

        [Test]
        public async Task VerifyReadAsync()
        {
            var state = (await this.CreateAsync()).Value;
            this.reads.Clear();

            Assert.That(() => state.ReadAsync(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            var read = await state.ReadAsync([AtHeadId, InHeadHistoryId, Guid.Empty], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read.IsError, Is.False);
                Assert.That(state.Find(InHeadHistoryId), Is.SameAs(this.versions[InHeadHistoryId]));

                Assert.That(this.reads, Is.EqualTo([(nameof(ICommitGraphRepository.ReadVersionsByIdsInHistoryAsync), HeadCommitId, new[] { InHeadHistoryId })])
                    .Using<(string Read, Guid ReadAt, Guid[] IdentityIds)>(SameRead));
            }

            this.commitGraphRepository.Setup(repository => repository.ReadVersionsByIdsInHistoryAsync(this.transaction, HeadCommitId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("history.read"));

            Assert.That((await state.ReadAsync([UnreadId], CancellationToken.None)).FirstError.Code, Is.EqualTo("history.read"));
        }

        private static bool SameRead((string Read, Guid ReadAt, Guid[] IdentityIds) actual, (string Read, Guid ReadAt, Guid[] IdentityIds) expected)
        {
            return actual.Read == expected.Read && actual.ReadAt == expected.ReadAt && actual.IdentityIds.SequenceEqual(expected.IdentityIds);
        }

        private static DataVersion VersionOf(Guid identityId)
        {
            return new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = identityId }, Payload = new PartUsage { Id = identityId } };
        }

        private Task<ErrorOr<PreviousState>> CreateAsync()
        {
            return PreviousState.CreateAsync(this.transaction, BranchId, [HeadCommitId, OtherCommitId], [AtHeadId, InOtherHistoryId, AbsentId, Guid.Empty],
                this.commitGraphRepository.Object, CancellationToken.None);
        }

        private ErrorOr<IReadOnlyList<DataVersion>> Read(string read, Guid readAt, IReadOnlyCollection<Guid> identityIds, params Guid[] held)
        {
            this.reads.Add((read, readAt, [.. identityIds]));

            return ErrorOrFactory.From<IReadOnlyList<DataVersion>>([.. identityIds.Where(held.Contains).Select(identityId => this.versions[identityId])]);
        }
    }
}
