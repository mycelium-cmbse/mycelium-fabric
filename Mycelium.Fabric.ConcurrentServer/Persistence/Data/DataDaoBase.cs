// ------------------------------------------------------------------------------------------------
//  <copyright file="DataDaoBase.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements, once for every kind of data, the writing of deletions and the dispatch of the versions that carry a payload.
    /// </summary>
    /// <typeparam name="TData">The exact type of the data whose versions are stored.</typeparam>
    public abstract class DataDaoBase<TData> : IDataDao where TData : class, IData
    {
        /// <summary>
        /// The statement that writes each deletion as a tombstone <c>element_version</c> row.
        /// </summary>
        private const string WriteTombstonesSql = """
            INSERT INTO sysml2.element_version (project_id, version_id, identity_id, commit_id, class_kind, tombstone)
            SELECT @project_id, version.version_id, version.identity_id, version.commit_id, @class_kind, true
            FROM unnest(@version_ids, @identity_ids, @commit_ids) AS version(version_id, identity_id, commit_id);
            """;

        /// <summary>
        /// Gets the <see cref="SysML2.NET.Core.ClassKind"/> of the data whose versions are stored.
        /// </summary>
        public abstract ClassKind ClassKind { get; }

        /// <summary>
        /// Gets the exact type of the data whose versions are stored.
        /// </summary>
        public Type DataType => typeof(TData);

        /// <summary>
        /// Reads, in one query, the live versions of the data with any of the given identifiers.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versionIds">The identifiers of the versions that are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The data, none for an identifier that names a deletion, another kind or no version, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versionIds"/> is <c>null</c>.</exception>
        public abstract Task<ErrorOr<IReadOnlyList<TData>>> ReadAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<Guid> versionIds,
            CancellationToken cancellationToken);

        /// <summary>
        /// Writes, in at most two statements, versions of the data.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versions">The versions that are written, each with its identifier, identity and commit; one without payload is a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versions"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">A payload is not exactly of type <typeparamref name="TData"/>.</exception>
        public async Task<ErrorOr<Success>> WriteAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<DataVersion> versions,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transaction);
            ArgumentNullException.ThrowIfNull(versions);

            var foreign = versions.FirstOrDefault(version => version.Payload != null && version.Payload.GetType() != typeof(TData));

            if (foreign != null)
            {
                throw new ArgumentException($"The version {foreign.Id} carries a {foreign.Payload.GetType().Name}, which the {this.ClassKind} DAO does not store.",
                    nameof(versions));
            }

            List<DataVersion> payloadVersions = [.. versions.Where(version => version.Payload != null)];
            List<DataVersion> tombstoneVersions = [.. versions.Where(version => version.Payload == null)];

            if (payloadVersions.Count != 0)
            {
                var written = await this.WritePayloadsAsync(transaction, projectId, payloadVersions, cancellationToken);

                if (written.IsError)
                {
                    return written.Errors;
                }
            }

            if (tombstoneVersions.Count != 0)
            {
                var written = await transaction.ExecuteNonQueryAsync(WriteTombstonesSql, this.CreateVersionParameters(projectId, tombstoneVersions), cancellationToken);

                if (written.IsError)
                {
                    return written.Errors;
                }
            }

            return Result.Success;
        }

        /// <summary>
        /// Reads, in one query, the live versions of the data with any of the given identifiers, as <see cref="IData"/>.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versionIds">The identifiers of the versions that are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The data, none for an identifier that names a deletion, another kind or no version, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versionIds"/> is <c>null</c>.</exception>
        async Task<ErrorOr<IReadOnlyList<IData>>> IDataDao.ReadAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<Guid> versionIds,
            CancellationToken cancellationToken)
        {
            var read = await this.ReadAsync(transaction, projectId, versionIds, cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            IData[] data = [.. read.Value];

            return data;
        }

        /// <summary>
        /// Creates a <c>uuid[]</c> parameter, whose type Npgsql infers from its <see cref="Guid"/> array value.
        /// </summary>
        /// <param name="name">The name the SQL refers to the parameter by.</param>
        /// <param name="identifiers">The identifiers the parameter holds, in order.</param>
        /// <returns>The <see cref="NpgsqlParameter{T}"/>.</returns>
        protected static NpgsqlParameter<Guid[]> CreateIdentifiersParameter(string name, IEnumerable<Guid> identifiers) => new(name, [.. identifiers]);

        /// <summary>
        /// Creates a typed parameter.
        /// </summary>
        /// <param name="name">The name the SQL refers to the parameter by.</param>
        /// <param name="type">The <see cref="NpgsqlDbType"/> of the parameter.</param>
        /// <param name="value">The value of the parameter.</param>
        /// <returns>The <see cref="NpgsqlParameter"/>.</returns>
        protected static NpgsqlParameter CreateParameter(string name, NpgsqlDbType type, object value) => new(name, type) { Value = value };

        /// <summary>
        /// Creates the parameters that identify the project and the kind of the data.
        /// </summary>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <returns>The <c>project_id</c> and <c>class_kind</c> parameters.</returns>
        protected List<NpgsqlParameter> CreateKindParameters(Guid projectId) =>
        [
            CreateParameter("project_id", NpgsqlDbType.Uuid, projectId),
            CreateParameter("class_kind", NpgsqlDbType.Smallint, (short)this.ClassKind)
        ];

        /// <summary>
        /// Creates the parameters that identify versions, their identities and their commits, aligned by position.
        /// </summary>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versions">The versions the parameters describe.</param>
        /// <returns>The parameters shared by every write statement.</returns>
        protected List<NpgsqlParameter> CreateVersionParameters(Guid projectId, IReadOnlyCollection<DataVersion> versions) =>
        [
            .. this.CreateKindParameters(projectId),
            CreateIdentifiersParameter("version_ids", versions.Select(version => version.Id)),
            CreateIdentifiersParameter("identity_ids", versions.Select(version => version.Identity.Id)),
            CreateIdentifiersParameter("commit_ids", versions.Select(version => version.Commit))
        ];

        /// <summary>
        /// Writes, in one statement, versions that carry a payload of type <typeparamref name="TData"/>.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versions">The versions that are written, none of them a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, or the errors the store raised.</returns>
        protected abstract Task<ErrorOr<Success>> WritePayloadsAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<DataVersion> versions,
            CancellationToken cancellationToken);
    }
}
