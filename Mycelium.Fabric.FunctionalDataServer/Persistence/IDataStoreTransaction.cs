// ------------------------------------------------------------------------------------------------
//  <copyright file="IDataStoreTransaction.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;
    using System.Data.Common;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// An open transaction on the Functional Data database, passed to the data access objects without naming the database client. Disposing a
    /// transaction that has not been committed rolls it back.
    /// </summary>
    public interface IDataStoreTransaction : IAsyncDisposable
    {
        /// <summary>
        /// Commits every write of the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is committed.</returns>
        /// <exception cref="DbException">The database rejects the commit, for example when a deferred constraint is violated.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task CommitAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Rolls back every write of the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is rolled back.</returns>
        /// <exception cref="DbException">The database fails the rollback.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task RollbackAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Defers the deferrable constraints of the transaction to its commit, so that a cyclic graph of objects can be written within it.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the constraints are deferred.</returns>
        /// <exception cref="DbException">The database rejects or fails the statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task DeferConstraintsAsync(CancellationToken cancellationToken);
    }
}
