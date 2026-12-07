// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Head
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    /// <summary>
    /// The <see cref="IHeadRepository"/> over the <c>fabric</c> schema of PostgreSQL.
    /// </summary>
    public sealed class HeadRepository : IHeadRepository
    {
        /// <summary>
        /// Locks the branch row and returns its head commit.
        /// </summary>
        private const string BeginChangeSql = "SELECT fabric.begin_head_change(@branch_id)";

        /// <summary>
        /// Creates or replaces the elements, then replaces their references by those whose target is a data identity of the project.
        /// </summary>
        private const string PutSql = """
            SELECT fabric.put_head_element(@branch_id, element.identity_id, @project_id, element.version_id, element.owner_id, element.is_relationship)
            FROM unnest(@identity_ids, @version_ids, @owner_ids, @is_relationships) AS element(identity_id, version_id, owner_id, is_relationship);

            DELETE FROM fabric.head_reference WHERE branch_id = @branch_id AND source_id = ANY(@identity_ids);

            INSERT INTO fabric.head_reference (branch_id, source_id, property, ordinal, target_id, is_relationship_end)
            SELECT @branch_id, reference.source_id, reference.property, reference.ordinal, reference.target_id, reference.is_end
            FROM unnest(@source_ids, @properties, @ordinals, @target_ids, @is_ends) AS reference(source_id, property, ordinal, target_id, is_end)
            JOIN sysml2.data_identity AS target ON target.id = reference.target_id AND target.project_id = @project_id;
            """;

        /// <summary>
        /// Stages the partitions of a new branch, copied from another branch's head graph in one snapshot.
        /// </summary>
        private const string StageHeadSql = "SELECT fabric.stage_branch_head(@branch_id, @from_branch_id)";

        /// <summary>
        /// Rewinds a staged head graph for the data versioned since an older commit.
        /// </summary>
        private const string RewindStagedHeadSql = """
            SELECT fabric.rewind_staged_head(@branch_id, @project_id, @changed_ids, @identity_ids, @version_ids, @owner_ids, @is_relationships,
                @source_ids, @properties, @ordinals, @target_ids, @is_ends)
            """;

        /// <summary>
        /// Builds the keys and triggers of a staged head graph and attaches it.
        /// </summary>
        private const string AttachHeadSql = "SELECT fabric.attach_branch_head(@branch_id)";

        /// <summary>
        /// Deletes an element, reporting whether it was there.
        /// </summary>
        private const string DeleteSql = "SELECT fabric.delete_head_element(@branch_id, @identity_id)";

        /// <summary>
        /// Reads the dependencies of the written elements on missing data.
        /// </summary>
        private const string UnsettledSql = "SELECT identity_id, missing_id, kind FROM fabric.unsettled(@branch_id, @written_ids)";

        /// <summary>
        /// Reads what the cascade touched.
        /// </summary>
        private const string ChangesSql = "SELECT identity_id, is_deleted FROM fabric.head_changes(@branch_id)";

        /// <summary>
        /// Points the elements at their written versions, then checks the deferred foreign keys now rather than at commit.
        /// </summary>
        private const string SetVersionsSql = """
            SELECT fabric.set_head_versions(@branch_id, @identity_ids, @version_ids);

            SET CONSTRAINTS ALL IMMEDIATE;
            """;

        /// <summary>
        /// Gives whether the element partition of the branch exists.
        /// </summary>
        private const string ExistsSql = "SELECT to_regclass(format('fabric.head_element_%s', replace(@branch_id::text, '-', ''))) IS NOT NULL";

        /// <summary>
        /// Creates the partitions of the branch.
        /// </summary>
        private const string CreateHeadSql = "SELECT fabric.create_branch_head(@branch_id, @from_branch_id)";

        /// <summary>
        /// Loads the elements in effect at a commit.
        /// </summary>
        private const string LoadHeadSql = "SELECT fabric.load_head_elements(@branch_id, @project_id, @commit_id)";

        /// <summary>
        /// Truncates the standalone tables of a staged head graph.
        /// </summary>
        private const string ResetStagedHeadSql = "SELECT fabric.reset_staged_head(@branch_id)";

        /// <summary>
        /// Opens a change on a branch, waiting for any other change on it to commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The identifier of the head commit the change builds on, or <see cref="ErrorType.NotFound"/> when the branch does not exist.</returns>
        public async Task<ErrorOr<Guid>> BeginChangeAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken)
        {
            var head = await transaction.AsSqlTransaction().ExecuteReaderAsync(BeginChangeSql, [BranchParameter(branchId)], reader => reader.GetGuid(0), cancellationToken);

            return head.IsError ? head.Errors : head.Value[0];
        }

        /// <summary>
        /// Creates or replaces elements in the head graph of a branch, with their references to data of the project.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="projectId">The identifier of the project, whose data identities are the only reference targets kept.</param>
        /// <param name="elements">The elements, whose data identities exist.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented the write.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="elements"/> is <c>null</c>.</exception>
        /// <remarks>
        /// A reference into a used project is left out, since a pinned commit never loses data; one to an unknown identity is left to validation.
        /// </remarks>
        public async Task<ErrorOr<Success>> PutAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId, IReadOnlyList<HeadElement> elements,
            CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(elements);

            if (elements.Count == 0)
            {
                return Result.Success;
            }

            var references = elements.SelectMany(element => element.References.Select((reference, ordinal) => (element.IdentityId, Ordinal: ordinal, Reference: reference)))
                .ToList();

            var put = await sqlTransaction.ExecuteNonQueryAsync(PutSql,
            [
                BranchParameter(branchId),
                new NpgsqlParameter<Guid>("project_id", projectId),
                new NpgsqlParameter<Guid[]>("identity_ids", [.. elements.Select(element => element.IdentityId)]),
                new NpgsqlParameter<Guid[]>("version_ids", [.. elements.Select(element => element.VersionId)]),
                new NpgsqlParameter<Guid?[]>("owner_ids", [.. elements.Select(element => element.OwnerId)]),
                new NpgsqlParameter<bool[]>("is_relationships", [.. elements.Select(element => element.IsRelationship)]),
                new NpgsqlParameter<Guid[]>("source_ids", [.. references.Select(entry => entry.IdentityId)]),
                new NpgsqlParameter<string[]>("properties", [.. references.Select(entry => entry.Reference.Property)]),
                new NpgsqlParameter<int[]>("ordinals", [.. references.Select(entry => entry.Ordinal)]),
                new NpgsqlParameter<Guid[]>("target_ids", [.. references.Select(entry => entry.Reference.TargetId)]),
                new NpgsqlParameter<bool[]>("is_ends", [.. references.Select(entry => entry.Reference.IsRelationshipEnd)])
            ], cancellationToken);

            return put.IsError ? put.Errors : Result.Success;
        }

        /// <summary>
        /// Deletes an element from the head graph of a branch, the store cascading the deletion.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="identityId">The identifier of the data identity.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns><c>true</c> when the element was deleted, <c>false</c> when the head graph no longer held it.</returns>
        public async Task<ErrorOr<bool>> DeleteAsync(IDataStoreTransaction transaction, Guid branchId, Guid identityId, CancellationToken cancellationToken)
        {
            var deleted = await transaction.AsSqlTransaction().ExecuteReaderAsync(DeleteSql,
                [BranchParameter(branchId), new NpgsqlParameter<Guid>("identity_id", identityId)], reader => reader.GetBoolean(0), cancellationToken);

            return deleted.IsError ? deleted.Errors : deleted.Value[0];
        }

        /// <summary>
        /// Reads the dependencies of written elements on data the head graph of a branch does not hold.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="writtenIds">The identifiers of the written elements.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The unsettled dependencies, or the errors that prevented reading them.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="writtenIds"/> is <c>null</c>.</exception>
        public Task<ErrorOr<IReadOnlyList<UnsettledDependency>>> ReadUnsettledAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyCollection<Guid> writtenIds,
            CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(writtenIds);

            return sqlTransaction.ExecuteReaderAsync(UnsettledSql, [BranchParameter(branchId), new NpgsqlParameter<Guid[]>("written_ids", [.. writtenIds])],
                reader => new UnsettledDependency(reader.GetGuid(0), reader.GetGuid(1), Enum.Parse<UnsettledKind>(reader.GetString(2), true)), cancellationToken);
        }

        /// <summary>
        /// Reads the data the cascade touched in the head graph of a branch since the change was opened.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The touched data, or the errors that prevented reading it.</returns>
        public Task<ErrorOr<IReadOnlyList<HeadChange>>> ReadChangesAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken)
        {
            return transaction.AsSqlTransaction().ExecuteReaderAsync(ChangesSql, [BranchParameter(branchId)],
                reader => new HeadChange(reader.GetGuid(0), reader.GetBoolean(1)), cancellationToken);
        }

        /// <summary>
        /// Points elements of the head graph of a branch at the versions a commit wrote, then checks the deferred constraints of the head graph.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="versionByIdentity">The identifier of the written version, by data identity.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of a constraint the head graph breaks.</returns>
        /// <remarks>
        /// The last change of a commit to the head graph: the deferred constraints are immediate for the rest of the transaction.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="versionByIdentity"/> is <c>null</c>.</exception>
        public async Task<ErrorOr<Success>> SetVersionsAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyDictionary<Guid, Guid> versionByIdentity,
            CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(versionByIdentity);

            var set = await sqlTransaction.ExecuteNonQueryAsync(SetVersionsSql,
            [
                BranchParameter(branchId),
                new NpgsqlParameter<Guid[]>("identity_ids", [.. versionByIdentity.Keys]),
                new NpgsqlParameter<Guid[]>("version_ids", [.. versionByIdentity.Values])
            ], cancellationToken);

            return set.IsError ? set.Errors : Result.Success;
        }

        /// <summary>
        /// Gives whether a branch has a head graph.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns><c>true</c> when the head graph exists, even empty.</returns>
        public async Task<ErrorOr<bool>> ExistsAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken)
        {
            var exists = await transaction.AsSqlTransaction().ExecuteReaderAsync(ExistsSql, [BranchParameter(branchId)], reader => reader.GetBoolean(0), cancellationToken);

            return exists.IsError ? exists.Errors : exists.Value[0];
        }

        /// <summary>
        /// Creates the head graph of a branch, as a copy of the head graph of another branch or empty.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="fromBranchId">The identifier of the branch whose head graph is copied, or <c>null</c> for an empty head graph.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented creating it.</returns>
        public async Task<ErrorOr<Success>> CreateHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid? fromBranchId, CancellationToken cancellationToken)
        {
            var created = await transaction.AsSqlTransaction().ExecuteNonQueryAsync(CreateHeadSql,
                [BranchParameter(branchId), new NpgsqlParameter("from_branch_id", NpgsqlDbType.Uuid) { Value = (object)fromBranchId ?? DBNull.Value }],
                cancellationToken);

            return created.IsError ? created.Errors : Result.Success;
        }

        /// <summary>
        /// Stages the head graph of a new branch as standalone tables, copied in one snapshot from another branch's head graph, without locking it.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="fromBranchId">The identifier of the branch whose head graph is copied, or <c>null</c> for an empty stage.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The head commit of the source in the copied snapshot, <c>null</c> when nothing was copied because the source is missing, deleted or empty, or
        /// the errors of the store.
        /// </returns>
        public async Task<ErrorOr<Guid?>> StageHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid? fromBranchId, CancellationToken cancellationToken)
        {
            var head = await transaction.AsSqlTransaction().ExecuteReaderAsync(StageHeadSql,
                [BranchParameter(branchId), new NpgsqlParameter("from_branch_id", NpgsqlDbType.Uuid) { Value = (object)fromBranchId ?? DBNull.Value }],
                reader => reader.IsDBNull(0) ? (Guid?)null : reader.GetGuid(0), cancellationToken);

            if (head.IsError)
            {
                return head.Errors;
            }

            return head.Value[0];
        }

        /// <summary>
        /// Rewinds a staged head graph to the state at an older commit, for the data versioned since that commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="projectId">The identifier of the project, whose data identities are the only reference targets kept.</param>
        /// <param name="changedIds">The identifiers of the data versioned since the older commit.</param>
        /// <param name="restored">The data among them the older commit held, as it held them.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of the store.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="changedIds"/> or <paramref name="restored"/> is <c>null</c>.</exception>
        public async Task<ErrorOr<Success>> RewindStagedHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId, IReadOnlyCollection<Guid> changedIds,
            IReadOnlyList<HeadElement> restored, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(changedIds);
            ArgumentNullException.ThrowIfNull(restored);

            var references = restored.SelectMany(element => element.References.Select((reference, ordinal) => (element.IdentityId, Ordinal: ordinal, Reference: reference)))
                .ToList();

            var rewound = await sqlTransaction.ExecuteNonQueryAsync(RewindStagedHeadSql,
            [
                BranchParameter(branchId),
                new NpgsqlParameter<Guid>("project_id", projectId),
                new NpgsqlParameter<Guid[]>("changed_ids", [.. changedIds]),
                new NpgsqlParameter<Guid[]>("identity_ids", [.. restored.Select(element => element.IdentityId)]),
                new NpgsqlParameter<Guid[]>("version_ids", [.. restored.Select(element => element.VersionId)]),
                new NpgsqlParameter<Guid?[]>("owner_ids", [.. restored.Select(element => element.OwnerId)]),
                new NpgsqlParameter<bool[]>("is_relationships", [.. restored.Select(element => element.IsRelationship)]),
                new NpgsqlParameter<Guid[]>("source_ids", [.. references.Select(entry => entry.IdentityId)]),
                new NpgsqlParameter<string[]>("properties", [.. references.Select(entry => entry.Reference.Property)]),
                new NpgsqlParameter<int[]>("ordinals", [.. references.Select(entry => entry.Ordinal)]),
                new NpgsqlParameter<Guid[]>("target_ids", [.. references.Select(entry => entry.Reference.TargetId)]),
                new NpgsqlParameter<bool[]>("is_ends", [.. references.Select(entry => entry.Reference.IsRelationshipEnd)])
            ], cancellationToken);

            return rewound.IsError ? rewound.Errors : Result.Success;
        }

        /// <summary>
        /// Builds the keys, indexes and capture triggers of a staged head graph and attaches it.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of a constraint the staged rows break.</returns>
        public async Task<ErrorOr<Success>> AttachHeadAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken)
        {
            var attached = await transaction.AsSqlTransaction().ExecuteNonQueryAsync(AttachHeadSql, [BranchParameter(branchId)], cancellationToken);

            return attached.IsError ? attached.Errors : Result.Success;
        }

        /// <summary>
        /// Fills an empty head graph with the elements in effect at a commit, without their references.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The number of elements loaded, or the errors that prevented loading them.</returns>
        public async Task<ErrorOr<long>> LoadHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId, Guid commitId, CancellationToken cancellationToken)
        {
            var loaded = await transaction.AsSqlTransaction().ExecuteReaderAsync(LoadHeadSql,
                [BranchParameter(branchId), new NpgsqlParameter<Guid>("project_id", projectId), new NpgsqlParameter<Guid>("commit_id", commitId)],
                reader => reader.GetInt64(0), cancellationToken);

            return loaded.IsError ? loaded.Errors : loaded.Value[0];
        }

        /// <summary>
        /// Empties a staged head graph before it is attached, when the branch is built rather than copied.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of the store, which refuses an attached head graph.</returns>
        /// <remarks>
        /// An attached head graph is never emptied in a request: readers that cannot prune partitions hold every one of them, so a TRUNCATE would queue
        /// behind them and every later read behind it. A deleted branch keeps its head graph until the <c>HeadPartitionReclaimer</c> drops it.
        /// </remarks>
        public async Task<ErrorOr<Success>> ResetStagedHeadAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken)
        {
            var reset = await transaction.AsSqlTransaction().ExecuteNonQueryAsync(ResetStagedHeadSql, [BranchParameter(branchId)], cancellationToken);

            return reset.IsError ? reset.Errors : Result.Success;
        }

        /// <summary>
        /// Creates the parameter that names the branch.
        /// </summary>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        private static NpgsqlParameter<Guid> BranchParameter(Guid branchId) => new("branch_id", branchId);
    }
}
