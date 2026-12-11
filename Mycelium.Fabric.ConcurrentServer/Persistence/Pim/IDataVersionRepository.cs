// ------------------------------------------------------------------------------------------------
//  <copyright file="IDataVersionRepository.cs" company="Starion Group S.A.">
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
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.Common;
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

        /// <summary>
        /// Creates the identities of the given data that the store does not hold yet, verifying the others belong to the project and have their kind.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the data belongs to.</param>
        /// <param name="payloads">The data.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, or the errors that prevented it.</returns>
        /// <remarks>
        /// A change creates them before writing the head graph, which keeps only the references to data identities of the project.
        /// </remarks>
        Task<ErrorOr<Success>> CreateIdentitiesAsync(IDataStoreTransaction transaction, Guid projectId, IReadOnlyList<IData> payloads, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the versions of a project with the given identifiers, with their payloads.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versionIds">The identifiers of the versions.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions found, none for an identifier the project has no version of, or the errors that prevented reading them.</returns>
        Task<ErrorOr<IReadOnlyList<DataVersion>>> ReadByIdsAsync(IDataStoreTransaction transaction, Guid projectId, IReadOnlyCollection<Guid> versionIds,
            CancellationToken cancellationToken);
    }
}
