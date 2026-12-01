// ------------------------------------------------------------------------------------------------
//  <copyright file="CommitRepository.cs" company="Starion Group S.A.">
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
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the <see cref="ICommitRepository"/> over the <c>commit</c> and <c>commit_parent</c> tables.
    /// </summary>
    /// <remarks>
    /// The change of a commit is the set of <c>element_version</c> rows written at it, so a commit is created before its versions and reads its
    /// change back from them. The schema stores neither the name nor the aliases of a commit.
    /// </remarks>
    public sealed class CommitRepository : RecordRepositoryBase<Commit>, ICommitRepository
    {
        /// <summary>
        /// The SQL of the columns of a commit, qualified by the alias <c>commit_record</c>.
        /// </summary>
        internal const string CommitColumns = """
            commit_record.id, commit_record.project_id, commit_record.description, commit_record.created,
                ARRAY(SELECT parent.parent_commit_id FROM sysml2.commit_parent AS parent WHERE parent.commit_id = commit_record.id ORDER BY parent.ordinal) AS previous_commits,
                ARRAY(SELECT version.version_id FROM sysml2.element_version AS version
                      WHERE version.project_id = commit_record.project_id AND version.commit_id = commit_record.id ORDER BY version.version_id) AS change
            """;

        /// <summary>
        /// The statements that insert a commit, in the newest release of the metamodel the store holds, and its previous commits.
        /// </summary>
        private const string InsertSql = """
            INSERT INTO sysml2.commit (id, project_id, description, created, model_version_id)
            SELECT @record_id, @project_id, @description, @created, max(model_version.id) FROM sysml2.model_version;
            INSERT INTO sysml2.commit_parent (commit_id, parent_commit_id, ordinal)
            SELECT @record_id, parent.id, parent.ordinal - 1 FROM unnest(@previous_commits) WITH ORDINALITY AS parent(id, ordinal);
            """;

        /// <summary>
        /// The name of the property that holds the owning project of a commit.
        /// </summary>
        private const string OwningProjectProperty = "owningProject";

        /// <summary>
        /// Gets the SQL of the columns <see cref="ReadRecord"/> reads.
        /// </summary>
        protected override string Columns => CommitColumns;

        /// <summary>
        /// Gets the SQL of the creation timestamp of a commit.
        /// </summary>
        protected override string CreatedColumn => "commit_record.created";

        /// <summary>
        /// Gets the column of each property a filter can narrow the commits by.
        /// </summary>
        protected override IReadOnlyDictionary<string, FilterColumn> FilterColumns { get; } = new Dictionary<string, FilterColumn>
        {
            [IdProperty] = new("commit_record.id", NpgsqlDbType.Uuid),
            [OwningProjectProperty] = new("commit_record.project_id", NpgsqlDbType.Uuid)
        };

        /// <summary>
        /// Gets the SQL of the table the commits are read from.
        /// </summary>
        protected override string From => "sysml2.commit AS commit_record";

        /// <summary>
        /// Gets the SQL of the identifier of a commit.
        /// </summary>
        protected override string IdColumn => "commit_record.id";

        /// <summary>
        /// Gets the SQL condition that keeps every commit, a commit being indestructible.
        /// </summary>
        protected override string LiveCondition => "TRUE";

        /// <summary>
        /// Reads the commit of the current row of a query that selects <see cref="CommitColumns"/>.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="Commit"/>.</returns>
        internal static Commit ReadCommit(DbDataReader reader) =>
            new()
            {
                Id = reader.GetGuid("id"),
                OwningProject = reader.GetGuid("project_id"),
                Description = reader.GetNullableString("description"),
                Created = reader.GetDateTime("created"),
                PreviousCommits = reader.GetGuidList("previous_commits"),
                Change = reader.GetGuidList("change")
            };

        /// <summary>
        /// Creates one commit, with its previous commits and without any version.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The commit that is created; its creation timestamp is strictly newer than that of each previous commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created commit, or the errors the store raised, such as <see cref="ErrorType.Validation"/> when a timestamp is not newer.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Commit>> CreateAsync(IDataStoreTransaction transaction, Commit record, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(record);

            var written = await sqlTransaction.ExecuteNonQueryAsync(InsertSql,
            [
                CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, record.Id),
                CreateParameter("project_id", NpgsqlDbType.Uuid, record.OwningProject),
                CreateParameter("description", NpgsqlDbType.Text, record.Description),
                CreateParameter("created", NpgsqlDbType.TimestampTz, record.Created),
                new NpgsqlParameter<Guid[]>("previous_commits", [.. record.PreviousCommits ?? []])
            ], cancellationToken);

            return written.IsError ? written.Errors : record;
        }

        /// <summary>
        /// Refuses to delete a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: Systems Modeling API and Services 1.0 §7.1.2 makes a commit indestructible.</exception>
        public override Task<ErrorOr<Deleted>> DeleteAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Systems Modeling API and Services 1.0 §7.1.2 makes a commit indestructible; it goes only with its project.");

        /// <summary>
        /// Refuses to update a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: Systems Modeling API and Services 1.0 §7.1.2 makes a commit immutable.</exception>
        public override Task<ErrorOr<Commit>> UpdateAsync(IDataStoreTransaction transaction, Commit record, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Systems Modeling API and Services 1.0 §7.1.2 makes a commit immutable.");

        /// <summary>
        /// Reads the commit of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="Commit"/>.</returns>
        protected override Commit ReadRecord(DbDataReader reader) => ReadCommit(reader);
    }
}
