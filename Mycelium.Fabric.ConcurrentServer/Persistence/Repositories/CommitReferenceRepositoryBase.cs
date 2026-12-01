// ------------------------------------------------------------------------------------------------
//  <copyright file="CommitReferenceRepositoryBase.cs" company="Starion Group S.A.">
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

    using NpgsqlTypes;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the repository of a kind of <see cref="CommitReference"/> over its table, whose rows a deletion only marks.
    /// </summary>
    /// <typeparam name="TReference">The type of commit reference.</typeparam>
    /// <remarks>
    /// Systems Modeling API and Services 1.0 §7.1.2 records when a commit reference is deleted, so a deleted one keeps its row and is no longer read.
    /// The schema stores no aliases, so a commit reference reads back with its name as its only alias.
    /// </remarks>
    public abstract class CommitReferenceRepositoryBase<TReference> : RecordRepositoryBase<TReference>, ICommitReferenceRepository<TReference>
        where TReference : CommitReference, new()
    {
        /// <summary>
        /// The name of the property that holds the owning project of a commit reference.
        /// </summary>
        private const string OwningProjectProperty = "owningProject";

        /// <summary>
        /// Initializes a new instance of the <see cref="CommitReferenceRepositoryBase{TReference}"/> class.
        /// </summary>
        /// <param name="tableName">The name of the table of the commit references.</param>
        /// <param name="commitColumn">The name of the column that holds the referenced commit.</param>
        protected CommitReferenceRepositoryBase(string tableName, string commitColumn)
        {
            this.TableName = tableName;
            this.CommitColumn = commitColumn;

            this.FilterColumns = new Dictionary<string, FilterColumn>
            {
                [IdProperty] = new("reference.id", NpgsqlDbType.Uuid),
                [NameProperty] = new("reference.name", NpgsqlDbType.Text),
                [OwningProjectProperty] = new("reference.project_id", NpgsqlDbType.Uuid)
            };
        }

        /// <summary>
        /// Gets the SQL of the columns <see cref="ReadRecord"/> reads.
        /// </summary>
        protected override string Columns =>
            $"reference.id, reference.project_id, reference.name, reference.description, reference.{this.CommitColumn} AS referenced_commit, reference.created, reference.deleted";

        /// <summary>
        /// Gets the name of the column that holds the referenced commit.
        /// </summary>
        protected string CommitColumn { get; }

        /// <summary>
        /// Gets the SQL of the creation timestamp of a commit reference.
        /// </summary>
        protected override string CreatedColumn => "reference.created";

        /// <summary>
        /// Gets the statements, each ended by a semicolon, that delete what only a live commit reference needs, before it is marked deleted.
        /// </summary>
        protected abstract string DeleteRelatedSql { get; }

        /// <summary>
        /// Gets the column of each property a filter can narrow the commit references by.
        /// </summary>
        protected override IReadOnlyDictionary<string, FilterColumn> FilterColumns { get; }

        /// <summary>
        /// Gets the SQL of the table the commit references are read from.
        /// </summary>
        protected override string From => $"sysml2.{this.TableName} AS reference";

        /// <summary>
        /// Gets the SQL of the identifier of a commit reference.
        /// </summary>
        protected override string IdColumn => "reference.id";

        /// <summary>
        /// Gets the SQL condition that keeps the commit references that are not deleted.
        /// </summary>
        protected override string LiveCondition => "reference.deleted IS NULL";

        /// <summary>
        /// Gets the name of the table of the commit references.
        /// </summary>
        protected string TableName { get; }

        /// <summary>
        /// Creates one commit reference.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The commit reference that is created.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created commit reference, <see cref="ErrorType.Conflict"/> when a live one of its project has its name, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<TReference>> CreateAsync(IDataStoreTransaction transaction, TReference record, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(record);

            var sql = $"""
                INSERT INTO sysml2.{this.TableName} (id, project_id, name, description, {this.CommitColumn}, created)
                VALUES (@record_id, @project_id, @name, @description, @referenced_commit, @created);
                """;

            var written = await sqlTransaction.ExecuteNonQueryAsync(sql,
            [
                CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, record.Id),
                CreateParameter("project_id", NpgsqlDbType.Uuid, record.OwningProject),
                CreateParameter("name", NpgsqlDbType.Text, record.Name),
                CreateParameter("description", NpgsqlDbType.Text, record.Description),
                CreateParameter("referenced_commit", NpgsqlDbType.Uuid, record.ReferencedCommit),
                CreateParameter("created", NpgsqlDbType.TimestampTz, record.Created)
            ], cancellationToken);

            return written.IsError ? written.Errors : record;
        }

        /// <summary>
        /// Marks a live commit reference as deleted.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the commit reference.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, <see cref="ErrorType.NotFound"/> when no live commit reference has the identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Deleted>> DeleteAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken)
        {
            var deleted = await this.MarkDeletedAsync(transaction, recordId, cancellationToken);

            return deleted.IsError ? deleted.Errors : Result.Deleted;
        }

        /// <summary>
        /// Marks a live commit reference as deleted.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the commit reference.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The commit reference with its deletion timestamp, <see cref="ErrorType.NotFound"/> when no live commit reference has the identifier, or
        /// the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<TReference>> MarkDeletedAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();

            if (!string.IsNullOrWhiteSpace(this.DeleteRelatedSql))
            {
                var released = await sqlTransaction.ExecuteNonQueryAsync(this.DeleteRelatedSql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, recordId)],
                    cancellationToken);

                if (released.IsError)
                {
                    return released.Errors;
                }
            }

            var sql = $"""
                UPDATE sysml2.{this.TableName} AS reference
                SET deleted = clock_timestamp()
                WHERE reference.id = @{RecordIdParameter} AND reference.deleted IS NULL
                RETURNING {this.Columns};
                """;

            var deleted = await sqlTransaction.ExecuteReaderAsync(sql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, recordId)], this.ReadRecord,
                cancellationToken);

            if (deleted.IsError)
            {
                return deleted.Errors;
            }

            return deleted.Value.Count == 0 ? NotFound(recordId) : deleted.Value[0];
        }

        /// <summary>
        /// Reads the commit reference of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The commit reference.</returns>
        protected override TReference ReadRecord(DbDataReader reader)
        {
            var name = reader.GetNullableString("name");

            return new TReference
            {
                Id = reader.GetGuid("id"),
                OwningProject = reader.GetGuid("project_id"),
                Name = name,
                Alias = name is null ? [] : [name],
                Description = reader.GetNullableString("description"),
                ReferencedCommit = reader.GetGuid("referenced_commit"),
                Created = reader.GetDateTime("created"),
                Deleted = reader.GetNullableDateTime("deleted")
            };
        }
    }
}
