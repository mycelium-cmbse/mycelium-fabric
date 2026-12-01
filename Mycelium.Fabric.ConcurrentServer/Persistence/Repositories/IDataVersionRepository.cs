// ------------------------------------------------------------------------------------------------
//  <copyright file="IDataVersionRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Repositories
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Extends the persistence contract of the <see cref="DataVersion"/> records with the write of a whole change.
    /// </summary>
    public partial interface IDataVersionRepository
    {
        /// <summary>
        /// Writes the versions of a change, with the identities the store does not hold yet.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="records">The versions, each with its identifier, identity and commit; one without payload is a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, or the errors that prevented it.</returns>
        /// <remarks>
        /// Every identity is created before any version is written, so the data of one change can reference each other whatever their order.
        /// </remarks>
        Task<ErrorOr<Success>> CreateChangeAsync(IDataStoreTransaction transaction, IReadOnlyList<DataVersion> records, CancellationToken cancellationToken);
    }
}
