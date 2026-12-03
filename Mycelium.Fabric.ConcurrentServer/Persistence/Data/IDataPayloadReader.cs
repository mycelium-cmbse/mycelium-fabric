// ------------------------------------------------------------------------------------------------
//  <copyright file="IDataPayloadReader.cs" company="Starion Group S.A.">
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
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using SysML2.NET.Common;

    /// <summary>
    /// Defines the reader of the payloads of stored versions of any kind, each through the <see cref="IDataDao"/> of its kind.
    /// </summary>
    public interface IDataPayloadReader
    {
        /// <summary>
        /// Reads the payloads of stored versions, with one query per kind of data.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="versions">The <see cref="StoredVersion"/>s whose payloads are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The payload of each version that has one, by version identifier, or the errors the store raised.</returns>
        Task<ErrorOr<IReadOnlyDictionary<Guid, IData>>> ReadAsync(ISqlTransaction transaction, IReadOnlyCollection<StoredVersion> versions, CancellationToken cancellationToken);
    }
}
