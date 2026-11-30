// ------------------------------------------------------------------------------------------------
//  <copyright file="ITransactionScope.cs" company="Starion Group S.A.">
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
    /// One operation's part in a transaction: the scope that opened the transaction owns it and commits or rolls it back; a scope that joined an
    /// open transaction never commits, and its rollback makes the owning scope roll back.
    /// </summary>
    public interface ITransactionScope : IAsyncDisposable
    {
        /// <summary>
        /// Gets a value indicating whether this scope opened the transaction and therefore commits it.
        /// </summary>
        bool IsOwner { get; }

        /// <summary>
        /// Gets the access mode the transaction was opened with.
        /// </summary>
        TransactionMode Mode { get; }

        /// <summary>
        /// Gets the transaction passed to the data access objects and to <see cref="IThingRepository"/>.
        /// </summary>
        IDataStoreTransaction Transaction { get; }

        /// <summary>
        /// Commits the transaction when this scope owns it; a joined scope commits nothing.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is committed, or at once for a joined scope.</returns>
        /// <exception cref="InvalidOperationException">
        /// A joined scope has rolled back, so the owning scope rolled the transaction back instead of committing it.
        /// </exception>
        /// <exception cref="DbException">The database rejects the commit, for example when a deferred constraint is violated.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task CommitAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Rolls the transaction back when this scope owns it; a joined scope marks the owning scope so that it rolls back instead of committing.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is rolled back or the owning scope is marked.</returns>
        /// <exception cref="DbException">The database fails the rollback.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task RollbackAsync(CancellationToken cancellationToken);
    }
}
