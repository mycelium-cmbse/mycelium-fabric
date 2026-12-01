// ------------------------------------------------------------------------------------------------
//  <copyright file="DataPayloadReader.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using SysML2.NET.Common;

    /// <summary>
    /// Implements the <see cref="IDataPayloadReader"/> over the <see cref="IDataDaoProvider"/>.
    /// </summary>
    public sealed class DataPayloadReader : IDataPayloadReader
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DataPayloadReader"/> class.
        /// </summary>
        /// <param name="dataDaoProvider">The <see cref="IDataDaoProvider"/> of the kinds of data.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dataDaoProvider"/> is <c>null</c>.</exception>
        public DataPayloadReader(IDataDaoProvider dataDaoProvider)
        {
            this.DataDaoProvider = dataDaoProvider ?? throw new ArgumentNullException(nameof(dataDaoProvider));
        }

        /// <summary>
        /// Gets the <see cref="IDataDaoProvider"/> of the kinds of data.
        /// </summary>
        private IDataDaoProvider DataDaoProvider { get; }

        /// <summary>
        /// Reads the payloads of stored versions, with one query per kind of data.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="versions">The <see cref="StoredVersion"/>s whose payloads are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The payload of each version that has one, by version identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versions"/> is <c>null</c>.</exception>
        /// <remarks>
        /// A payload carries the identifier of its identity, not of its version, so two versions of one identity are read by separate queries.
        /// </remarks>
        public async Task<ErrorOr<IReadOnlyDictionary<Guid, IData>>> ReadAsync(ISqlTransaction transaction, IReadOnlyCollection<StoredVersion> versions,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transaction);
            ArgumentNullException.ThrowIfNull(versions);

            var batches = versions
                .GroupBy(version => (version.ProjectId, version.IdentityId))
                .SelectMany(sameIdentity => sameIdentity.Select((version, occurrence) => (Version: version, Occurrence: occurrence)))
                .GroupBy(ranked => (ranked.Version.ProjectId, ranked.Version.ClassKind, ranked.Occurrence), ranked => ranked.Version);

            var payloads = new Dictionary<Guid, IData>();

            foreach (var batch in batches)
            {
                Dictionary<Guid, Guid> versionIdByIdentity = batch.ToDictionary(version => version.IdentityId, version => version.VersionId);

                var read = await this.DataDaoProvider.Resolve(batch.Key.ClassKind)
                    .ReadAsync(transaction, batch.Key.ProjectId, versionIdByIdentity.Values, cancellationToken);

                if (read.IsError)
                {
                    return read.Errors;
                }

                foreach (var payload in read.Value)
                {
                    payloads[versionIdByIdentity[payload.Id]] = payload;
                }
            }

            return ErrorOrFactory.From<IReadOnlyDictionary<Guid, IData>>(payloads);
        }
    }
}
