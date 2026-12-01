// ------------------------------------------------------------------------------------------------
//  <copyright file="ApiDataDaoBase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Dao
{
    using System;
    using System.Collections.Generic;
    using System.Data.Common;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using Npgsql;

    using SysML2.NET.Common;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the <see cref="IApiDataDao"/> of an API data record, whose properties are columns of its own version table.
    /// </summary>
    /// <typeparam name="TData">The type of the API data record.</typeparam>
    /// <remarks>
    /// The read query selects <c>identity_id</c> and the columns <see cref="ReadData"/> reads; the write statement takes the parameters of
    /// <see cref="DataDaoBase{TData}.CreateVersionParameters"/> and those of <see cref="CreatePayloadParameters"/>, aligned by position.
    /// </remarks>
    public abstract class ApiDataDaoBase<TData> : DataDaoBase<TData>, IApiDataDao where TData : class, IData
    {
        /// <summary>
        /// Gets the query that reads the live versions with the given identifiers, one row each.
        /// </summary>
        protected abstract string ReadSql { get; }

        /// <summary>
        /// Gets the statement that writes versions with payload in <c>element_version</c> and in the version table of the record.
        /// </summary>
        protected abstract string WriteSql { get; }

        /// <summary>
        /// Reads, in one query, the live versions of the record with any of the given identifiers.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versionIds">The identifiers of the versions that are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The records, none for an identifier that names a deletion, another kind or no version, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versionIds"/> is <c>null</c>.</exception>
        public override async Task<ErrorOr<IReadOnlyList<TData>>> ReadAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<Guid> versionIds,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transaction);
            ArgumentNullException.ThrowIfNull(versionIds);

            if (versionIds.Count == 0)
            {
                IReadOnlyList<TData> none = [];

                return ErrorOrFactory.From(none);
            }

            List<NpgsqlParameter> parameters = [.. this.CreateKindParameters(projectId), CreateIdentifiersParameter("version_ids", versionIds)];

            return await transaction.ExecuteReaderAsync(this.ReadSql, parameters, this.ReadData, cancellationToken);
        }

        /// <summary>
        /// Creates the parameters that carry the properties of the records, aligned by position.
        /// </summary>
        /// <param name="payloads">The records that are written.</param>
        /// <returns>The parameters.</returns>
        protected abstract IEnumerable<NpgsqlParameter> CreatePayloadParameters(IReadOnlyList<TData> payloads);

        /// <summary>
        /// Reads the record of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The record.</returns>
        protected abstract TData ReadData(DbDataReader reader);

        /// <summary>
        /// Writes, in one statement, versions of the record that carry a payload.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versions">The versions that are written, none of them a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, or the errors the store raised.</returns>
        protected override async Task<ErrorOr<Success>> WritePayloadsAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<DataVersion> versions,
            CancellationToken cancellationToken)
        {
            List<NpgsqlParameter> parameters =
            [
                .. this.CreateVersionParameters(projectId, versions),
                .. this.CreatePayloadParameters([.. versions.Select(version => (TData)version.Payload)])
            ];

            var written = await transaction.ExecuteNonQueryAsync(this.WriteSql, parameters, cancellationToken);

            return written.IsError ? written.Errors : Result.Success;
        }
    }
}
