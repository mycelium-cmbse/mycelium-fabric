// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadGraphConcurrencyIntegrationTestFixture.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Reflection;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging.Testing;
    using Microsoft.Extensions.Options;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Extensions;
    using Mycelium.Fabric.ConcurrentServer.Hosting;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    using Npgsql;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class HeadGraphConcurrencyIntegrationTestFixture
    {
        private const string BlockedOnLockSql = "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'";

        private static readonly MethodInfo ExecuteReaderMethod = typeof(ISqlTransaction).GetMethod(nameof(ISqlTransaction.ExecuteReaderAsync));

        private static readonly TimeSpan CompletionBound = TimeSpan.FromSeconds(30);

        private static readonly TimeSpan NotWaitingBound = TimeSpan.FromSeconds(10);

        private readonly HeadRepository head = new();

        private ServiceProvider services;

        private Guid projectId;

        private Guid mainBranchId;

        private Guid olderCommitId;

        private Guid headCommitId;

        private Namespace root;

        [OneTimeSetUp]
        public void OneTimeSetUp()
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
                .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.services.DisposeAsync();
        }

        [SetUp]
        public async Task SetUp()
        {
            var project = await this.CreateProjectAsync("concurrency");
            this.projectId = project.Id;
            this.mainBranchId = project.DefaultBranch;
            this.root = Named("root");

            var older = await this.InProjectAsync(this.projectId, versioning => versioning.CreateCommitAsync([Version(this.root)], null,
                new Commit { OwningProject = this.projectId }, CancellationToken.None));

            var current = await this.InProjectAsync(this.projectId, versioning => versioning.CreateCommitAsync([Version(Named("later"))], null,
                new Commit { OwningProject = this.projectId }, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(older.IsError, Is.False, () => older.FirstError.Description);
                Assert.That(current.IsError, Is.False, () => current.FirstError.Description);
            }

            this.olderCommitId = older.Value.Id;
            this.headCommitId = current.Value.Id;
        }

        [Test]
        public async Task CreateBranchAsync_WhileACommitHoldsItsBranch_CompletesWithoutDeadlock()
        {
            await using var inFlight = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            var opened = await this.OpenCommitAsync(inFlight);

            var creating = this.InProjectAsync(this.projectId, versioning => versioning.CreateBranchAsync(
                new Branch { OwningProject = this.projectId, Name = "created meanwhile", Head = this.olderCommitId }, CancellationToken.None));

            await WaitUntilBlockedAsync();
            var referenced = await this.ReferenceFromOpenCommitAsync(inFlight, opened);
            await inFlight.RollbackAsync(CancellationToken.None);
            var created = await creating.WaitAsync(CompletionBound);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(opened.Errors, Is.Empty);
                Assert.That(referenced.IsError, Is.False, () => referenced.FirstError.Description);
                Assert.That(created.IsError, Is.False, () => created.FirstError.Description);
                Assert.That(await HeadRowsAsync(created.Value.Id), Is.EqualTo(1));
            }
        }

        [Test]
        public async Task CreateBranchAsync_WhileACommitHoldsTheSourceBranch_DoesNotWaitForIt()
        {
            await using var inFlight = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            var bounded = await inFlight.ExecuteNonQueryAsync("SET LOCAL statement_timeout = '5s'", [], CancellationToken.None);
            var opened = await this.OpenCommitAsync(inFlight);

            var atHead = this.InProjectAsync(this.projectId, versioning => versioning.CreateBranchAsync(
                new Branch { OwningProject = this.projectId, Name = "at the head meanwhile", Head = this.headCommitId }, CancellationToken.None));

            var atOlder = this.InProjectAsync(this.projectId, versioning => versioning.CreateBranchAsync(
                new Branch { OwningProject = this.projectId, Name = "at an older commit meanwhile", Head = this.olderCommitId }, CancellationToken.None));

            var creations = Task.WhenAll(atHead, atOlder);
            var completedWhileHeld = await Task.WhenAny(creations, Task.Delay(NotWaitingBound)) == creations;
            var referenced = await this.ReferenceFromOpenCommitAsync(inFlight, opened);
            await inFlight.RollbackAsync(CancellationToken.None);
            await creations.WaitAsync(CompletionBound);

            var after = await this.InProjectAsync(this.projectId, versioning => versioning.CreateCommitAsync([Version(Named("after the creations"))], null,
                new Commit { OwningProject = this.projectId }, CancellationToken.None)).WaitAsync(CompletionBound);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bounded.IsError, Is.False, () => bounded.FirstError.Description);
                Assert.That(opened.Errors, Is.Empty);
                Assert.That(completedWhileHeld, Is.True);
                Assert.That(referenced.IsError, Is.False, () => referenced.FirstError.Description);
                Assert.That(atHead.Result.IsError, Is.False, () => atHead.Result.FirstError.Description);
                Assert.That(atOlder.Result.IsError, Is.False, () => atOlder.Result.FirstError.Description);
                Assert.That(after.IsError, Is.False, () => after.FirstError.Description);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await HeadRowsAsync(atHead.Result.Value.Id), Is.EqualTo(2));
                Assert.That(await HeadRowsAsync(atOlder.Result.Value.Id), Is.EqualTo(1));
                Assert.That(await HeadRowsAsync(this.mainBranchId), Is.EqualTo(3));
            }
        }

        [Test]
        public async Task DeleteBranchAsync_WhileACommitHoldsAnotherBranch_CompletesWithoutDeadlock()
        {
            var other = await this.CreateBranchAsync("deleted meanwhile");

            await using var inFlight = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            var opened = await this.OpenCommitAsync(inFlight);

            var deleting = this.InProjectAsync(this.projectId, versioning => versioning.DeleteBranchAsync(this.projectId, other, CancellationToken.None));

            await WaitUntilBlockedAsync();
            var referenced = await this.ReferenceFromOpenCommitAsync(inFlight, opened);
            await inFlight.RollbackAsync(CancellationToken.None);
            var deleted = await deleting.WaitAsync(CompletionBound);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(opened.Errors, Is.Empty);
                Assert.That(referenced.IsError, Is.False, () => referenced.FirstError.Description);
                Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);
                Assert.That(await HeadRowsAsync(other), Is.EqualTo(1));
                Assert.That(await HeadRowsAsync(this.mainBranchId), Is.EqualTo(2));
            }

            var olderState = await this.ReadBoundedAsync(this.projectId, this.olderCommitId);
            var reclaimer = new HeadPartitionReclaimer(PostgreSqlTestHost.DataSource, Options.Create(new HeadPartitionReclaimerOptions()),
                new FakeLogger<HeadPartitionReclaimer>());
            var reclaimed = await reclaimer.ReclaimAsync(CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(olderState.Value.Records.Select(data => data.Id), Is.EqualTo([this.root.Id]));
                Assert.That(reclaimed, Is.GreaterThanOrEqualTo(2));
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM pg_class WHERE relname = @elements",
                    new NpgsqlParameter("elements", $"head_element_{other:N}")), Is.Zero);
            }
        }

        [Test]
        public async Task DeleteBranchAsync_WhileAHeadReadIsOpen_BlocksNeitherTheDeleteNorNewReads()
        {
            var other = await this.CreateBranchAsync("deleted while read");
            var otherProject = await this.CreateProjectAsync("read meanwhile");
            var readable = Named("readable");

            var otherHead = await this.InProjectAsync(otherProject.Id, versioning => versioning.CreateCommitAsync([Version(readable)], null,
                new Commit { OwningProject = otherProject.Id }, CancellationToken.None));

            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(this.projectId);
            await using var openReader = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadOnly);

            var openRead = await scope.ServiceProvider.GetRequiredService<IDataRepository>()
                .ReadAsync<IData>(openReader, this.headCommitId, new QueryParameters(), CancellationToken.None);

            var deleting = this.InProjectAsync(this.projectId, versioning => versioning.DeleteBranchAsync(this.projectId, other, CancellationToken.None));

            await WaitUntilBlockedAsync();
            var sameProjectRead = await this.ReadBoundedAsync(this.projectId, this.headCommitId);
            var otherProjectRead = await this.ReadBoundedAsync(otherProject.Id, otherHead.Value.Id);
            var deletedWhileReading = await Task.WhenAny(deleting, Task.Delay(NotWaitingBound)) == deleting;
            await openReader.RollbackAsync(CancellationToken.None);
            var deleted = await deleting.WaitAsync(CompletionBound);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(openRead.IsError, Is.False, () => openRead.FirstError.Description);
                Assert.That(sameProjectRead.IsError, Is.False, () => sameProjectRead.FirstError.Description);
                Assert.That(otherProjectRead.IsError, Is.False, () => otherProjectRead.FirstError.Description);
                Assert.That(deletedWhileReading, Is.True);
                Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(sameProjectRead.Value.Records.Select(data => data.Id), Is.EquivalentTo(openRead.Value.Records.Select(data => data.Id)));
                Assert.That(otherProjectRead.Value.Records.Select(data => data.Id), Is.EqualTo([readable.Id]));
            }
        }

        [Test]
        public async Task DeleteBranchAsync_WhileAMergeHasReadItsState_CompletesWithoutDeadlock()
        {
            var other = await this.CreateBranchAsync("deleted during a merge");

            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(this.projectId);
            await using var merging = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var begun = await this.head.BeginChangeAsync(merging, this.mainBranchId, CancellationToken.None);

            var planned = await scope.ServiceProvider.GetRequiredService<ICommitGraphRepository>()
                .ReadVersionedDataAsync(merging, this.headCommitId, CancellationToken.None);

            var deleting = this.InProjectAsync(this.projectId, versioning => versioning.DeleteBranchAsync(this.projectId, other, CancellationToken.None));

            await WaitUntilBlockedAsync();

            var identity = await merging.ExecuteNonQueryAsync("INSERT INTO sysml2.data_identity (id, project_id, class_kind) VALUES (@id, @project, @kind)",
                [new NpgsqlParameter("id", Guid.NewGuid()), new NpgsqlParameter("project", this.projectId), new NpgsqlParameter("kind", (short)ClassKind.Namespace)],
                CancellationToken.None);

            await merging.RollbackAsync(CancellationToken.None);
            var deleted = await deleting.WaitAsync(CompletionBound);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(begun.IsError, Is.False, () => begun.FirstError.Description);
                Assert.That(planned.IsError, Is.False, () => planned.FirstError.Description);
                Assert.That(identity.IsError, Is.False, () => identity.FirstError.Description);
                Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);
            }
        }

        [Test]
        public async Task ReadAsync_WhenACommitLandsBetweenTheHeadLookupAndThePage_ReturnsTheStateAtTheCommit()
        {
            var landed = Named("landed meanwhile");
            var renamedRoot = new Namespace { Id = this.root.Id, ElementId = this.root.ElementId, DeclaredName = "renamed meanwhile" };
            ErrorOr<Commit> landing = default;
            var reads = 0;

            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(this.projectId);
            var repository = scope.ServiceProvider.GetRequiredService<IDataRepository>();

            await using var inner = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadOnly);
            var reader = new Mock<ISqlTransaction>();

            reader.Setup(transaction => transaction.ExecuteReaderAsync(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<DbParameter>>(),
                    It.IsAny<Func<DbDataReader, It.IsAnyType>>(), It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                {
                    // the commit lands after the head-branch lookup and before the page statement
                    if (++reads == 2)
                    {
                        landing = this.InProjectAsync(this.projectId, versioning => versioning.CreateCommitAsync([Version(landed), Version(renamedRoot)], null,
                            new Commit { OwningProject = this.projectId }, CancellationToken.None)).GetAwaiter().GetResult();
                    }

                    return ExecuteReaderMethod.MakeGenericMethod(invocation.Method.GetGenericArguments()).Invoke(inner, [.. invocation.Arguments]);
                }));

            var interleavedPage = await repository.ReadAsync<IData>(reader.Object, this.headCommitId, new QueryParameters(), CancellationToken.None);

            var foldedPage = await RepositoryTestContext.ReadAsync(transaction =>
                repository.ReadAsync<IData>(transaction, this.headCommitId, new QueryParameters(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reads, Is.GreaterThan(2));
                Assert.That(landing.IsError, Is.False, () => landing.FirstError.Description);
                Assert.That(interleavedPage.IsError, Is.False, () => interleavedPage.FirstError.Description);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Snapshot(interleavedPage.Value), Is.EquivalentTo(Snapshot(foldedPage.Value)));
                Assert.That(Snapshot(interleavedPage.Value), Does.Contain((this.root.Id, "root")));
                Assert.That(interleavedPage.Value.Records.Select(data => data.Id), Does.Not.Contain(landed.Id));
            }
        }

        private static Task<long> HeadRowsAsync(Guid branchId)
        {
            return PostgreSqlTestHost.CountAsync("SELECT count(*) FROM fabric.head_element WHERE branch_id = @branch", new NpgsqlParameter("branch", branchId));
        }

        private static Namespace Named(string name) => new() { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = name };

        private static List<(Guid Id, string Name)> Snapshot(PagedResult<IData> page)
        {
            return [.. page.Records.Select(data => (data.Id, (data as IElement)?.DeclaredName))];
        }

        private static DataVersion Version(Namespace payload) => new() { Identity = new DataIdentity { Id = payload.Id }, Payload = payload };

        private static async Task WaitUntilBlockedAsync()
        {
            var deadline = DateTime.UtcNow.AddSeconds(3);

            while (DateTime.UtcNow < deadline && await PostgreSqlTestHost.CountAsync(BlockedOnLockSql) == 0)
            {
                await Task.Delay(50);
            }
        }

        private async Task<Guid> CreateBranchAsync(string name)
        {
            var created = await this.InProjectAsync(this.projectId, versioning => versioning.CreateBranchAsync(
                new Branch { OwningProject = this.projectId, Name = name, Head = this.olderCommitId }, CancellationToken.None));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            return created.Value.Id;
        }

        private async Task<Project> CreateProjectAsync(string name)
        {
            await using var scope = this.services.CreateAsyncScope();

            var project = await scope.ServiceProvider.GetRequiredService<IProjectService>()
                .CreateProjectAsync(new Project { Name = $"{name} {Guid.NewGuid()}" }, CancellationToken.None);

            Assert.That(project.IsError, Is.False, () => project.FirstError.Description);

            return project.Value;
        }

        private async Task<TResult> InProjectAsync<TResult>(Guid project, Func<IProjectDataVersioningService, Task<TResult>> operation)
        {
            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(project);

            return await operation(scope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>());
        }

        private async Task<OpenedCommit> OpenCommitAsync(ISqlTransaction transaction)
        {
            var opened = new OpenedCommit(Guid.NewGuid(), Guid.NewGuid());
            var begun = await this.head.BeginChangeAsync(transaction, this.mainBranchId, CancellationToken.None);

            var identity = await transaction.ExecuteNonQueryAsync("INSERT INTO sysml2.data_identity (id, project_id, class_kind) VALUES (@id, @project, @kind)",
                [new NpgsqlParameter("id", opened.IdentityId), new NpgsqlParameter("project", this.projectId), new NpgsqlParameter("kind", (short)ClassKind.Namespace)],
                CancellationToken.None);

            var put = await this.head.PutAsync(transaction, this.mainBranchId, this.projectId,
                [new HeadElement(opened.IdentityId, opened.VersionId, ClassKind.Namespace, null, false, false, false, [])], CancellationToken.None);

            opened.Errors.AddRange([.. begun.ErrorsOrEmptyList, .. identity.ErrorsOrEmptyList, .. put.ErrorsOrEmptyList]);

            return opened;
        }

        private async Task<ErrorOr<PagedResult<IData>>> ReadBoundedAsync(Guid project, Guid commitId)
        {
            await using var scope = this.services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(project);
            await using var reader = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadOnly);

            var bounded = await reader.ExecuteNonQueryAsync("SET LOCAL statement_timeout = '3s'", [], CancellationToken.None);

            return bounded.IsError
                ? bounded.Errors
                : await scope.ServiceProvider.GetRequiredService<IDataRepository>().ReadAsync<IData>(reader, commitId, new QueryParameters(), CancellationToken.None);
        }

        private async Task<ErrorOr<Success>> ReferenceFromOpenCommitAsync(ISqlTransaction transaction, OpenedCommit opened)
        {
            var version = await transaction.ExecuteNonQueryAsync("""
                INSERT INTO sysml2.element_version (project_id, version_id, identity_id, commit_id, class_kind, element_id, is_implied_included, stored_json)
                VALUES (@project, @version, @id, @commit, @kind, @id::text, false, '{}'::jsonb)
                """,
            [
                new NpgsqlParameter("project", this.projectId), new NpgsqlParameter("version", opened.VersionId), new NpgsqlParameter("id", opened.IdentityId),
                new NpgsqlParameter("commit", this.headCommitId), new NpgsqlParameter("kind", (short)ClassKind.Namespace)
            ], CancellationToken.None);

            return version.IsError
                ? version.Errors
                : await this.head.PutAsync(transaction, this.mainBranchId, this.projectId,
                    [new HeadElement(opened.IdentityId, opened.VersionId, ClassKind.Namespace, null, false, false, false, [new HeadReference("example", this.root.Id, false)])],
                    CancellationToken.None);
        }

        private sealed record OpenedCommit(Guid IdentityId, Guid VersionId)
        {
            public List<Error> Errors { get; } = [];
        }
    }
}
