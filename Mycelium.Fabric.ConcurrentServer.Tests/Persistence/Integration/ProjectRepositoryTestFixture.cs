// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectRepositoryTestFixture.cs" company="Starion Group S.A.">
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
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class ProjectRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private IProjectRepository repository;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<IProjectRepository>();
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.context.DisposeAsync();
        }

        [Test]
        public async Task VerifyReadForUpdateAsync()
        {
            var (project, _, branch) = await this.context.CreateProjectAsync();

            await using var holder = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            await using var waiter = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var held = await this.repository.ReadForUpdateAsync(holder, project.Id, CancellationToken.None);
            var missing = await this.repository.ReadForUpdateAsync(holder, Guid.NewGuid(), CancellationToken.None);
            var waiting = this.repository.ReadForUpdateAsync(waiter, project.Id, CancellationToken.None);
            var delay = Task.Delay(TimeSpan.FromMilliseconds(300));
            var waitedForTheLock = await Task.WhenAny(waiting, delay) == delay;

            await holder.CommitAsync(CancellationToken.None);
            var released = await waiting;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(held.Value.DefaultBranch, Is.EqualTo(branch.Id));
                Assert.That(missing.FirstError.Code, Is.EqualTo("project.notFound"));
                Assert.That(waitedForTheLock, Is.True);
                Assert.That(released.Value.Id, Is.EqualTo(project.Id));
            }
        }

        [Test]
        public async Task VerifyLockIdentifierAsync()
        {
            var unusedId = Guid.NewGuid();

            await using var holder = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            await using var waiter = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            await using var other = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var held = await this.repository.LockIdentifierAsync(holder, unusedId, CancellationToken.None);
            var otherIdentifier = await this.repository.LockIdentifierAsync(other, Guid.NewGuid(), CancellationToken.None);
            var waiting = this.repository.LockIdentifierAsync(waiter, unusedId, CancellationToken.None);
            var delay = Task.Delay(TimeSpan.FromMilliseconds(300));
            var waitedForTheLock = await Task.WhenAny(waiting, delay) == delay;

            await holder.CommitAsync(CancellationToken.None);
            var released = await waiting;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(held.IsError, Is.False);
                Assert.That(otherIdentifier.IsError, Is.False);
                Assert.That(waitedForTheLock, Is.True);
                Assert.That(released.IsError, Is.False);
            }
        }

        [Test]
        public async Task DeleteAsync_WhileAUsageOfTheProjectCommits_AnswersAConflict()
        {
            var (usedProject, usedRoot, _) = await this.context.CreateProjectAsync();
            var (usingProject, usingRoot, _) = await this.context.CreateProjectAsync();
            var usingCommit = new Commit { Id = Guid.NewGuid(), OwningProject = usingProject.Id, Created = this.context.NextCreated(), PreviousCommits = [usingRoot.Id] };
            var usage = RepositoryTestContext.Version(new ProjectUsage { Id = Guid.NewGuid(), UsedProject = usedProject.Id, UsedProjectCommit = usedRoot.Id });
            usage.Commit = usingCommit.Id;

            await using var usingTransaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            await using var deletingTransaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            await this.context.Get<ICommitRepository>().CreateAsync(usingTransaction, usingCommit, CancellationToken.None);
            var usageWritten = await this.context.Get<IDataVersionRepository>().CreateChangeAsync(usingTransaction, [usage], CancellationToken.None);

            var deleting = this.repository.DeleteAsync(deletingTransaction, usedProject.Id, CancellationToken.None);
            var delay = Task.Delay(TimeSpan.FromMilliseconds(300));
            var waitedForTheUsage = await Task.WhenAny(deleting, delay) == delay;

            await usingTransaction.CommitAsync(CancellationToken.None);
            var deleted = await deleting;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(usageWritten.IsError, Is.False);
                Assert.That(waitedForTheUsage, Is.True);
                Assert.That(deleted.FirstError.Code, Is.EqualTo("project.used"));
            }
        }

        [Test]
        public async Task DeleteAsync_WhileAChangeCreatesAUsageOfTheProject_DeletesWithoutDeadlock()
        {
            var (usedProject, usedRoot, _) = await this.context.CreateProjectAsync();
            var usedElement = RepositoryTestContext.CreateNamespace("used");
            var usedCommit = await this.context.CommitAsync(usedProject.Id, [usedRoot.Id], RepositoryTestContext.Version(usedElement));
            var (usingProject, usingRoot, _) = await this.context.CreateProjectAsync();
            var usingCommit = new Commit { Id = Guid.NewGuid(), OwningProject = usingProject.Id, Created = this.context.NextCreated(), PreviousCommits = [usingRoot.Id] };
            var client = RepositoryTestContext.CreateNamespace("client");
            var dependency = new Dependency { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Client = [client.Id], Supplier = [usedElement.Id] };
            DataVersion[] change =
            [
                RepositoryTestContext.Version(client),
                RepositoryTestContext.Version(dependency),
                RepositoryTestContext.Version(new ProjectUsage { Id = Guid.NewGuid(), UsedProject = usedProject.Id, UsedProjectCommit = usedCommit.Id })
            ];

            foreach (var version in change)
            {
                version.Commit = usingCommit.Id;
            }

            await using var deletingTransaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            await using var usingTransaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            await deletingTransaction.ExecuteReaderAsync("SELECT TRUE FROM sysml2.project WHERE id = @id FOR UPDATE", [new NpgsqlParameter("id", usedProject.Id)],
                reader => reader.GetBoolean(0), CancellationToken.None);
            await this.context.Get<ICommitRepository>().CreateAsync(usingTransaction, usingCommit, CancellationToken.None);
            var usageWriting = this.context.Get<IDataVersionRepository>().CreateChangeAsync(usingTransaction, change, CancellationToken.None);
            await Task.Delay(TimeSpan.FromMilliseconds(300));

            var deleted = await this.repository.DeleteAsync(deletingTransaction, usedProject.Id, CancellationToken.None);
            await deletingTransaction.CommitAsync(CancellationToken.None);
            var usageWritten = await usageWriting;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);
                Assert.That(usageWritten.FirstError.Code, Is.EqualTo("store.reference"));
            }
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            var (project, _, branch) = await this.context.CreateProjectAsync();

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, project.Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.CreateAsync(null, project, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(read.Value.Name, Is.EqualTo(project.Name));
                Assert.That(read.Value.Alias, Is.EqualTo([project.Name]));
                Assert.That(read.Value.Description, Is.EqualTo("the project"));
                Assert.That(read.Value.Created, Is.EqualTo(project.Created));
                Assert.That(read.Value.DefaultBranch, Is.EqualTo(branch.Id));
            }
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            var (project, _, _) = await this.context.CreateProjectAsync();

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, project.Id, CancellationToken.None));
            var missing = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, Guid.NewGuid(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.ReadByIdAsync(null, project.Id, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(read.Value.Id, Is.EqualTo(project.Id));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Code, Is.EqualTo("project.notFound"));
            }
        }

        [Test]
        public async Task VerifyReadAsync()
        {
            List<Guid> created = [];

            for (var projectIndex = 0; projectIndex < 3; projectIndex++)
            {
                created.Add((await this.context.CreateProjectAsync()).Project.Id);
            }

            List<Guid> forward = [];
            var queryParameters = new QueryParameters { PageSize = 2 };
            PagedResult<Project> page;

            do
            {
                page = (await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadAsync(transaction, queryParameters, CancellationToken.None))).Value;
                forward.AddRange(page.Records.Select(record => record.Id));
                queryParameters = new QueryParameters { PageSize = 2, PageAfter = page.Next };
            }
            while (page.Next.HasValue);

            List<Guid> backward = [.. page.Records.Select(record => record.Id)];
            var previous = page.Previous;

            while (previous.HasValue)
            {
                var before = previous;
                var earlier = (await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadAsync(transaction, new QueryParameters { PageSize = 2, PageBefore = before },
                    CancellationToken.None))).Value;

                backward.InsertRange(0, earlier.Records.Select(record => record.Id));
                previous = earlier.Previous;
            }

            var invalid = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadAsync(transaction, new QueryParameters { PageAfter = new Page("not a cursor") },
                CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(forward.Where(created.Contains), Is.EqualTo(created));
                Assert.That(forward, Is.Unique);
                Assert.That(backward, Is.EqualTo(forward));
                Assert.That(invalid.FirstError.Code, Is.EqualTo("page.cursor.invalid"));
            }
        }

        [Test]
        public async Task VerifyReadByFilterAsync()
        {
            var (project, _, _) = await this.context.CreateProjectAsync();

            var byName = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByFilterAsync(transaction, SearchFilter.EqualTo("name", project.Name),
                new QueryParameters(), CancellationToken.None));
            var notNamed = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByFilterAsync(transaction,
                SearchFilter.And(SearchFilter.EqualTo("id", project.Id), SearchFilter.EqualTo("name", project.Name).Negate()), new QueryParameters(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByFilterAsync(transaction, null, new QueryParameters(), CancellationToken.None)),
                    Throws.TypeOf<ArgumentNullException>());
                Assert.That(byName.Value.Records.Select(record => record.Id), Is.EqualTo([project.Id]));
                Assert.That(notNamed.Value.Records, Is.Empty);
            }
        }

        [Test]
        public async Task VerifyUpdateAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var otherBranch = new Branch { Id = Guid.NewGuid(), Name = "other", OwningProject = project.Id, Head = root.Id, Created = this.context.NextCreated() };

            await RepositoryTestContext.WriteAsync(transaction => this.context.Get<IBranchRepository>().CreateAsync(transaction, otherBranch, CancellationToken.None));

            project.Name = "renamed";
            project.DefaultBranch = otherBranch.Id;

            ErrorOr<Project> updated = default;
            await RepositoryTestContext.WriteAsync(async transaction => updated = await this.repository.UpdateAsync(transaction, project, CancellationToken.None));

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, project.Id, CancellationToken.None));

            ErrorOr<Project> missing = default;
            await RepositoryTestContext.WriteAsync(async transaction =>
                missing = await this.repository.UpdateAsync(transaction, new Project { Id = Guid.NewGuid() }, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.IsError, Is.False);
                Assert.That(read.Value.Name, Is.EqualTo("renamed"));
                Assert.That(read.Value.DefaultBranch, Is.EqualTo(otherBranch.Id));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
            }
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            await this.context.CommitAsync(project.Id, [root.Id], RepositoryTestContext.Version(RepositoryTestContext.CreateNamespace("package")));

            ErrorOr<Deleted> deleted = default;
            await RepositoryTestContext.WriteAsync(async transaction => deleted = await this.repository.DeleteAsync(transaction, project.Id, CancellationToken.None));

            ErrorOr<Deleted> missing = default;
            await RepositoryTestContext.WriteAsync(async transaction => missing = await this.repository.DeleteAsync(transaction, project.Id, CancellationToken.None));

            var (usedProject, usedRoot, _) = await this.context.CreateProjectAsync();
            var (usingProject, usingRoot, _) = await this.context.CreateProjectAsync();
            await this.context.CommitAsync(usingProject.Id, [usingRoot.Id],
                RepositoryTestContext.Version(new ProjectUsage { Id = Guid.NewGuid(), UsedProject = usedProject.Id, UsedProjectCommit = usedRoot.Id }));

            ErrorOr<Deleted> used = default;
            await RepositoryTestContext.WriteAsync(async transaction => used = await this.repository.DeleteAsync(transaction, usedProject.Id, CancellationToken.None));

            ErrorOr<Deleted> released = default;
            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                await this.repository.DeleteAsync(transaction, usingProject.Id, CancellationToken.None);
                released = await this.repository.DeleteAsync(transaction, usedProject.Id, CancellationToken.None);
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False);
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(used.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(used.FirstError.Code, Is.EqualTo("project.used"));
                Assert.That(released.IsError, Is.False);
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM sysml2.element_version WHERE project_id = @id", new NpgsqlParameter("id", project.Id)),
                    Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM sysml2.commit WHERE project_id = @id", new NpgsqlParameter("id", project.Id)), Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM sysml2.data_identity WHERE project_id = @id", new NpgsqlParameter("id", project.Id)),
                    Is.Zero);
            }
        }
    }
}
