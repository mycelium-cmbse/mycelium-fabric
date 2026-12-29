// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadRepositoryTestFixture.cs" company="Starion Group S.A.">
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
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.Core;

    [TestFixture]
    [Category("Integration")]
    public class HeadRepositoryTestFixture
    {
        private const string SeedIdentitiesSql = """
            INSERT INTO sysml2.data_identity (id, project_id, class_kind)
            SELECT id, @project, kind FROM jsonb_to_recordset(@seed) AS seed (id uuid, kind smallint)
            """;

        private const string SeedVersionsSql = """
            INSERT INTO sysml2.element_version (project_id, version_id, identity_id, commit_id, class_kind, element_id, is_implied_included, stored_json, owning_relationship)
            SELECT @project, id, id, @commit, kind, id::text, false, '{}'::jsonb, CASE WHEN relationship THEN NULL ELSE owner END
            FROM jsonb_to_recordset(@seed) AS seed (id uuid, kind smallint, owner uuid, relationship boolean);

            INSERT INTO sysml2.relationship_version (project_id, version_id, class_kind, is_implied, owning_related_element)
            SELECT @project, id, kind, false, owner
            FROM jsonb_to_recordset(@seed) AS seed (id uuid, kind smallint, owner uuid, relationship boolean)
            WHERE relationship
            """;

        private const string InsertBranchSql = "INSERT INTO sysml2.branch (id, project_id, name, head_commit_id) VALUES (@branch, @project, @name, @commit)";

        private const string HeadElementsSql = "SELECT identity_id, version_id, owner_id, is_relationship FROM fabric.head_element WHERE branch_id = @branch";

        private const string HeadReferencesSql = """
            SELECT source_id, property, ordinal, target_id, is_relationship_end FROM fabric.head_reference WHERE branch_id = @branch
            """;

        private readonly HeadRepository head = new();

        private Guid projectId;

        private Guid rootCommitId;

        private Guid branchId;

        private Guid package;

        private Guid definitionMembership;

        private Guid definition;

        private Guid usageMembership;

        private Guid usage;

        private Guid typing;

        private Guid namespaceMembership;

        private Guid referrer;

        [SetUp]
        public async Task SetUp()
        {
            this.projectId = await PostgreSqlTestHost.SeedProjectAsync();
            this.rootCommitId = await PostgreSqlTestHost.SeedCommitAsync(this.projectId);
            this.branchId = Guid.NewGuid();
            this.package = Guid.NewGuid();
            this.definitionMembership = Guid.NewGuid();
            this.definition = Guid.NewGuid();
            this.usageMembership = Guid.NewGuid();
            this.usage = Guid.NewGuid();
            this.typing = Guid.NewGuid();
            this.namespaceMembership = Guid.NewGuid();
            this.referrer = Guid.NewGuid();

            var seed = Seed(
                (this.package, ClassKind.Package, null, false),
                (this.definitionMembership, ClassKind.OwningMembership, this.package, true),
                (this.definition, ClassKind.PartDefinition, this.definitionMembership, false),
                (this.usageMembership, ClassKind.OwningMembership, this.package, true),
                (this.usage, ClassKind.PartUsage, this.usageMembership, false),
                (this.typing, ClassKind.FeatureTyping, this.usage, true),
                (this.namespaceMembership, ClassKind.OwningMembership, this.package, true),
                (this.referrer, ClassKind.Namespace, this.namespaceMembership, false));

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                await this.InsertBranchAsync(transaction, this.branchId, "main");
                await ExecuteAsync(transaction, SeedIdentitiesSql, this.ProjectParameter(), seed);
                await ExecuteAsync(transaction, SeedVersionsSql, this.ProjectParameter(), new NpgsqlParameter("commit", this.rootCommitId), seed);
                Succeeded(await this.head.CreateHeadAsync(transaction, this.branchId, null, CancellationToken.None));
                Succeeded(await this.head.LoadHeadAsync(transaction, this.branchId, this.projectId, this.rootCommitId, CancellationToken.None));
                Succeeded(await this.head.PutAsync(transaction, this.branchId, this.projectId, [this.Typing(), this.Referrer()], CancellationToken.None));
            });
        }

        [Test]
        public async Task VerifyPutAsync()
        {
            var foreignProjectId = await PostgreSqlTestHost.SeedProjectAsync();
            var foreignId = Guid.NewGuid();
            await PostgreSqlTestHost.SeedIdentitiesAsync(foreignProjectId, ClassKind.Namespace, [foreignId]);

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                Assert.That(await ReadHeadReferencesAsync(transaction, this.branchId), Is.EquivalentTo([
                    (this.typing, "typedFeature", 0, this.usage, true),
                    (this.typing, "type", 1, this.definition, true),
                    (this.referrer, "example", 0, this.definition, false)
                ]));

                var retyped = new HeadElement(this.typing, this.typing, ClassKind.FeatureTyping, this.usage, false, true, false,
                    [new HeadReference("typedFeature", this.usage, true)]);

                var crossProject = new HeadElement(this.referrer, this.referrer, ClassKind.Namespace, this.namespaceMembership, true, false, false,
                    [new HeadReference("example", foreignId, false)]);

                Succeeded(await this.head.PutAsync(transaction, this.branchId, this.projectId, [retyped, crossProject], CancellationToken.None));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(await ReadHeadReferencesAsync(transaction, this.branchId), Is.EqualTo([(this.typing, "typedFeature", 0, this.usage, true)]));
                    Assert.That(await ReadHeadElementsAsync(transaction, this.branchId), Has.Count.EqualTo(8));
                }
            });
        }

        [Test]
        public async Task VerifyBeginChangeAsync()
        {
            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                Assert.That((await this.head.BeginChangeAsync(transaction, this.branchId, CancellationToken.None)).Value, Is.EqualTo(this.rootCommitId));
            });

            await using var unknownBranch = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            var begun = await this.head.BeginChangeAsync(unknownBranch, Guid.NewGuid(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(begun.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(begun.FirstError.Code, Is.EqualTo("store.notFound"));
            }
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                Succeeded(await this.head.BeginChangeAsync(transaction, this.branchId, CancellationToken.None));

                var deleted = await this.head.DeleteAsync(transaction, this.branchId, this.definition, CancellationToken.None);
                var deletedAgain = await this.head.DeleteAsync(transaction, this.branchId, this.definition, CancellationToken.None);
                var changes = await this.head.ReadChangesAsync(transaction, this.branchId, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);
                    Assert.That(deleted.Value, Is.True);
                    Assert.That(deletedAgain.Value, Is.False);
                    Assert.That(changes.Value, Does.Contain(new HeadChange(this.definition, true)));
                    Assert.That(changes.Value, Does.Contain(new HeadChange(this.typing, true)));
                    Assert.That(changes.Value, Does.Contain(new HeadChange(this.referrer, false)));
                    Assert.That(await ReadHeadReferencesAsync(transaction, this.branchId), Is.Empty);
                }
            });
        }

        [Test]
        public async Task VerifyReadOwnershipCyclesAsync()
        {
            var relationship = Guid.NewGuid();
            var owningRelationship = Guid.NewGuid();
            await PostgreSqlTestHost.SeedIdentitiesAsync(this.projectId, ClassKind.OwningMembership, [relationship, owningRelationship]);

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                var acyclic = await this.head.ReadOwnershipCyclesAsync(transaction, this.branchId, [this.usage, this.typing], CancellationToken.None);

                Succeeded(await this.head.PutAsync(transaction, this.branchId, this.projectId,
                    [new HeadElement(this.definitionMembership, this.definitionMembership, ClassKind.OwningMembership, this.definition, false, true, false, [])],
                    CancellationToken.None));

                var underDescendant = await this.head.ReadOwnershipCyclesAsync(transaction, this.branchId, [this.definitionMembership, this.definition],
                    CancellationToken.None);

                Succeeded(await this.head.PutAsync(transaction, this.branchId, this.projectId,
                [
                    new HeadElement(relationship, relationship, ClassKind.OwningMembership, this.package, false, true, false,
                        [new HeadReference("owningRelationship", owningRelationship, false, true)]),
                    new HeadElement(owningRelationship, owningRelationship, ClassKind.OwningMembership, relationship, false, true, false, [])
                ], CancellationToken.None));

                var throughOwningRelationship = await this.head.ReadOwnershipCyclesAsync(transaction, this.branchId, [relationship, owningRelationship],
                    CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(acyclic.IsError, Is.False, () => acyclic.FirstError.Description);
                    Assert.That(acyclic.Value, Is.Empty);
                    Assert.That(underDescendant.Value, Has.Count.EqualTo(1));
                    Assert.That(underDescendant.Value[0].Owners, Is.EquivalentTo([this.definitionMembership, this.definition]));
                    Assert.That(underDescendant.Value[0].Owners[^1], Is.EqualTo(underDescendant.Value[0].IdentityId));
                    Assert.That(throughOwningRelationship.Value, Has.Count.EqualTo(1));
                    Assert.That(throughOwningRelationship.Value[0].Owners, Is.EquivalentTo([relationship, owningRelationship]));
                }
            });
        }

        [Test]
        public async Task VerifyResetStagedHeadAsync()
        {
            var stagedId = Guid.NewGuid();
            var suffix = stagedId.ToString("N");

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                await this.InsertBranchAsync(transaction, stagedId, "staged");

                var staged = await this.head.StageHeadAsync(transaction, stagedId, this.branchId, CancellationToken.None);
                var stagedRows = await ReadAsync(transaction, $"SELECT count(*) FROM fabric.head_element_{suffix}", reader => reader.GetInt64(0));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(staged.Value, Is.EqualTo(this.rootCommitId));
                    Assert.That(stagedRows, Is.EqualTo([8L]));
                }

                Succeeded(await this.head.ResetStagedHeadAsync(transaction, stagedId, CancellationToken.None));

                var resetRows = await ReadAsync(transaction,
                    $"SELECT (SELECT count(*) FROM fabric.head_element_{suffix}) + (SELECT count(*) FROM fabric.head_reference_{suffix})", reader => reader.GetInt64(0));

                Succeeded(await this.head.AttachHeadAsync(transaction, stagedId, CancellationToken.None));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(resetRows, Is.EqualTo([0L]));
                    Assert.That(await ReadHeadElementsAsync(transaction, stagedId), Is.Empty);
                    Assert.That(await ReadHeadElementsAsync(transaction, this.branchId), Has.Count.EqualTo(8));
                }
            });

            await using var attachedReset = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            var refused = await this.head.ResetStagedHeadAsync(attachedReset, this.branchId, CancellationToken.None);

            Assert.That(refused.FirstError.Description, Does.StartWith("55006"));

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                Assert.That(await ReadHeadElementsAsync(transaction, this.branchId), Has.Count.EqualTo(8));
            });
        }

        private static NpgsqlParameter Seed(params (Guid Id, ClassKind Kind, Guid? Owner, bool IsRelationship)[] elements)
        {
            var seed = elements.Select(element => new { id = element.Id, kind = (short)element.Kind, owner = element.Owner, relationship = element.IsRelationship });

            return new NpgsqlParameter("seed", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(seed) };
        }

        private static async Task ExecuteAsync(ISqlTransaction transaction, string sql, params NpgsqlParameter[] parameters)
        {
            var executed = await transaction.ExecuteNonQueryAsync(sql, parameters, CancellationToken.None);

            Assert.That(executed.IsError, Is.False, () => executed.FirstError.Description);
        }

        private static async Task<IReadOnlyList<TRow>> ReadAsync<TRow>(ISqlTransaction transaction, string sql, Func<DbDataReader, TRow> readRow,
            params NpgsqlParameter[] parameters)
        {
            var rows = await transaction.ExecuteReaderAsync(sql, parameters, readRow, CancellationToken.None);

            Assert.That(rows.IsError, Is.False, () => rows.FirstError.Description);

            return rows.Value;
        }

        private static Task<IReadOnlyList<(Guid Identity, Guid Version, Guid? Owner, bool IsRelationship)>> ReadHeadElementsAsync(ISqlTransaction transaction, Guid branch)
        {
            return ReadAsync(transaction, HeadElementsSql,
                reader => (reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2), reader.GetBoolean(3)),
                new NpgsqlParameter("branch", branch));
        }

        private static Task<IReadOnlyList<(Guid Source, string Property, int Ordinal, Guid Target, bool IsEnd)>> ReadHeadReferencesAsync(ISqlTransaction transaction,
            Guid branch)
        {
            return ReadAsync(transaction, HeadReferencesSql, reader => (reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2), reader.GetGuid(3), reader.GetBoolean(4)),
                new NpgsqlParameter("branch", branch));
        }

        private static void Succeeded<TValue>(ErrorOr<TValue> result)
        {
            Assert.That(result.IsError, Is.False, () => result.FirstError.Description);
        }

        private Task InsertBranchAsync(ISqlTransaction transaction, Guid branch, string name)
        {
            return ExecuteAsync(transaction, InsertBranchSql, new NpgsqlParameter("branch", branch), this.ProjectParameter(), new NpgsqlParameter("name", name),
                new NpgsqlParameter("commit", this.rootCommitId));
        }

        private NpgsqlParameter ProjectParameter() => new("project", this.projectId);

        private HeadElement Referrer()
        {
            return new HeadElement(this.referrer, this.referrer, ClassKind.Namespace, this.namespaceMembership, true, false, false,
                [new HeadReference("example", this.definition, false)]);
        }

        private HeadElement Typing()
        {
            return new HeadElement(this.typing, this.typing, ClassKind.FeatureTyping, this.usage, false, true, false,
                [new HeadReference("typedFeature", this.usage, true), new HeadReference("type", this.definition, true)]);
        }
    }
}
