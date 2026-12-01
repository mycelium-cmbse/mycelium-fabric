// ------------------------------------------------------------------------------------------------
//  <copyright file="CommitGraphRepositoryTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Integration
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Repositories;

    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class CommitGraphRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private ICommitGraphRepository repository;

        private Project project;

        private Commit root;

        private Commit start;

        private Commit left;

        private Commit right;

        private Commit merge;

        private Namespace kept;

        private Namespace removed;

        private Namespace added;

        private DataVersion keptVersion;

        private DataVersion keptUpdate;

        private DataVersion removedVersion;

        private DataVersion removal;

        private DataVersion addition;

        [OneTimeSetUp]
        public async Task OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<ICommitGraphRepository>();

            (this.project, this.root, _) = await this.context.CreateProjectAsync();
            this.kept = RepositoryTestContext.CreateNamespace("kept");
            this.removed = RepositoryTestContext.CreateNamespace("removed");
            this.added = RepositoryTestContext.CreateNamespace("added");
            this.keptVersion = RepositoryTestContext.Version(this.kept);
            this.removedVersion = RepositoryTestContext.Version(this.removed);

            this.start = await this.context.CommitAsync(this.project.Id, [this.root.Id], this.keptVersion, this.removedVersion);

            this.keptUpdate = RepositoryTestContext.Version(new Namespace { Id = this.kept.Id, ElementId = this.kept.ElementId, DeclaredName = "kept, renamed" });
            this.removal = RepositoryTestContext.Deletion(this.removed.Id);
            this.addition = RepositoryTestContext.Version(this.added);

            this.left = await this.context.CommitAsync(this.project.Id, [this.start.Id], this.keptUpdate, this.removal);
            this.right = await this.context.CommitAsync(this.project.Id, [this.start.Id], this.addition);
            this.merge = await this.context.CommitAsync(this.project.Id, [this.left.Id, this.right.Id]);
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.context.DisposeAsync();
        }

        [Test]
        public async Task VerifyReadVersionedDataAsync()
        {
            var atMerge = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadVersionedDataAsync(transaction, this.merge.Id, CancellationToken.None));
            var atRoot = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadVersionedDataAsync(transaction, this.root.Id, CancellationToken.None));
            var missing = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadVersionedDataAsync(transaction, Guid.NewGuid(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atMerge.Value.Select(version => version.Id), Is.EquivalentTo([this.keptUpdate.Id, this.addition.Id]));
                Assert.That(atMerge.Value.Single(version => version.Id == this.keptUpdate.Id).Payload, Has.Property(nameof(Namespace.DeclaredName)).EqualTo("kept, renamed"));
                Assert.That(atMerge.Value.Single(version => version.Id == this.addition.Id).Commit, Is.EqualTo(this.right.Id));
                Assert.That(atRoot.Value, Is.Empty);
                Assert.That(missing.FirstError.Code, Is.EqualTo("commit.notFound"));
            }
        }

        [Test]
        public async Task VerifyReadAncestryAsync()
        {
            var ancestry = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadAncestryAsync(transaction, this.merge.Id, CancellationToken.None));
            var missing = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadAncestryAsync(transaction, Guid.NewGuid(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ancestry.Value.Select(commit => commit.Id), Is.EqualTo([this.merge.Id, this.right.Id, this.left.Id, this.start.Id, this.root.Id]));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
            }
        }

        [Test]
        public async Task VerifyReadMergeBaseAsync()
        {
            var (_, otherRoot, _) = await this.context.CreateProjectAsync();

            var mergeBase = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadMergeBaseAsync(transaction, [this.left.Id, this.right.Id], CancellationToken.None));
            var ancestor = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadMergeBaseAsync(transaction, [this.merge.Id, this.left.Id], CancellationToken.None));
            var unrelated = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadMergeBaseAsync(transaction, [this.left.Id, otherRoot.Id], CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(mergeBase.Value.Id, Is.EqualTo(this.left.PreviousCommits[0]));
                Assert.That(ancestor.Value.Id, Is.EqualTo(this.left.Id));
                Assert.That(unrelated.FirstError.Code, Is.EqualTo("commit.mergeBase.notFound"));
            }
        }

        [Test]
        public async Task VerifyReadChangeAsync()
        {
            var change = await this.ReadChangeAsync(this.left.Id, [], new QueryParameters());
            var deletions = await this.ReadChangeAsync(this.left.Id, [ChangeType.DELETED], new QueryParameters());
            var updates = await this.ReadChangeAsync(this.left.Id, [ChangeType.UPDATED], new QueryParameters());
            var creations = await this.ReadChangeAsync(this.right.Id, [ChangeType.CREATED, ChangeType.DELETED], new QueryParameters());
            var firstPage = await this.ReadChangeAsync(this.left.Id, [], new QueryParameters { PageSize = 1 });
            var secondPage = await this.ReadChangeAsync(this.left.Id, [], new QueryParameters { PageSize = 1, PageAfter = firstPage.Value.Next });
            var empty = await this.ReadChangeAsync(this.merge.Id, [], new QueryParameters());
            var missing = await this.ReadChangeAsync(Guid.NewGuid(), [], new QueryParameters());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(change.Value.Records.Select(version => version.Id), Is.EquivalentTo([this.keptUpdate.Id, this.removal.Id]));
                Assert.That(change.Value.Records.Single(version => version.Id == this.removal.Id).Payload, Is.Null);
                Assert.That(deletions.Value.Records.Select(version => version.Id), Is.EqualTo([this.removal.Id]));
                Assert.That(updates.Value.Records.Select(version => version.Id), Is.EqualTo([this.keptUpdate.Id]));
                Assert.That(creations.Value.Records.Select(version => version.Id), Is.EqualTo([this.addition.Id]));
                Assert.That(firstPage.Value.Records.Concat(secondPage.Value.Records).Select(version => version.Id), Is.EqualTo(change.Value.Records.Select(version => version.Id)));
                Assert.That(secondPage.Value.Next, Is.Null);
                Assert.That(empty.Value.Records, Is.Empty);
                Assert.That(missing.FirstError.Code, Is.EqualTo("commit.notFound"));
            }
        }

        [Test]
        public async Task VerifyReadDifferencesAsync()
        {
            var differences = await this.ReadDifferencesAsync(this.right.Id, this.left.Id, []);
            var updates = await this.ReadDifferencesAsync(this.right.Id, this.left.Id, [ChangeType.UPDATED]);
            var none = await this.ReadDifferencesAsync(this.merge.Id, this.merge.Id, []);
            var missing = await this.ReadDifferencesAsync(this.merge.Id, Guid.NewGuid(), []);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(differences.Value.Records, Has.Count.EqualTo(3));
                Assert.That(differences.Value.Records,
                    Has.One.Matches<DataDifference>(difference => difference.BaseData == this.keptVersion.Id && difference.CompareData == this.keptUpdate.Id));
                Assert.That(differences.Value.Records, Has.One.Matches<DataDifference>(difference => difference.BaseData == this.addition.Id && difference.CompareData == null));
                Assert.That(differences.Value.Records,
                    Has.One.Matches<DataDifference>(difference => difference.BaseData == this.removedVersion.Id && difference.CompareData == null));
                Assert.That(updates.Value.Records.Select(difference => difference.CompareData), Is.EqualTo([this.keptUpdate.Id]));
                Assert.That(none.Value.Records, Is.Empty);
                Assert.That(missing.FirstError.Code, Is.EqualTo("commit.notFound"));
            }
        }

        [Test]
        public async Task VerifyMoveHeadAsync()
        {
            var (otherProject, otherRoot, branch) = await this.context.CreateProjectAsync();
            var next = await this.context.CommitAsync(otherProject.Id, [otherRoot.Id]);

            ErrorOr<Branch> moved = default;
            ErrorOr<Branch> stale = default;
            ErrorOr<Branch> missing = default;

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                moved = await this.repository.MoveHeadAsync(transaction, branch.Id, otherRoot.Id, next.Id, CancellationToken.None);
                stale = await this.repository.MoveHeadAsync(transaction, branch.Id, otherRoot.Id, next.Id, CancellationToken.None);
                missing = await this.repository.MoveHeadAsync(transaction, Guid.NewGuid(), otherRoot.Id, next.Id, CancellationToken.None);
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(moved.Value.Head, Is.EqualTo(next.Id));
                Assert.That(stale.FirstError.Code, Is.EqualTo("branch.head.moved"));
                Assert.That(stale.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
            }
        }

        private Task<ErrorOr<PagedResult<DataVersion>>> ReadChangeAsync(Guid commitId, ChangeType[] changeTypes, QueryParameters queryParameters) =>
            RepositoryTestContext.ReadAsync(transaction => this.repository.ReadChangeAsync(transaction, commitId, changeTypes, queryParameters, CancellationToken.None));

        private Task<ErrorOr<PagedResult<DataDifference>>> ReadDifferencesAsync(Guid baseCommitId, Guid compareCommitId, ChangeType[] changeTypes) =>
            RepositoryTestContext.ReadAsync(transaction => this.repository.ReadDifferencesAsync(transaction, baseCommitId, compareCommitId, changeTypes, new QueryParameters(),
                CancellationToken.None));
    }
}
