// ------------------------------------------------------------------------------------------------
//  <copyright file="VersionedDataRepositoryBase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Data
{
    using System;
    using System.Collections.Generic;
    using System.Data.Common;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.Core;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    /// <summary>
    /// Reads the versions of data in effect at a commit, with their payloads, for the repositories that read the commit graph.
    /// </summary>
    /// <remarks>
    /// The state at a commit (Systems Modeling API and Services 1.0 §7.1.2) is read from the head graph of a branch whose head is the commit, and
    /// from the fold of the commit's ancestry otherwise.
    /// </remarks>
    public abstract class VersionedDataRepositoryBase
    {
        /// <summary>
        /// The name of the parameter that carries the identifier of the commit a query reads at.
        /// </summary>
        protected const string CommitIdParameter = "commit_id";

        /// <summary>
        /// The SQL of the columns <see cref="ReadStoredRow"/> reads, over the alias <c>data_version</c> of an <c>element_version</c> row.
        /// </summary>
        protected const string StoredColumns =
            "data_version.project_id, data_version.identity_id, data_version.version_id, data_version.commit_id, data_version.class_kind, data_version.tombstone";

        /// <summary>
        /// The SQL condition that the branch <c>@head_branch_id</c> is live and still has the commit <c>@commit_id</c> as head, so that its head graph holds
        /// the state at that commit.
        /// </summary>
        /// <remarks>
        /// The branch is read by an earlier statement and passed as a parameter, so that only its partition of the head graph is planned and locked; this
        /// condition checks it again in the snapshot of the read.
        /// </remarks>
        protected const string HeadHoldsCommit = """
            EXISTS (SELECT 1 FROM sysml2.branch AS held_branch
                    WHERE held_branch.id = @head_branch_id AND held_branch.head_commit_id = @commit_id AND held_branch.deleted IS NULL)
            """;

        /// <summary>
        /// The SQL of the identities and versions in effect at the commit <c>@commit_id</c>, aliased <c>state_commit</c> and <c>state</c>: the head graph
        /// rows of the branch <c>@head_branch_id</c> when it holds the state, the fold of the ancestry otherwise.
        /// </summary>
        protected const string CommitState = $"""
            sysml2.commit AS state_commit
            CROSS JOIN (
                SELECT head.identity_id, head.version_id FROM fabric.head_element AS head WHERE head.branch_id = @head_branch_id AND {HeadHoldsCommit}
                UNION ALL
                SELECT folded.identity_id, folded.version_id
                FROM sysml2.resolve_commit_state((SELECT folded_commit.project_id FROM sysml2.commit AS folded_commit WHERE folded_commit.id = @commit_id), @commit_id) AS folded
                WHERE NOT {HeadHoldsCommit}
            ) AS state
            """;

        /// <summary>
        /// The SQL of the live versions in effect at the commit <c>@commit_id</c>, aliased <c>state_commit</c>, <c>state</c> and <c>data_version</c>, to be
        /// narrowed by <c>state_commit.id = @commit_id</c> and paged on <see cref="StateKeyColumn"/>.
        /// </summary>
        protected const string StateAtCommit = $"""
            {CommitState}
            JOIN sysml2.element_version AS data_version ON data_version.project_id = state_commit.project_id AND data_version.version_id = state.version_id
            """;

        /// <summary>
        /// The SQL that reads, as <c>data_version</c>, the version of each <c>state</c> row by its primary key.
        /// </summary>
        /// <remarks>
        /// The <c>LIMIT</c> keeps the subquery from being flattened into a join, which PostgreSQL may otherwise drive from every version of the project.
        /// </remarks>
        protected const string VersionOfState = """
            CROSS JOIN LATERAL (
                SELECT version_row.* FROM sysml2.element_version AS version_row
                WHERE version_row.project_id = state_commit.project_id AND version_row.version_id = state.version_id
                LIMIT 1
            ) AS data_version
            """;

        /// <summary>
        /// The SQL of the live versions in effect at the commit <c>@commit_id</c>, read from the head graph of the branch <c>@head_branch_id</c> and
        /// aliased as in <see cref="StateAtCommit"/>; it holds no row once that branch no longer has the commit as head.
        /// </summary>
        /// <remarks>
        /// A page reads it rather than <see cref="StateAtCommit"/>, whose union PostgreSQL cannot order by the primary key of the head graph.
        /// </remarks>
        protected const string HeadStateAtCommit = $"""
            sysml2.commit AS state_commit
            JOIN sysml2.branch AS head_branch
                ON head_branch.id = @head_branch_id AND head_branch.head_commit_id = state_commit.id AND head_branch.deleted IS NULL
            JOIN fabric.head_element AS state ON state.branch_id = head_branch.id
            {VersionOfState}
            """;

        /// <summary>
        /// The name of the parameter that carries the identifier of the branch whose head graph a query reads.
        /// </summary>
        protected const string HeadBranchIdParameter = "head_branch_id";

        /// <summary>
        /// The SQL of the versions in effect at the commit <c>@commit_id</c> of the identities <c>@data_ids</c>, from the head graph of the branch
        /// <c>@head_branch_id</c> when it holds the state.
        /// </summary>
        protected const string IdentitiesAtCommit = $"""
            sysml2.commit AS state_commit
            CROSS JOIN LATERAL unnest(@data_ids) AS requested(identity_id)
            CROSS JOIN LATERAL (
                SELECT head.version_id FROM fabric.head_element AS head
                WHERE head.branch_id = @head_branch_id AND head.identity_id = requested.identity_id AND {HeadHoldsCommit}
                UNION ALL
                SELECT resolved.version_id FROM sysml2.resolve_element_at_commit(state_commit.project_id, state_commit.id, requested.identity_id) AS resolved
                WHERE NOT {HeadHoldsCommit}
            ) AS state
            {VersionOfState}
            """;

        /// <summary>
        /// The SQL of the versions in effect at the commit <c>@commit_id</c> of the identities <c>@data_ids</c>, from the history of the commit alone.
        /// </summary>
        /// <remarks>
        /// A commit reads its previous state this way once it has written to the head graph, which still names the previous head commit.
        /// </remarks>
        protected const string IdentitiesInHistoryAtCommit = $"""
            sysml2.commit AS state_commit
            CROSS JOIN LATERAL unnest(@data_ids) AS requested(identity_id)
            CROSS JOIN LATERAL sysml2.resolve_element_at_commit(state_commit.project_id, state_commit.id, requested.identity_id) AS state
            {VersionOfState}
            """;

        /// <summary>
        /// The SQL of the versions of the kinds <c>@class_kinds</c> in the head graph of the branch <c>@head_branch_id</c>, found from the versions of
        /// those kinds the project ever wrote, aliased <c>head_branch</c>, <c>state</c> and <c>data_version</c>.
        /// </summary>
        protected const string HeadDataOfKinds = """
            sysml2.branch AS head_branch
            JOIN sysml2.element_version AS data_version
                ON data_version.project_id = head_branch.project_id AND data_version.class_kind = ANY(@class_kinds) AND head_branch.deleted IS NULL
            JOIN fabric.head_element AS state
                ON state.branch_id = head_branch.id AND state.identity_id = data_version.identity_id AND state.version_id = data_version.version_id
            """;

        /// <summary>
        /// The SQL of the versions of the identities <c>@data_ids</c> in the head graph of the branch <c>@head_branch_id</c>, aliased <c>state</c> and
        /// <c>data_version</c>.
        /// </summary>
        protected const string HeadIdentities = """
            fabric.head_element AS state
            JOIN sysml2.branch AS head_branch ON head_branch.id = state.branch_id AND head_branch.deleted IS NULL
            CROSS JOIN LATERAL (
                SELECT version_row.* FROM sysml2.element_version AS version_row
                WHERE version_row.project_id = state.project_id AND version_row.version_id = state.version_id
                LIMIT 1
            ) AS data_version
            """;

        /// <summary>
        /// The key on which <see cref="StateAtCommit"/> and <see cref="HeadStateAtCommit"/> page, which the head graph serves from its primary key.
        /// </summary>
        protected const string StateKeyColumn = "state.identity_id";

        /// <summary>
        /// The key on which a query over versions alone pages.
        /// </summary>
        protected const string VersionKeyColumn = "data_version.identity_id";

        /// <summary>
        /// The query that tells whether a commit exists.
        /// </summary>
        private const string CommitExistsSql = "SELECT EXISTS (SELECT 1 FROM sysml2.commit WHERE id = @commit_id)";

        /// <summary>
        /// The query that reads a live branch whose head is the commit <c>@commit_id</c>, and so whose head graph holds the state at it.
        /// </summary>
        private const string HeadBranchSql = "SELECT (SELECT branch.id FROM sysml2.branch AS branch WHERE branch.head_commit_id = @commit_id AND branch.deleted IS NULL LIMIT 1)";

        /// <summary>
        /// Initializes a new instance of the <see cref="VersionedDataRepositoryBase"/> class.
        /// </summary>
        /// <param name="dataPayloadReader">The <see cref="IDataPayloadReader"/> that reads the payloads of the versions.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dataPayloadReader"/> is <c>null</c>.</exception>
        protected VersionedDataRepositoryBase(IDataPayloadReader dataPayloadReader)
        {
            this.DataPayloadReader = dataPayloadReader ?? throw new ArgumentNullException(nameof(dataPayloadReader));
        }

        /// <summary>
        /// Gets the <see cref="IDataPayloadReader"/> that reads the payloads of the versions.
        /// </summary>
        private IDataPayloadReader DataPayloadReader { get; }

        /// <summary>
        /// Creates the parameter that carries the identifier of the commit a query reads at.
        /// </summary>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <returns>The <see cref="CommitIdParameter"/> parameter.</returns>
        protected static NpgsqlParameter CreateCommitParameter(Guid commitId) => CreateParameter(CommitIdParameter, NpgsqlDbType.Uuid, commitId);

        /// <summary>
        /// Creates the parameter that carries the branch whose head graph a read at a commit uses.
        /// </summary>
        /// <param name="name">The name of the parameter.</param>
        /// <param name="headBranchId">The identifier of the branch, or <c>null</c> to fold the history.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        protected static NpgsqlParameter CreateHeadBranchParameter(string name, Guid? headBranchId) =>
            CreateParameter(name, NpgsqlDbType.Uuid, (object)headBranchId ?? DBNull.Value);

        /// <summary>
        /// Gives the parameters of a read of the state at a commit: the commit and the branch whose head graph holds the state, read first.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the read takes part in.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The parameters, or the errors the store raised.</returns>
        protected static async Task<ErrorOr<List<NpgsqlParameter>>> ReadStateParametersAsync(ISqlTransaction transaction, Guid commitId, CancellationToken cancellationToken)
        {
            var headBranch = await ReadHeadBranchAsync(transaction, commitId, cancellationToken);

            return headBranch.IsError
                ? headBranch.Errors
                : (List<NpgsqlParameter>)[CreateCommitParameter(commitId), CreateHeadBranchParameter(HeadBranchIdParameter, headBranch.Value)];
        }

        /// <summary>
        /// Creates a typed parameter, <c>DBNull</c> standing for a <c>null</c> value.
        /// </summary>
        /// <param name="name">The name the SQL refers to the parameter by.</param>
        /// <param name="type">The <see cref="NpgsqlDbType"/> of the parameter.</param>
        /// <param name="value">The value of the parameter.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        protected static NpgsqlParameter CreateParameter(string name, NpgsqlDbType type, object value) => new(name, type) { Value = value ?? DBNull.Value };

        /// <summary>
        /// Creates the error that no commit has an identifier.
        /// </summary>
        /// <param name="commitId">The identifier.</param>
        /// <returns>The <see cref="ErrorType.NotFound"/> error.</returns>
        protected static Error CommitNotFound(Guid commitId) => Error.NotFound("commit.notFound", $"No Commit {commitId} exists.");

        /// <summary>
        /// Reads the version of the current row of a query that selects <see cref="StoredColumns"/>.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="StoredVersion"/>, the commit the version was written at, and whether it is a deletion.</returns>
        protected static (StoredVersion Version, Guid CommitId, bool Tombstone) ReadStoredRow(DbDataReader reader) =>
        (
            new StoredVersion(reader.GetGuid("project_id"), reader.GetGuid("version_id"), reader.GetGuid("identity_id"), (ClassKind)reader.GetInt16("class_kind")),
            reader.GetGuid("commit_id"),
            reader.GetBoolean("tombstone")
        );

        /// <summary>
        /// Reads the live branch whose head graph holds the state at a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the read takes part in.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The identifier of the branch, <c>null</c> when the state is read from the fold, or the errors the store raised.</returns>
        protected static async Task<ErrorOr<Guid?>> ReadHeadBranchAsync(ISqlTransaction transaction, Guid commitId, CancellationToken cancellationToken)
        {
            var branch = await transaction.ExecuteReaderAsync(HeadBranchSql, [CreateCommitParameter(commitId)], reader => reader.IsDBNull(0) ? (Guid?)null : reader.GetGuid(0),
                cancellationToken);

            return branch.IsError ? branch.Errors : branch.Value[0];
        }

        /// <summary>
        /// Verifies that commits exist, which a query that reads nothing at them cannot tell.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="commitIds">The identifiers of the commits.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, <see cref="ErrorType.NotFound"/> naming the first commit that does not exist, or the errors the store raised.</returns>
        protected static async Task<ErrorOr<Success>> VerifyCommitsExistAsync(ISqlTransaction transaction, IEnumerable<Guid> commitIds, CancellationToken cancellationToken)
        {
            foreach (var commitId in commitIds)
            {
                var exists = await transaction.ExecuteReaderAsync(CommitExistsSql, [CreateCommitParameter(commitId)], reader => reader.GetBoolean(0), cancellationToken);

                if (exists.IsError)
                {
                    return exists.Errors;
                }

                if (!exists.Value[0])
                {
                    return CommitNotFound(commitId);
                }
            }

            return Result.Success;
        }

        /// <summary>
        /// Reads one page of versions, ordered by the identity they version, with their payloads.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="from">The SQL of the tables, which selects <see cref="StoredColumns"/>.</param>
        /// <param name="keyColumn">The column of the identity the page is keyed and ordered on.</param>
        /// <param name="condition">The SQL condition that keeps the versions.</param>
        /// <param name="parameters">The parameters the tables and the condition refer to.</param>
        /// <param name="commitIds">The identifiers of the commits the versions are read at, verified to exist when the page is empty.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of versions, <see cref="ErrorType.NotFound"/> when a commit does not exist, or the errors the store raised.</returns>
        protected async Task<ErrorOr<PagedResult<DataVersion>>> ReadVersionPageAsync(ISqlTransaction transaction, string from, string keyColumn, string condition,
            List<NpgsqlParameter> parameters, IReadOnlyList<Guid> commitIds, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            var page = KeysetPage.From(queryParameters);

            if (page.IsError)
            {
                return page.Errors;
            }

            var bounds = page.Value.Condition(KeysetPage.NoTimestamp, keyColumn, parameters);

            var sql = $"""
                SELECT {StoredColumns}
                FROM {from}
                WHERE {condition} AND {bounds}
                {page.Value.OrderAndLimit(KeysetPage.NoTimestamp, keyColumn)}
                """;

            var versions = await this.ReadVersionsAsync(transaction, sql, parameters, cancellationToken);

            if (versions.IsError)
            {
                return versions.Errors;
            }

            if (versions.Value.Count == 0)
            {
                var verified = await VerifyCommitsExistAsync(transaction, commitIds, cancellationToken);

                if (verified.IsError)
                {
                    return verified.Errors;
                }
            }

            return page.Value.ToResult(versions.Value, version => (DateTime.UnixEpoch, version.Identity.Id));
        }

        /// <summary>
        /// Reads versions with their payloads.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="sql">The query, which selects <see cref="StoredColumns"/>.</param>
        /// <param name="parameters">The parameters of the query.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions, in the order of the query, a deletion without payload, or the errors the store raised.</returns>
        protected async Task<ErrorOr<IReadOnlyList<DataVersion>>> ReadVersionsAsync(ISqlTransaction transaction, string sql, IReadOnlyCollection<NpgsqlParameter> parameters,
            CancellationToken cancellationToken)
        {
            var rows = await transaction.ExecuteReaderAsync(sql, parameters, ReadStoredRow, cancellationToken);

            if (rows.IsError)
            {
                return rows.Errors;
            }

            var payloads = await this.DataPayloadReader.ReadAsync(transaction, [.. rows.Value.Where(row => !row.Tombstone).Select(row => row.Version)], cancellationToken);

            if (payloads.IsError)
            {
                return payloads.Errors;
            }

            DataVersion[] versions =
            [
                .. rows.Value.Select(row => new DataVersion
                {
                    Id = row.Version.VersionId,
                    Commit = row.CommitId,
                    Identity = new DataIdentity { Id = row.Version.IdentityId },
                    Payload = payloads.Value.GetValueOrDefault(row.Version.VersionId)
                })
            ];

            return versions;
        }
    }
}
