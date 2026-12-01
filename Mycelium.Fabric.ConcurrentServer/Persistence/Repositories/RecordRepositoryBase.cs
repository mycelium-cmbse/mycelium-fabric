// ------------------------------------------------------------------------------------------------
//  <copyright file="RecordRepositoryBase.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.PIM;
    using SysML2.NET.PSM;

    /// <summary>
    /// Implements, once for every record, the reads of the <see cref="IRecordRepository{TRecord}"/> over the table a subclass names.
    /// </summary>
    /// <typeparam name="TRecord">The type of record that is read and written.</typeparam>
    /// <remarks>
    /// Pages are keyed on the creation timestamp and the identifier of the record (Systems Modeling API and Services 1.0 §8.1.3), oldest first.
    /// </remarks>
    public abstract class RecordRepositoryBase<TRecord> : IRecordRepository<TRecord> where TRecord : Record
    {
        /// <summary>
        /// The name of the property that holds the identifier of a record.
        /// </summary>
        protected const string IdProperty = "id";

        /// <summary>
        /// The name of the property that holds the name of a record.
        /// </summary>
        protected const string NameProperty = "name";

        /// <summary>
        /// The name of the parameter that carries the identifier of the record a statement reads or writes.
        /// </summary>
        protected const string RecordIdParameter = "record_id";

        /// <summary>
        /// The name of the column every read selects the creation timestamp of a record as.
        /// </summary>
        private const string PageCreatedColumn = "page_created";

        /// <summary>
        /// Gets the SQL of the columns <see cref="ReadRecord"/> reads, qualified by the aliases of <see cref="From"/>.
        /// </summary>
        protected abstract string Columns { get; }

        /// <summary>
        /// Gets the SQL of the creation timestamp of a record, which orders the pages.
        /// </summary>
        protected abstract string CreatedColumn { get; }

        /// <summary>
        /// Gets the column of each property a <see cref="SearchFilter"/> can filter the records on, by property name.
        /// </summary>
        protected abstract IReadOnlyDictionary<string, FilterColumn> FilterColumns { get; }

        /// <summary>
        /// Gets the SQL of the tables the records are read from, with their aliases.
        /// </summary>
        protected abstract string From { get; }

        /// <summary>
        /// Gets the SQL of the identifier of a record.
        /// </summary>
        protected abstract string IdColumn { get; }

        /// <summary>
        /// Gets the SQL condition that keeps the records that are not deleted.
        /// </summary>
        protected abstract string LiveCondition { get; }

        /// <summary>
        /// Gets the name of the record type, as error codes start with it.
        /// </summary>
        private static string RecordName => $"{char.ToLowerInvariant(typeof(TRecord).Name[0])}{typeof(TRecord).Name[1..]}";

        /// <summary>
        /// Creates one record.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The record that is created.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created record, or the errors the store raised.</returns>
        public abstract Task<ErrorOr<TRecord>> CreateAsync(IDataStoreTransaction transaction, TRecord record, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes the record with the given identifier.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the record that is deleted.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, <see cref="ErrorType.NotFound"/> when no live record has the identifier, or the errors the store raised.</returns>
        public abstract Task<ErrorOr<Deleted>> DeleteAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken);

        /// <summary>
        /// Reads one page of the live records.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of records, or the errors that prevented reading it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public Task<ErrorOr<PagedResult<TRecord>>> ReadAsync(IDataStoreTransaction transaction, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            return this.ReadPageAsync(transaction, "TRUE", [], queryParameters, cancellationToken);
        }

        /// <summary>
        /// Reads one page of the live records that satisfy a filter.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="filter">The <see cref="SearchFilter"/> the records are narrowed by.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The page of records, <see cref="ErrorType.Validation"/> when the filter names a property the records cannot be filtered on, or the errors
        /// that prevented reading it.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="filter"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public Task<ErrorOr<PagedResult<TRecord>>> ReadByFilterAsync(IDataStoreTransaction transaction, SearchFilter filter, QueryParameters queryParameters,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(filter);

            List<NpgsqlParameter> parameters = [];
            var condition = filter.ToSql(this.FilterColumns, parameters);

            return condition.IsError
                ? Task.FromResult<ErrorOr<PagedResult<TRecord>>>(condition.Errors)
                : this.ReadPageAsync(transaction, condition.Value, parameters, queryParameters, cancellationToken);
        }

        /// <summary>
        /// Reads the live record with the given identifier.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the record that is read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The record, <see cref="ErrorType.NotFound"/> when no live record has the identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<TRecord>> ReadByIdAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();

            var sql = $"SELECT {this.Columns} FROM {this.From} WHERE {this.IdColumn} = @{RecordIdParameter} AND {this.LiveCondition}";

            var records = await sqlTransaction.ExecuteReaderAsync(sql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, recordId)], this.ReadRecord, cancellationToken);

            if (records.IsError)
            {
                return records.Errors;
            }

            var completed = await this.CompleteAsync(sqlTransaction, records.Value, cancellationToken);

            if (completed.IsError)
            {
                return completed.Errors;
            }

            return completed.Value.Count == 0 ? NotFound(recordId) : completed.Value[0];
        }

        /// <summary>
        /// Updates one live record.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The record that is updated.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The updated record, <see cref="ErrorType.NotFound"/> when no live record has its identifier, or the errors the store raised.</returns>
        public abstract Task<ErrorOr<TRecord>> UpdateAsync(IDataStoreTransaction transaction, TRecord record, CancellationToken cancellationToken);

        /// <summary>
        /// Creates a typed parameter, <c>DBNull</c> standing for a <c>null</c> value.
        /// </summary>
        /// <param name="name">The name the SQL refers to the parameter by.</param>
        /// <param name="type">The <see cref="NpgsqlDbType"/> of the parameter.</param>
        /// <param name="value">The value of the parameter.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        protected static NpgsqlParameter CreateParameter(string name, NpgsqlDbType type, object value) => new(name, type) { Value = value ?? DBNull.Value };

        /// <summary>
        /// Creates the error that no live record has an identifier.
        /// </summary>
        /// <param name="recordId">The identifier.</param>
        /// <returns>The <see cref="ErrorType.NotFound"/> error.</returns>
        protected static Error NotFound(Guid recordId) => Error.NotFound($"{RecordName}.notFound", $"No {typeof(TRecord).Name} {recordId} exists.");

        /// <summary>
        /// Completes the records a read selected with what their rows do not hold.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="records">The records, as <see cref="ReadRecord"/> read them.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The completed records, in the same order, or the errors the store raised.</returns>
        protected virtual Task<ErrorOr<IReadOnlyList<TRecord>>> CompleteAsync(ISqlTransaction transaction, IReadOnlyList<TRecord> records, CancellationToken cancellationToken)
        {
            return Task.FromResult(ErrorOrFactory.From(records));
        }

        /// <summary>
        /// Runs the statement that deletes or updates one live record.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="sql">The statement, whose last command affects the record when it is live.</param>
        /// <param name="recordId">The identifier of the record.</param>
        /// <param name="parameters">The parameters of the statement besides <see cref="RecordIdParameter"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, <see cref="ErrorType.NotFound"/> when the statement affects no row, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="parameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        protected static async Task<ErrorOr<Success>> ExecuteOnExistingAsync(IDataStoreTransaction transaction, string sql, Guid recordId,
            IEnumerable<NpgsqlParameter> parameters, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(parameters);

            var affected = await sqlTransaction.ExecuteNonQueryAsync(sql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, recordId), .. parameters], cancellationToken);

            if (affected.IsError)
            {
                return affected.Errors;
            }

            return affected.Value == 0 ? NotFound(recordId) : Result.Success;
        }

        /// <summary>
        /// Reads the record of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on a row that selects <see cref="Columns"/>.</param>
        /// <returns>The record.</returns>
        protected abstract TRecord ReadRecord(DbDataReader reader);

        /// <summary>
        /// Reads one page of the live records that satisfy a SQL condition.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="condition">The SQL condition.</param>
        /// <param name="parameters">The parameters the condition refers to.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of records, or the errors that prevented reading it.</returns>
        private async Task<ErrorOr<PagedResult<TRecord>>> ReadPageAsync(IDataStoreTransaction transaction, string condition, List<NpgsqlParameter> parameters,
            QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            var page = KeysetPage.From(queryParameters);

            if (page.IsError)
            {
                return page.Errors;
            }

            var bounds = page.Value.Condition(this.CreatedColumn, this.IdColumn, parameters);

            var sql = $"""
                SELECT {this.CreatedColumn} AS {PageCreatedColumn}, {this.Columns}
                FROM {this.From}
                WHERE {this.LiveCondition} AND {condition} AND {bounds}
                {page.Value.OrderAndLimit(this.CreatedColumn, this.IdColumn)}
                """;

            var rows = await sqlTransaction.ExecuteReaderAsync(sql, parameters, this.ReadPageRow, cancellationToken);

            if (rows.IsError)
            {
                return rows.Errors;
            }

            var completed = await this.CompleteAsync(sqlTransaction, [.. rows.Value.Select(row => row.Record)], cancellationToken);

            if (completed.IsError)
            {
                return completed.Errors;
            }

            var createdById = rows.Value.ToDictionary(row => row.Record.Id, row => row.Created);

            return page.Value.ToResult(completed.Value, record => (createdById[record.Id], record.Id));
        }

        /// <summary>
        /// Reads the record of the current row of a page, with its creation timestamp.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The record and its creation timestamp.</returns>
        private (TRecord Record, DateTime Created) ReadPageRow(DbDataReader reader) => (this.ReadRecord(reader), reader.GetDateTime(PageCreatedColumn));
    }
}
