// ------------------------------------------------------------------------------------------------
//  <copyright file="ICommitReferenceRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Repositories
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Defines the persistence contract shared by the <see cref="CommitReference"/> records, which a deletion marks rather than removes.
    /// </summary>
    /// <typeparam name="TReference">The type of the commit reference.</typeparam>
    public interface ICommitReferenceRepository<TReference> : IRecordRepository<TReference> where TReference : CommitReference
    {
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
        Task<ErrorOr<TReference>> MarkDeletedAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken);
    }
}
