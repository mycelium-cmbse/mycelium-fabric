// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadPartitionReclaimerTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Integration
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.ConcurrentServer.Hosting;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;

    using Npgsql;

    using SysML2.NET.Core;

    [TestFixture]
    [Category("Integration")]
    public class HeadPartitionReclaimerTestFixture
    {
        private const string InsertBranchSql = "INSERT INTO sysml2.branch (id, project_id, name, head_commit_id) VALUES (@branch, @project, @name, @commit)";

        [Test]
        public async Task VerifyReclaimAsync()
        {
            Assert.That(() => new HeadPartitionReclaimer(null, Options.Create(new HeadPartitionReclaimerOptions()), new FakeLogger<HeadPartitionReclaimer>()),
                Throws.TypeOf<ArgumentNullException>());

            var projectId = await PostgreSqlTestHost.SeedProjectAsync();
            var commitId = await PostgreSqlTestHost.SeedCommitAsync(projectId);
            Guid[] branches = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
            var (live, deleted, missing) = (branches[0], branches[1], branches[2]);
            var head = new HeadRepository();
            var heldId = Guid.NewGuid();
            await PostgreSqlTestHost.SeedIdentitiesAsync(projectId, ClassKind.Namespace, [heldId]);

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                foreach (var branch in branches)
                {
                    var inserted = await transaction.ExecuteNonQueryAsync(InsertBranchSql,
                    [
                        new NpgsqlParameter("branch", branch), new NpgsqlParameter("project", projectId), new NpgsqlParameter("name", branch.ToString()),
                        new NpgsqlParameter("commit", commitId)
                    ], CancellationToken.None);

                    var created = await head.CreateHeadAsync(transaction, branch, null, CancellationToken.None);
                    var put = await head.PutAsync(transaction, branch, projectId, [new HeadElement(heldId, Guid.NewGuid(), ClassKind.Namespace, null, false, false, false, [])],
                        CancellationToken.None);

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(inserted.IsError, Is.False, () => inserted.FirstError.Description);
                        Assert.That(created.IsError, Is.False, () => created.FirstError.Description);
                        Assert.That(put.IsError, Is.False, () => put.FirstError.Description);
                    }
                }

                var marked = await transaction.ExecuteNonQueryAsync("UPDATE sysml2.branch SET deleted = now() WHERE id = @branch", [new NpgsqlParameter("branch", deleted)],
                    CancellationToken.None);

                var removed = await transaction.ExecuteNonQueryAsync("DELETE FROM sysml2.branch WHERE id = @branch", [new NpgsqlParameter("branch", missing)],
                    CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(marked.Value, Is.EqualTo(1));
                    Assert.That(removed.Value, Is.EqualTo(1));
                }
            });

            Assert.That(await HeadRowsAsync(deleted), Is.EqualTo(1));

            var logger = new FakeLogger<HeadPartitionReclaimer>();
            var reclaimer = new HeadPartitionReclaimer(PostgreSqlTestHost.DataSource, Options.Create(new HeadPartitionReclaimerOptions()), logger);

            var reclaimed = await reclaimer.ReclaimAsync(CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reclaimed, Is.GreaterThanOrEqualTo(4));
                Assert.That(await PartitionsAsync(deleted), Is.Zero);
                Assert.That(await PartitionsAsync(missing), Is.Zero);
                Assert.That(await PartitionsAsync(live), Is.EqualTo(2));
                Assert.That(await HeadRowsAsync(live), Is.EqualTo(1));
                Assert.That(logger.LatestRecord.Level, Is.EqualTo(LogLevel.Information));
                Assert.That(logger.LatestRecord.Message, Is.EqualTo($"Reclaimed {reclaimed} head graph partitions of deleted branches"));
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await reclaimer.ReclaimAsync(CancellationToken.None), Is.Zero);
                Assert.That(logger.Collector.Count, Is.EqualTo(1));
                Assert.That(await PartitionsAsync(live), Is.EqualTo(2));
            }
        }

        private static Task<long> HeadRowsAsync(Guid branchId)
        {
            return PostgreSqlTestHost.CountAsync("SELECT count(*) FROM fabric.head_element WHERE branch_id = @branch", new NpgsqlParameter("branch", branchId));
        }

        private static Task<long> PartitionsAsync(Guid branchId)
        {
            return PostgreSqlTestHost.CountAsync("SELECT count(*) FROM pg_class WHERE relname IN (@elements, @references)",
                new NpgsqlParameter("elements", $"head_element_{branchId:N}"), new NpgsqlParameter("references", $"head_reference_{branchId:N}"));
        }
    }
}
