// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Pim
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
    /// Implements the <see cref="IProjectRepository"/> over the <c>project</c> table.
    /// </summary>
    /// <remarks>
    /// The schema stores no aliases, so a project reads back with its name as its only alias (§7.1.1 requires the name to be one).
    /// </remarks>
    public sealed class ProjectRepository : RecordRepositoryBase<Project>, IProjectRepository
    {
        /// <summary>
        /// The statement that inserts a project.
        /// </summary>
        private const string InsertSql = """
            INSERT INTO sysml2.project (id, name, description, resource_identifier, created, default_branch_id)
            VALUES (@record_id, @name, @description, @resource_identifier, @created, @default_branch_id);
            """;

        /// <summary>
        /// The statement that updates a project.
        /// </summary>
        private const string UpdateSql = """
            UPDATE sysml2.project
            SET name = @name, description = @description, resource_identifier = @resource_identifier, default_branch_id = @default_branch_id
            WHERE id = @record_id;
            """;

        /// <summary>
        /// The statements that delete everything a project holds, then the project itself.
        /// </summary>
        /// <remarks>
        /// The order of the deletions follows the purge procedure of the <c>SysML2.NET.Dal</c> schema; the subtype and link tables cascade from
        /// <c>element_version</c>. The commit graph and the commit references are deleted before the commits, as their references to commits
        /// are checked by each cascaded deletion rather than once at the end. The head graphs of the branches are left in place: no key ties them to the
        /// deleted rows, and their partitions are reclaimed in the background.
        /// </remarks>
        private const string DeleteSql = """
            DELETE FROM sysml2.derived_version WHERE project_id = @record_id;
            DELETE FROM sysml2.branch_head WHERE project_id = @record_id;
            DELETE FROM sysml2.commit_checkpoint WHERE project_id = @record_id;
            DELETE FROM sysml2.commit_checkpoint_registry WHERE project_id = @record_id;
            DELETE FROM sysml2.element_version WHERE project_id = @record_id;
            DELETE FROM sysml2.data_identity WHERE project_id = @record_id;
            DELETE FROM sysml2.commit_parent AS parent USING sysml2.commit AS child WHERE child.id = parent.commit_id AND child.project_id = @record_id;
            DELETE FROM sysml2.tag WHERE project_id = @record_id;
            DELETE FROM sysml2.branch WHERE project_id = @record_id;
            DELETE FROM sysml2.query WHERE project_id = @record_id;
            DELETE FROM sysml2.commit WHERE project_id = @record_id;
            DELETE FROM sysml2.project WHERE id = @record_id;
            """;

        /// <summary>
        /// The query that locks a project, and so holds back the usages that would reference it.
        /// </summary>
        private const string LockSql = "SELECT TRUE FROM sysml2.project WHERE id = @record_id FOR UPDATE";

        /// <summary>
        /// The query that locks a project identifier until the transaction ends, before any project may have it.
        /// </summary>
        private const string LockIdentifierSql = "SELECT pg_advisory_xact_lock(hashtextextended('mycelium_fabric.project:' || @record_id::text, 0))";

        /// <summary>
        /// The query that tells whether another project uses one of the commits of a project.
        /// </summary>
        /// <remarks>
        /// Run after <see cref="LockSql"/> as a statement of its own, so its snapshot includes the usages committed while the lock was awaited.
        /// </remarks>
        private const string UsedSql = """
            SELECT EXISTS (SELECT 1 FROM sysml2.project_usage_version WHERE used_project = @record_id AND project_id <> @record_id)
            """;

        /// <summary>
        /// Gets the SQL of the columns <see cref="ReadRecord"/> reads.
        /// </summary>
        protected override string Columns => "project.id, project.name, project.description, project.resource_identifier, project.created, project.default_branch_id";

        /// <summary>
        /// Gets the SQL of the creation timestamp of a project.
        /// </summary>
        protected override string CreatedColumn => "project.created";

        /// <summary>
        /// Gets the column of each property a filter can narrow the projects by.
        /// </summary>
        protected override IReadOnlyDictionary<string, FilterColumn> FilterColumns { get; } = new Dictionary<string, FilterColumn>
        {
            [IdProperty] = new("project.id", NpgsqlDbType.Uuid),
            [NameProperty] = new("project.name", NpgsqlDbType.Text)
        };

        /// <summary>
        /// Gets the SQL of the table the projects are read from.
        /// </summary>
        protected override string From => "sysml2.project AS project";

        /// <summary>
        /// Gets the SQL of the identifier of a project.
        /// </summary>
        protected override string IdColumn => "project.id";

        /// <summary>
        /// Gets the SQL condition that keeps every project, a project being deleted for good.
        /// </summary>
        protected override string LiveCondition => "TRUE";

        /// <summary>
        /// Creates one project.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The project that is created.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created project, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        /// <remarks>
        /// The default branch is checked when the transaction commits, so the project can be created before it.
        /// </remarks>
        public override async Task<ErrorOr<Project>> CreateAsync(IDataStoreTransaction transaction, Project record, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(record);

            var written = await sqlTransaction.ExecuteNonQueryAsync(InsertSql,
            [
                CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, record.Id),
                CreateParameter("created", NpgsqlDbType.TimestampTz, record.Created),
                .. CreateWriteParameters(record)
            ], cancellationToken);

            return written.IsError ? written.Errors : record;
        }

        /// <summary>
        /// Deletes a project and everything it holds.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the project.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The outcome of the operation, <see cref="ErrorType.NotFound"/> when no project has the identifier, <see cref="ErrorType.Conflict"/> while
        /// another project uses one of its commits, or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Deleted>> DeleteAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();

            var locked = await sqlTransaction.ExecuteReaderAsync(LockSql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, recordId)],
                reader => reader.GetBoolean(0), cancellationToken);

            if (locked.IsError)
            {
                return locked.Errors;
            }

            if (locked.Value.Count == 0)
            {
                return NotFound(recordId);
            }

            var used = await sqlTransaction.ExecuteReaderAsync(UsedSql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, recordId)],
                reader => reader.GetBoolean(0), cancellationToken);

            if (used.IsError)
            {
                return used.Errors;
            }

            if (used.Value[0])
            {
                return Error.Conflict("project.used", $"Project {recordId} cannot be deleted while another project uses one of its commits.");
            }

            var deleted = await sqlTransaction.ExecuteNonQueryAsync(DeleteSql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, recordId)], cancellationToken);

            return deleted.IsError ? deleted.Errors : Result.Deleted;
        }

        /// <summary>
        /// Locks a project identifier until the transaction ends, whether or not a project has it yet, so that two transactions creating the same project
        /// apply one after the other.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success once the lock is held, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<Success>> LockIdentifierAsync(IDataStoreTransaction transaction, Guid projectId, CancellationToken cancellationToken)
        {
            var locked = await transaction.AsSqlTransaction()
                .ExecuteNonQueryAsync(LockIdentifierSql, [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, projectId)], cancellationToken);

            return locked.IsError ? locked.Errors : Result.Success;
        }

        /// <summary>
        /// Reads a project and locks it until the transaction ends, so that concurrent changes to it apply one after the other.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The project, <see cref="ErrorType.NotFound"/> when no project has the identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<Project>> ReadForUpdateAsync(IDataStoreTransaction transaction, Guid projectId, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();

            var projects = await sqlTransaction.ExecuteReaderAsync($"SELECT {this.Columns} FROM {this.From} WHERE {this.IdColumn} = @{RecordIdParameter} FOR UPDATE",
                [CreateParameter(RecordIdParameter, NpgsqlDbType.Uuid, projectId)], this.ReadRecord, cancellationToken);

            if (projects.IsError)
            {
                return projects.Errors;
            }

            return projects.Value.Count == 0 ? NotFound(projectId) : projects.Value[0];
        }

        /// <summary>
        /// Updates the name, the description, the resource identifier and the default branch of a project.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The project that is updated.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The updated project, <see cref="ErrorType.NotFound"/> when no project has its identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Project>> UpdateAsync(IDataStoreTransaction transaction, Project record, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(record);

            var updated = await ExecuteOnExistingAsync(transaction, UpdateSql, record.Id, CreateWriteParameters(record), cancellationToken);

            return updated.IsError ? updated.Errors : record;
        }

        /// <summary>
        /// Reads the project of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="Project"/>.</returns>
        protected override Project ReadRecord(DbDataReader reader)
        {
            var name = reader.GetNullableString("name");

            return new Project
            {
                Id = reader.GetGuid("id"),
                Name = name,
                Alias = name is null ? [] : [name],
                Description = reader.GetNullableString("description"),
                ResourceIdentifier = reader.GetNullableString("resource_identifier"),
                Created = reader.GetDateTime("created"),
                DefaultBranch = reader.GetNullableGuid("default_branch_id") ?? Guid.Empty
            };
        }

        /// <summary>
        /// Creates the parameters of the properties of a project that are written.
        /// </summary>
        /// <param name="record">The project.</param>
        /// <returns>The <c>name</c>, <c>description</c>, <c>resource_identifier</c> and <c>default_branch_id</c> parameters.</returns>
        private static IEnumerable<NpgsqlParameter> CreateWriteParameters(Project record) =>
        [
            CreateParameter("name", NpgsqlDbType.Text, record.Name),
            CreateParameter("description", NpgsqlDbType.Text, record.Description),
            CreateParameter("resource_identifier", NpgsqlDbType.Text, record.ResourceIdentifier),
            CreateParameter("default_branch_id", NpgsqlDbType.Uuid, record.DefaultBranch == Guid.Empty ? null : (Guid?)record.DefaultBranch)
        ];
    }
}
