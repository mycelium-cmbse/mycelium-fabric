// ------------------------------------------------------------------------------------------------
//  <copyright file="VersionedDataRepositoryBase.cs" company="Starion Group S.A.">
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
    using System.Data.Common;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Dao;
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
    /// The state at a commit is the fold of <c>resolve_commit_state</c> over its ancestry (Systems Modeling API and Services 1.0 §7.1.2), read
    /// in full for every query.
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
        /// The SQL of the live versions in effect at the commit <c>@commit_id</c>, aliased <c>state_commit</c> and <c>data_version</c>.
        /// </summary>
        protected const string StateAtCommit = """
            sysml2.commit AS state_commit
            CROSS JOIN LATERAL sysml2.resolve_commit_state(state_commit.project_id, state_commit.id) AS state
            JOIN sysml2.element_version AS data_version ON data_version.project_id = state_commit.project_id AND data_version.version_id = state.version_id
            """;

        /// <summary>
        /// The query that tells whether a commit exists.
        /// </summary>
        private const string CommitExistsSql = "SELECT EXISTS (SELECT 1 FROM sysml2.commit WHERE id = @commit_id)";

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
        /// Creates a typed parameter.
        /// </summary>
        /// <param name="name">The name the SQL refers to the parameter by.</param>
        /// <param name="type">The <see cref="NpgsqlDbType"/> of the parameter.</param>
        /// <param name="value">The value of the parameter.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        protected static NpgsqlParameter CreateParameter(string name, NpgsqlDbType type, object value) => new(name, type) { Value = value };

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
        /// <param name="condition">The SQL condition that keeps the versions.</param>
        /// <param name="parameters">The parameters the tables and the condition refer to.</param>
        /// <param name="commitIds">The identifiers of the commits the versions are read at, verified to exist when the page is empty.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of versions, <see cref="ErrorType.NotFound"/> when a commit does not exist, or the errors the store raised.</returns>
        protected async Task<ErrorOr<PagedResult<DataVersion>>> ReadVersionPageAsync(ISqlTransaction transaction, string from, string condition,
            List<NpgsqlParameter> parameters, IReadOnlyList<Guid> commitIds, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            var page = KeysetPage.From(queryParameters);

            if (page.IsError)
            {
                return page.Errors;
            }

            var bounds = page.Value.Condition(KeysetPage.NoTimestamp, "data_version.identity_id", parameters);

            var sql = $"""
                SELECT {StoredColumns}
                FROM {from}
                WHERE {condition} AND {bounds}
                {page.Value.OrderAndLimit(KeysetPage.NoTimestamp, "data_version.identity_id")}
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

            return ErrorOrFactory.From<IReadOnlyList<DataVersion>>(
            [
                .. rows.Value.Select(row => new DataVersion
                {
                    Id = row.Version.VersionId,
                    Commit = row.CommitId,
                    Identity = new DataIdentity { Id = row.Version.IdentityId },
                    Payload = payloads.Value.GetValueOrDefault(row.Version.VersionId)
                })
            ]);
        }
    }
}
