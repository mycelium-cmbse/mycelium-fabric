// ------------------------------------------------------------------------------------------------
//  <copyright file="BranchRepositoryTestFixture.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Repositories;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class BranchRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private IBranchRepository repository;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<IBranchRepository>();
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.context.DisposeAsync();
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            var (project, root, branch) = await this.context.CreateProjectAsync();

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, branch.Id, CancellationToken.None));

            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            var homonym = await this.repository.CreateAsync(transaction, this.NewBranch(project.Id, root.Id, "main"), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.CreateAsync(transaction, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(read.Value.Name, Is.EqualTo("main"));
                Assert.That(read.Value.Alias, Is.EqualTo(["main"]));
                Assert.That(read.Value.OwningProject, Is.EqualTo(project.Id));
                Assert.That(read.Value.Head, Is.EqualTo(root.Id));
                Assert.That(read.Value.Created, Is.EqualTo(branch.Created));
                Assert.That(read.Value.Deleted, Is.Null);
                Assert.That(homonym.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(homonym.FirstError.Code, Is.EqualTo("store.unique"));
            }
        }

        [Test]
        public async Task VerifyReadByFilterAsync()
        {
            var (project, root, main) = await this.context.CreateProjectAsync();
            var (otherProject, otherRoot, _) = await this.context.CreateProjectAsync();
            List<Branch> branches = [main];

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                for (var branchIndex = 0; branchIndex < 4; branchIndex++)
                {
                    var branch = this.NewBranch(project.Id, root.Id, $"feature {branchIndex}");
                    branches.Add(branch);
                    await this.repository.CreateAsync(transaction, branch, CancellationToken.None);
                }

                await this.repository.CreateAsync(transaction, this.NewBranch(otherProject.Id, otherRoot.Id, "feature 0"), CancellationToken.None);
            });

            var owned = SearchFilter.EqualTo("owningProject", project.Id);
            var first = await this.ReadAsync(owned, new QueryParameters { PageSize = 2 });
            var second = await this.ReadAsync(owned, new QueryParameters { PageSize = 2, PageAfter = first.Value.Next });
            var third = await this.ReadAsync(owned, new QueryParameters { PageSize = 2, PageAfter = second.Value.Next });
            var backToFirst = await this.ReadAsync(owned, new QueryParameters { PageSize = 2, PageBefore = second.Value.Previous });
            var named = await this.ReadAsync(SearchFilter.And(owned, SearchFilter.EqualTo("name", "feature 0")), new QueryParameters());
            var either = await this.ReadAsync(SearchFilter.And(owned, SearchFilter.In("name", "feature 1", "feature 3")), new QueryParameters());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first.Value.Records.Concat(second.Value.Records).Concat(third.Value.Records).Select(branch => branch.Id),
                    Is.EqualTo(branches.Select(branch => branch.Id)));
                Assert.That(first.Value.Previous, Is.Null);
                Assert.That(third.Value.Next, Is.Null);
                Assert.That(third.Value.Previous, Is.Not.Null);
                Assert.That(backToFirst.Value.Records.Select(branch => branch.Id), Is.EqualTo(first.Value.Records.Select(branch => branch.Id)));
                Assert.That(backToFirst.Value.Previous, Is.Null);
                Assert.That(backToFirst.Value.Next, Is.Not.Null);
                Assert.That(named.Value.Records.Select(branch => branch.Id), Is.EqualTo([branches[1].Id]));
                Assert.That(either.Value.Records.Select(branch => branch.Name), Is.EqualTo(["feature 1", "feature 3"]));
            }
        }

        [Test]
        public async Task VerifyUpdateAsync()
        {
            var (project, root, branch) = await this.context.CreateProjectAsync();
            var next = await this.context.CommitAsync(project.Id, [root.Id]);

            branch.Name = "trunk";
            branch.Head = next.Id;

            ErrorOr<Branch> updated = default;
            await RepositoryTestContext.WriteAsync(async transaction => updated = await this.repository.UpdateAsync(transaction, branch, CancellationToken.None));

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, branch.Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.IsError, Is.False);
                Assert.That(read.Value.Name, Is.EqualTo("trunk"));
                Assert.That(read.Value.Head, Is.EqualTo(next.Id));
            }
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var feature = this.NewBranch(project.Id, root.Id, "feature");

            await RepositoryTestContext.WriteAsync(transaction => this.repository.CreateAsync(transaction, feature, CancellationToken.None));

            ErrorOr<Deleted> deleted = default;
            await RepositoryTestContext.WriteAsync(async transaction => deleted = await this.repository.DeleteAsync(transaction, feature.Id, CancellationToken.None));

            ErrorOr<Deleted> deletedAgain = default;
            await RepositoryTestContext.WriteAsync(async transaction => deletedAgain = await this.repository.DeleteAsync(transaction, feature.Id, CancellationToken.None));

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, feature.Id, CancellationToken.None));

            ErrorOr<Branch> recreated = default;
            ErrorOr<Branch> updatedDeleted = default;

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                recreated = await this.repository.CreateAsync(transaction, this.NewBranch(project.Id, root.Id, "feature"), CancellationToken.None);
                updatedDeleted = await this.repository.UpdateAsync(transaction, feature, CancellationToken.None);
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False);
                Assert.That(deletedAgain.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(read.FirstError.Code, Is.EqualTo("branch.notFound"));
                Assert.That(recreated.IsError, Is.False);
                Assert.That(updatedDeleted.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
            }
        }

        [Test]
        public async Task VerifyMarkDeletedAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var feature = this.NewBranch(project.Id, root.Id, "feature");

            await RepositoryTestContext.WriteAsync(transaction => this.repository.CreateAsync(transaction, feature, CancellationToken.None));

            ErrorOr<Branch> deleted = default;
            await RepositoryTestContext.WriteAsync(async transaction => deleted = await this.repository.MarkDeletedAsync(transaction, feature.Id, CancellationToken.None));

            ErrorOr<Branch> deletedAgain = default;
            await RepositoryTestContext.WriteAsync(async transaction => deletedAgain = await this.repository.MarkDeletedAsync(transaction, feature.Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Value.Id, Is.EqualTo(feature.Id));
                Assert.That(deleted.Value.Head, Is.EqualTo(root.Id));
                Assert.That(deleted.Value.Deleted, Is.Not.Null);
                Assert.That(deletedAgain.FirstError.Code, Is.EqualTo("branch.notFound"));
            }
        }

        private Branch NewBranch(Guid projectId, Guid headId, string name) =>
            new() { Id = Guid.NewGuid(), Name = name, OwningProject = projectId, Head = headId, Created = this.context.NextCreated() };

        private Task<ErrorOr<PagedResult<Branch>>> ReadAsync(SearchFilter filter, QueryParameters queryParameters) =>
            RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByFilterAsync(transaction, filter, queryParameters, CancellationToken.None));
    }
}
