// ------------------------------------------------------------------------------------------------
//  <copyright file="CommitGraphRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Repositories
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Dao;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    /// <summary>
    /// Implements the <see cref="ICommitGraphRepository"/> over the <c>commit_parent</c> graph and the resolvers of the state at a commit.
    /// </summary>
    /// <remarks>
    /// A head is moved in the <c>branch</c> row only; the <c>branch_head</c> overlay, a cache that nothing reads yet, is left empty.
    /// </remarks>
    public sealed class CommitGraphRepository : VersionedDataRepositoryBase, ICommitGraphRepository
    {
        /// <summary>
        /// The query that reads a commit and the commits it descends from, most recent first.
        /// </summary>
        private const string AncestrySql = $"""
            WITH RECURSIVE ancestry (id) AS (
                SELECT @commit_id
                UNION
                SELECT parent.parent_commit_id FROM ancestry JOIN sysml2.commit_parent AS parent ON parent.commit_id = ancestry.id
            )
            SELECT {CommitRepository.CommitColumns}
            FROM sysml2.commit AS commit_record
            JOIN ancestry ON ancestry.id = commit_record.id
            ORDER BY commit_record.created DESC, commit_record.id DESC;
            """;

        /// <summary>
        /// The query that reads the most recent commit that every one of the commits <c>@commit_ids</c> descends from or is.
        /// </summary>
        private const string MergeBaseSql = $"""
            WITH RECURSIVE ancestry (origin, id) AS (
                SELECT origin.id, origin.id FROM unnest(@commit_ids) AS origin(id)
                UNION
                SELECT ancestry.origin, parent.parent_commit_id FROM ancestry JOIN sysml2.commit_parent AS parent ON parent.commit_id = ancestry.id
            ), common AS (
                SELECT ancestry.id FROM ancestry GROUP BY ancestry.id HAVING count(DISTINCT ancestry.origin) = cardinality(@commit_ids)
            )
            SELECT {CommitRepository.CommitColumns}
            FROM sysml2.commit AS commit_record
            JOIN common ON common.id = commit_record.id
            ORDER BY commit_record.created DESC, commit_record.id DESC
            LIMIT 1;
            """;

        /// <summary>
        /// The SQL of the versions the commit <c>@commit_id</c> writes, aliased <c>data_version</c>, each with the kind of change it makes.
        /// </summary>
        private const string ChangeOfCommit = """
            (SELECT written.project_id, written.identity_id, written.version_id, written.commit_id, written.class_kind, written.tombstone,
                    CASE WHEN written.tombstone THEN 'DELETED'
                         WHEN EXISTS (SELECT 1 FROM sysml2.commit_parent AS parent
                                      CROSS JOIN LATERAL sysml2.resolve_element_at_commit(written.project_id, parent.parent_commit_id, written.identity_id)
                                      WHERE parent.commit_id = written.commit_id) THEN 'UPDATED'
                         ELSE 'CREATED' END AS change_type
             FROM sysml2.commit AS state_commit
             JOIN sysml2.element_version AS written ON written.project_id = state_commit.project_id AND written.commit_id = state_commit.id
             WHERE state_commit.id = @commit_id) AS data_version
            """;

        /// <summary>
        /// The query that reads one page of the differences between the states at the commits <c>@base_commit_id</c> and <c>@compare_commit_id</c>.
        /// </summary>
        private const string DifferencesSql = """
            WITH based AS (
                SELECT state.identity_id, state.version_id
                FROM sysml2.commit AS state_commit CROSS JOIN LATERAL sysml2.resolve_commit_state(state_commit.project_id, state_commit.id) AS state
                WHERE state_commit.id = @base_commit_id
            ), compared AS (
                SELECT state.identity_id, state.version_id
                FROM sysml2.commit AS state_commit CROSS JOIN LATERAL sysml2.resolve_commit_state(state_commit.project_id, state_commit.id) AS state
                WHERE state_commit.id = @compare_commit_id
            ), difference AS (
                SELECT COALESCE(compared.identity_id, based.identity_id) AS identity_id, based.version_id AS base_version_id, compared.version_id AS compare_version_id,
                       CASE WHEN based.version_id IS NULL THEN 'CREATED' WHEN compared.version_id IS NULL THEN 'DELETED' ELSE 'UPDATED' END AS change_type
                FROM based FULL JOIN compared ON compared.identity_id = based.identity_id
                WHERE based.version_id IS DISTINCT FROM compared.version_id
            )
            SELECT difference.identity_id, difference.base_version_id, difference.compare_version_id
            FROM difference
            """;

        /// <summary>
        /// The statement that moves the head of a live branch, provided it is still the expected one.
        /// </summary>
        private const string MoveHeadSql = """
            UPDATE sysml2.branch SET head_commit_id = @new_head_id
            WHERE id = @branch_id AND deleted IS NULL AND head_commit_id = @expected_head_id;
            """;

        /// <summary>
        /// Initializes a new instance of the <see cref="CommitGraphRepository"/> class.
        /// </summary>
        /// <param name="branchRepository">The <see cref="IBranchRepository"/> that reads the branch whose head is moved.</param>
        /// <param name="dataPayloadReader">The <see cref="IDataPayloadReader"/> that reads the payloads of the versions.</param>
        /// <exception cref="ArgumentNullException"><paramref name="branchRepository"/> or <paramref name="dataPayloadReader"/> is <c>null</c>.</exception>
        public CommitGraphRepository(IBranchRepository branchRepository, IDataPayloadReader dataPayloadReader) : base(dataPayloadReader)
        {
            this.BranchRepository = branchRepository ?? throw new ArgumentNullException(nameof(branchRepository));
        }

        /// <summary>
        /// Gets the <see cref="IBranchRepository"/> that reads the branch whose head is moved.
        /// </summary>
        private IBranchRepository BranchRepository { get; }

        /// <summary>
        /// Moves the head of a branch to a new commit, provided the head is still the one the commit was built on.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="expectedHeadId">The identifier of the head the new commit was built on.</param>
        /// <param name="newHeadId">The identifier of the new head.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The branch with its new head, <see cref="ErrorType.Conflict"/> when another commit moved the head first, <see cref="ErrorType.NotFound"/>
        /// when no live branch has the identifier, or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        /// <remarks>
        /// The update locks the branch row, so a concurrent move waits for this transaction and then finds the head changed.
        /// </remarks>
        public async Task<ErrorOr<Branch>> MoveHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid expectedHeadId, Guid newHeadId,
            CancellationToken cancellationToken)
        {
            var moved = await transaction.AsSqlTransaction().ExecuteNonQueryAsync(MoveHeadSql,
            [
                CreateParameter("branch_id", NpgsqlDbType.Uuid, branchId),
                CreateParameter("expected_head_id", NpgsqlDbType.Uuid, expectedHeadId),
                CreateParameter("new_head_id", NpgsqlDbType.Uuid, newHeadId)
            ], cancellationToken);

            if (moved.IsError)
            {
                return moved.Errors;
            }

            var branch = await this.BranchRepository.ReadByIdAsync(transaction, branchId, cancellationToken);

            if (moved.Value == 0 && !branch.IsError)
            {
                return Error.Conflict("branch.head.moved", $"The head of branch {branchId} is no longer commit {expectedHeadId}: another commit was made on it first.");
            }

            return branch;
        }

        /// <summary>
        /// Reads the commit and every commit that precedes it, most recent first.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the ancestry is read for.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The commits, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<IReadOnlyList<Commit>>> ReadAncestryAsync(IDataStoreTransaction transaction, Guid commitId, CancellationToken cancellationToken)
        {
            var ancestry = await transaction.AsSqlTransaction().ExecuteReaderAsync(AncestrySql, [CreateCommitParameter(commitId)], CommitRepository.ReadCommit, cancellationToken);

            if (ancestry.IsError)
            {
                return ancestry.Errors;
            }

            return ancestry.Value.Count == 0 ? CommitNotFound(commitId) : ancestry;
        }

        /// <summary>
        /// Reads one page of the versions a commit writes, narrowed to the given kinds of change, ordered by data identity.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit whose change is read.</param>
        /// <param name="changeTypes">The kinds of change to keep, every kind when empty.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of versions, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="changeTypes"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public Task<ErrorOr<PagedResult<DataVersion>>> ReadChangeAsync(IDataStoreTransaction transaction, Guid commitId, IReadOnlyList<ChangeType> changeTypes,
            QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(changeTypes);

            return this.ReadVersionPageAsync(sqlTransaction, ChangeOfCommit, ChangeTypeCondition("data_version"),
                [CreateCommitParameter(commitId), CreateChangeTypesParameter(changeTypes)], [commitId], queryParameters, cancellationToken);
        }

        /// <summary>
        /// Reads one page of the differences between the data in effect at two commits, ordered by data identity.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="baseCommitId">The identifier of the commit compared against.</param>
        /// <param name="compareCommitId">The identifier of the commit that is compared.</param>
        /// <param name="changeTypes">The kinds of difference to keep, every kind when empty.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of differences, <see cref="ErrorType.NotFound"/> when a commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="changeTypes"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<PagedResult<DataDifference>>> ReadDifferencesAsync(IDataStoreTransaction transaction, Guid baseCommitId, Guid compareCommitId,
            IReadOnlyList<ChangeType> changeTypes, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(changeTypes);

            var page = KeysetPage.From(queryParameters);

            if (page.IsError)
            {
                return page.Errors;
            }

            var verified = await VerifyCommitsExistAsync(sqlTransaction, [baseCommitId, compareCommitId], cancellationToken);

            if (verified.IsError)
            {
                return verified.Errors;
            }

            List<NpgsqlParameter> parameters =
            [
                CreateParameter("base_commit_id", NpgsqlDbType.Uuid, baseCommitId),
                CreateParameter("compare_commit_id", NpgsqlDbType.Uuid, compareCommitId),
                CreateChangeTypesParameter(changeTypes)
            ];

            var bounds = page.Value.Condition(KeysetPage.NoTimestamp, "difference.identity_id", parameters);

            var sql = $"""
                {DifferencesSql}
                WHERE {ChangeTypeCondition("difference")} AND {bounds}
                {page.Value.OrderAndLimit(KeysetPage.NoTimestamp, "difference.identity_id")}
                """;

            var rows = await sqlTransaction.ExecuteReaderAsync(sql, parameters,
                reader => (IdentityId: reader.GetGuid("identity_id"), Difference: new DataDifference
                {
                    BaseData = reader.GetNullableGuid("base_version_id"),
                    CompareData = reader.GetNullableGuid("compare_version_id")
                }), cancellationToken);

            if (rows.IsError)
            {
                return rows.Errors;
            }

            var differences = page.Value.ToResult(rows.Value, row => (DateTime.UnixEpoch, row.IdentityId));

            return new PagedResult<DataDifference>
            {
                Records = [.. differences.Records.Select(row => row.Difference)],
                Next = differences.Next,
                Previous = differences.Previous
            };
        }

        /// <summary>
        /// Reads the most recent commit that precedes all of the given commits, or is one of them.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitIds">The identifiers of the commits the merge base is read for.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The merge base, <see cref="ErrorType.NotFound"/> when the commits share no ancestor, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="commitIds"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<Commit>> ReadMergeBaseAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> commitIds, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(commitIds);

            var mergeBase = await sqlTransaction.ExecuteReaderAsync(MergeBaseSql, [new NpgsqlParameter<Guid[]>("commit_ids", [.. commitIds.Distinct()])],
                CommitRepository.ReadCommit, cancellationToken);

            if (mergeBase.IsError)
            {
                return mergeBase.Errors;
            }

            return mergeBase.Value.Count == 0
                ? Error.NotFound("commit.mergeBase.notFound", $"The commits {string.Join(", ", commitIds)} share no ancestor.")
                : mergeBase.Value[0];
        }

        /// <summary>
        /// Reads every version in effect at a commit, with its payload.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the state is read at.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<IReadOnlyList<DataVersion>>> ReadVersionedDataAsync(IDataStoreTransaction transaction, Guid commitId, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();

            var versions = await this.ReadVersionsAsync(sqlTransaction, $"SELECT {StoredColumns} FROM {StateAtCommit} WHERE state_commit.id = @commit_id",
                [CreateCommitParameter(commitId)], cancellationToken);

            if (versions.IsError || versions.Value.Count != 0)
            {
                return versions;
            }

            var verified = await VerifyCommitsExistAsync(sqlTransaction, [commitId], cancellationToken);

            return verified.IsError ? verified.Errors : versions;
        }

        /// <summary>
        /// Writes the SQL condition that keeps the rows whose <c>change_type</c> is one of <c>@change_types</c>, every row when it is empty.
        /// </summary>
        /// <param name="alias">The alias of the rows.</param>
        /// <returns>The SQL condition.</returns>
        private static string ChangeTypeCondition(string alias) => $"(cardinality(@change_types) = 0 OR {alias}.change_type = ANY(@change_types))";

        /// <summary>
        /// Creates the parameter that carries the kinds of change a read keeps.
        /// </summary>
        /// <param name="changeTypes">The kinds of change.</param>
        /// <returns>The <c>change_types</c> parameter.</returns>
        private static NpgsqlParameter<string[]> CreateChangeTypesParameter(IEnumerable<ChangeType> changeTypes) =>
            new("change_types", [.. changeTypes.Select(changeType => changeType.ToString())]);
    }
}
