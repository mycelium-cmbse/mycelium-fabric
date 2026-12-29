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

    using SysML2.NET.Core;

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
            SELECT fabric.put_head_elements(@branch_id, @project_id, @identity_ids, @version_ids, @class_kinds, @owner_ids, @is_owned_related_elements, @is_relationships,
                @is_ends, @source_ids, @properties, @ordinals, @target_ids, @is_relationship_ends, @is_owning_relationships)
            """;

        /// <summary>
        /// Stages the partitions of a new branch, copied from another branch's head graph in one snapshot.
        /// </summary>
        private const string StageHeadSql = "SELECT fabric.stage_branch_head(@branch_id, @from_branch_id)";

        /// <summary>
        /// Rewinds a staged head graph for the data versioned since an older commit.
        /// </summary>
        private const string RewindStagedHeadSql = """
            SELECT fabric.rewind_staged_head(@branch_id, @project_id, @changed_ids, @identity_ids, @version_ids, @class_kinds, @owner_ids, @is_owned_related_elements,
                @is_relationships, @is_ends, @source_ids, @properties, @ordinals, @target_ids, @is_relationship_ends, @is_owning_relationships)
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
        private const string UnsettledSql = "SELECT identity_id, missing_id, kind FROM fabric.unsettled(@branch_id, @project_id, @written_ids)";

        /// <summary>
        /// Reads the ownership cycles through the moved data.
        /// </summary>
        private const string OwnershipCyclesSql = "SELECT identity_id, cycle FROM fabric.ownership_cycles(@branch_id, @moved_ids)";

        /// <summary>
        /// Reads what the cascade touched.
        /// </summary>
        private const string ChangesSql = "SELECT identity_id, is_deleted FROM fabric.head_changes(@branch_id)";

        /// <summary>
        /// Deletes what the cascade left incoherent and counts the deletions by rule.
        /// </summary>
        private const string CleanUpCascadeSql = """
            SELECT chained_features, relationships, specializing_relationships
            FROM fabric.cleanup_cascade(@branch_id, @requested_ids, @connector_kinds, @association_kinds, @reference_subsetting_kinds, @typing_kinds, @chaining_kinds,
                @specialization_kinds)
            """;

        /// <summary>
        /// Points the elements at their written versions, then checks the deferred foreign keys now rather than at commit.
        /// </summary>
        private const string SetVersionsSql = """
            SELECT fabric.set_head_versions(@branch_id, @identity_ids, @version_ids);

            SET CONSTRAINTS ALL IMMEDIATE;
            """;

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
        /// <returns>
        /// The identifier of the head commit the change builds on, <c>null</c> when the branch has no commit yet, or <see cref="ErrorType.NotFound"/> when the
        /// branch does not exist.
        /// </returns>
        public async Task<ErrorOr<Guid?>> BeginChangeAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken)
        {
            var head = await transaction.AsSqlTransaction().ExecuteReaderAsync(BeginChangeSql, [BranchParameter(branchId)],
                reader => reader.IsDBNull(0) ? (Guid?)null : reader.GetGuid(0), cancellationToken);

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

            var put = await sqlTransaction.ExecuteNonQueryAsync(PutSql,
                [BranchParameter(branchId), ProjectParameter(projectId), .. ElementParameters(elements)], cancellationToken);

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
        /// <param name="projectId">The identifier of the project, an owner outside which is <see cref="UnsettledKind.ForeignOwner"/>.</param>
        /// <param name="writtenIds">The identifiers of the written elements.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The unsettled dependencies, or the errors that prevented reading them.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="writtenIds"/> is <c>null</c>.</exception>
        public Task<ErrorOr<IReadOnlyList<UnsettledDependency>>> ReadUnsettledAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId,
            IReadOnlyCollection<Guid> writtenIds, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(writtenIds);

            return sqlTransaction.ExecuteReaderAsync(UnsettledSql,
                [BranchParameter(branchId), ProjectParameter(projectId), new NpgsqlParameter<Guid[]>("written_ids", [.. writtenIds])],
                reader => new UnsettledDependency(reader.GetGuid(0), reader.GetGuid(1), Enum.Parse<UnsettledKind>(reader.GetString(2), true)), cancellationToken);
        }

        /// <summary>
        /// Reads the cycles of composite ownership in the head graph of a branch that pass through data whose owner a change set or changed.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="movedIds">The identifiers of the data whose owner the change set or changed.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="OwnershipCycle"/>s, one per cycle, or the errors that prevented reading them.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="movedIds"/> is <c>null</c>.</exception>
        public Task<ErrorOr<IReadOnlyList<OwnershipCycle>>> ReadOwnershipCyclesAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyCollection<Guid> movedIds,
            CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(movedIds);

            return sqlTransaction.ExecuteReaderAsync(OwnershipCyclesSql, [BranchParameter(branchId), new NpgsqlParameter<Guid[]>("moved_ids", [.. movedIds])],
                reader => new OwnershipCycle(reader.GetGuid(0), reader.GetFieldValue<Guid[]>(1)), cancellationToken);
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
        /// Deletes from the head graph of a branch what the cascade of the change left incoherent, until nothing is left: the features whose chain lost a
        /// feature, the connectors and associations whose end lost what defined it, and those that inherited the ends of a deleted one.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="requestedDeletionIds">The identifiers of the data whose deletion the change requested, which the clean-up never repairs.</param>
        /// <param name="kinds">The <see cref="CascadeCleanupKinds"/> that tell the metaclasses apart.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="CascadeCleanup"/> counting what was deleted, or the errors that prevented the clean-up.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="requestedDeletionIds"/> or <paramref name="kinds"/> is <c>null</c>.</exception>
        public async Task<ErrorOr<CascadeCleanup>> CleanUpCascadeAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyCollection<Guid> requestedDeletionIds,
            CascadeCleanupKinds kinds, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(requestedDeletionIds);
            ArgumentNullException.ThrowIfNull(kinds);

            var cleaned = await sqlTransaction.ExecuteReaderAsync(CleanUpCascadeSql,
            [
                BranchParameter(branchId),
                new NpgsqlParameter<Guid[]>("requested_ids", [.. requestedDeletionIds]),
                KindsParameter("connector_kinds", kinds.Connectors),
                KindsParameter("association_kinds", kinds.Associations),
                KindsParameter("reference_subsetting_kinds", kinds.ReferenceSubsettings),
                KindsParameter("typing_kinds", kinds.Typings),
                KindsParameter("chaining_kinds", kinds.Chainings),
                KindsParameter("specialization_kinds", kinds.Specializations)
            ], reader => new CascadeCleanup(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)), cancellationToken);

            return cleaned.IsError ? cleaned.Errors : cleaned.Value[0];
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

            var rewound = await sqlTransaction.ExecuteNonQueryAsync(RewindStagedHeadSql,
            [
                BranchParameter(branchId),
                ProjectParameter(projectId),
                new NpgsqlParameter<Guid[]>("changed_ids", [.. changedIds]),
                .. ElementParameters(restored)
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
                [BranchParameter(branchId), ProjectParameter(projectId), new NpgsqlParameter<Guid>("commit_id", commitId)],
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

        /// <summary>
        /// Creates the parameter that names the project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        private static NpgsqlParameter<Guid> ProjectParameter(Guid projectId) => new("project_id", projectId);

        /// <summary>
        /// Creates the parameter that carries a set of metaclasses, as the store identifies them.
        /// </summary>
        /// <param name="name">The name of the parameter.</param>
        /// <param name="kinds">The <see cref="ClassKind"/>s.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        private static NpgsqlParameter<short[]> KindsParameter(string name, IReadOnlySet<ClassKind> kinds) => new(name, [.. kinds.Select(kind => (short)kind)]);

        /// <summary>
        /// Gives the parameters that carry head elements and their references, in columns.
        /// </summary>
        /// <param name="elements">The <see cref="HeadElement"/>s.</param>
        /// <returns>The parameters.</returns>
        private static List<NpgsqlParameter> ElementParameters(IReadOnlyList<HeadElement> elements)
        {
            var references = elements.SelectMany(element => element.References.Select((reference, ordinal) => (element.IdentityId, Ordinal: ordinal, Reference: reference)))
                .ToList();

            return
            [
                new NpgsqlParameter<Guid[]>("identity_ids", [.. elements.Select(element => element.IdentityId)]),
                new NpgsqlParameter<Guid[]>("version_ids", [.. elements.Select(element => element.VersionId)]),
                new NpgsqlParameter<short[]>("class_kinds", [.. elements.Select(element => (short)element.Kind)]),
                new NpgsqlParameter<Guid?[]>("owner_ids", [.. elements.Select(element => element.OwnerId)]),
                new NpgsqlParameter<bool[]>("is_owned_related_elements", [.. elements.Select(element => element.IsOwnedRelatedElement)]),
                new NpgsqlParameter<bool[]>("is_relationships", [.. elements.Select(element => element.IsRelationship)]),
                new NpgsqlParameter<bool[]>("is_ends", [.. elements.Select(element => element.IsEnd)]),
                new NpgsqlParameter<Guid[]>("source_ids", [.. references.Select(entry => entry.IdentityId)]),
                new NpgsqlParameter<string[]>("properties", [.. references.Select(entry => entry.Reference.Property)]),
                new NpgsqlParameter<int[]>("ordinals", [.. references.Select(entry => entry.Ordinal)]),
                new NpgsqlParameter<Guid[]>("target_ids", [.. references.Select(entry => entry.Reference.TargetId)]),
                new NpgsqlParameter<bool[]>("is_relationship_ends", [.. references.Select(entry => entry.Reference.IsRelationshipEnd)]),
                new NpgsqlParameter<bool[]>("is_owning_relationships", [.. references.Select(entry => entry.Reference.IsOwningRelationship)])
            ];
        }
    }
}
