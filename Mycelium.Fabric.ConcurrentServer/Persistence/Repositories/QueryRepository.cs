// ------------------------------------------------------------------------------------------------
//  <copyright file="QueryRepository.cs" company="Starion Group S.A.">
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
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Text.Json.Serialization.Metadata;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the <see cref="IQueryRepository"/> over the <c>query</c> table, whose rows a deletion only marks.
    /// </summary>
    /// <remarks>
    /// The definition of a query, its <c>select</c>, <c>where</c>, <c>scope</c> and <c>orderBy</c> (Systems Modeling API and Services 1.0 §7.1.4),
    /// is kept in <c>query_json</c>. The schema stores no aliases, so a query reads back with its name as its only alias.
    /// </remarks>
    public sealed class QueryRepository : RecordRepositoryBase<Query>, IQueryRepository
    {
        /// <summary>
        /// The statement that inserts a query.
        /// </summary>
        private const string InsertSql = """
            INSERT INTO sysml2.query (id, project_id, name, description, query_json)
            VALUES (@record_id, @project_id, @name, @description, @query_json);
            """;

        /// <summary>
        /// The statement that updates a live query.
        /// </summary>
        private const string UpdateSql = """
            UPDATE sysml2.query
            SET name = @name, description = @description, query_json = @query_json
            WHERE id = @record_id AND deleted IS NULL;
            """;

        /// <summary>
        /// The statement that marks a live query as deleted.
        /// </summary>
        private const string DeleteSql = "UPDATE sysml2.query SET deleted = clock_timestamp() WHERE id = @record_id AND deleted IS NULL;";

        /// <summary>
        /// The name of the property that holds the project of a query.
        /// </summary>
        private const string ProjectProperty = "project";

        /// <summary>
        /// The options that write and read the definition of a query, its constraints tagged by their type.
        /// </summary>
        private static readonly JsonSerializerOptions DefinitionOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() },
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { TagConstraintTypes } }
        };

        /// <summary>
        /// Gets the SQL of the columns <see cref="ReadRecord"/> reads.
        /// </summary>
        protected override string Columns => "query.id, query.project_id, query.name, query.description, query.query_json";

        /// <summary>
        /// Gets the SQL of the creation timestamp of a query.
        /// </summary>
        protected override string CreatedColumn => "query.created";

        /// <summary>
        /// Gets the column of each property a filter can narrow the queries by.
        /// </summary>
        protected override IReadOnlyDictionary<string, FilterColumn> FilterColumns { get; } = new Dictionary<string, FilterColumn>
        {
            [IdProperty] = new("query.id", NpgsqlDbType.Uuid),
            [NameProperty] = new("query.name", NpgsqlDbType.Text),
            [ProjectProperty] = new("query.project_id", NpgsqlDbType.Uuid)
        };

        /// <summary>
        /// Gets the SQL of the table the queries are read from.
        /// </summary>
        protected override string From => "sysml2.query AS query";

        /// <summary>
        /// Gets the SQL of the identifier of a query.
        /// </summary>
        protected override string IdColumn => "query.id";

        /// <summary>
        /// Gets the SQL condition that keeps the queries that are not deleted.
        /// </summary>
        protected override string LiveCondition => "query.deleted IS NULL";

        /// <summary>
        /// Creates one query.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The query that is created.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created query, <see cref="ErrorType.Conflict"/> when a live query of its project has its name, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Query>> CreateAsync(IDataStoreTransaction transaction, Query record, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(record);

            var written = await sqlTransaction.ExecuteNonQueryAsync(InsertSql,
            [
                CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, record.Id),
                CreateParameter("project_id", NpgsqlDbType.Uuid, record.Project),
                .. CreateWriteParameters(record)
            ], cancellationToken);

            return written.IsError ? written.Errors : record;
        }

        /// <summary>
        /// Marks a live query as deleted.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the query.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, <see cref="ErrorType.NotFound"/> when no live query has the identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Deleted>> DeleteAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken)
        {
            var deleted = await ExecuteOnExistingAsync(transaction, DeleteSql, recordId, [], cancellationToken);

            return deleted.IsError ? deleted.Errors : Result.Deleted;
        }

        /// <summary>
        /// Updates the name, the description and the definition of a live query.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The query that is updated.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The updated query, <see cref="ErrorType.NotFound"/> when no live query has its identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Query>> UpdateAsync(IDataStoreTransaction transaction, Query record, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(record);

            var updated = await ExecuteOnExistingAsync(transaction, UpdateSql, record.Id, CreateWriteParameters(record), cancellationToken);

            return updated.IsError ? updated.Errors : record;
        }

        /// <summary>
        /// Reads the query of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="Query"/>.</returns>
        protected override Query ReadRecord(DbDataReader reader)
        {
            var name = reader.GetNullableString("name");
            var definition = JsonSerializer.Deserialize<QueryDefinition>(reader.GetFieldValue<byte[]>(reader.GetOrdinal("query_json")), DefinitionOptions);

            return new Query
            {
                Id = reader.GetGuid("id"),
                Project = reader.GetGuid("project_id"),
                Name = name,
                Alias = name is null ? [] : [name],
                Description = reader.GetNullableString("description"),
                Select = definition.Select ?? [],
                Where = definition.Where,
                Scope = definition.Scope ?? [],
                OrderBy = definition.OrderBy ?? []
            };
        }

        /// <summary>
        /// Creates the parameters of the properties of a query that are written.
        /// </summary>
        /// <param name="record">The query.</param>
        /// <returns>The <c>name</c>, <c>description</c> and <c>query_json</c> parameters.</returns>
        private static IEnumerable<NpgsqlParameter> CreateWriteParameters(Query record)
        {
            var definition = new QueryDefinition(record.Select, record.Where, record.Scope, record.OrderBy);

            return
            [
                CreateParameter("name", NpgsqlDbType.Text, record.Name),
                CreateParameter("description", NpgsqlDbType.Text, record.Description),
                CreateParameter("query_json", NpgsqlDbType.Jsonb, JsonSerializer.SerializeToUtf8Bytes(definition, DefinitionOptions))
            ];
        }

        /// <summary>
        /// Tags each constraint of a definition by its type, so that it reads back as the same kind of constraint.
        /// </summary>
        /// <param name="typeInfo">The <see cref="JsonTypeInfo"/> of a serialized type.</param>
        private static void TagConstraintTypes(JsonTypeInfo typeInfo)
        {
            if (typeInfo.Type != typeof(Constraint))
            {
                return;
            }

            typeInfo.PolymorphismOptions = new JsonPolymorphismOptions
            {
                TypeDiscriminatorPropertyName = "@type",
                DerivedTypes =
                {
                    new JsonDerivedType(typeof(PrimitiveConstraint), nameof(PrimitiveConstraint)),
                    new JsonDerivedType(typeof(CompositeConstraint), nameof(CompositeConstraint))
                }
            };
        }

        /// <summary>
        /// The definition of a query, as <c>query_json</c> holds it.
        /// </summary>
        /// <param name="Select">The names of the properties the query returns.</param>
        /// <param name="Where">The <see cref="Constraint"/> the data satisfies.</param>
        /// <param name="Scope">The identifiers of the data the query is evaluated on.</param>
        /// <param name="OrderBy">The names of the properties the results are ordered by.</param>
        private sealed record QueryDefinition(List<string> Select, Constraint Where, List<Guid> Scope, List<string> OrderBy);
    }
}
