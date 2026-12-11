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
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    /// <summary>
    /// The part an operation takes in a transaction: it either owns the transaction it opened, or joined the one already open in its scope.
    /// </summary>
    public interface ITransactionScope : IAsyncDisposable
    {
        /// <summary>
        /// Gets a value indicating whether this scope opened the transaction, and therefore commits and disposes it.
        /// </summary>
        bool IsOwner { get; }

        /// <summary>
        /// Gets the <see cref="TransactionMode"/> the transaction was opened with.
        /// </summary>
        TransactionMode Mode { get; }

        /// <summary>
        /// Gets the open transaction.
        /// </summary>
        IDataStoreTransaction Transaction { get; }

        /// <summary>
        /// Commits the transaction when this scope owns it; does nothing in a joined scope.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Success"/> when the owned transaction is committed, and always in a joined scope; or the <see cref="DataStoreErrors"/> error,
        /// naming the violated constraint, when the database rejects the commit, in which case the database has rolled the transaction back.
        /// </returns>
        /// <exception cref="InvalidOperationException">An operation that joined the transaction rolled it back; the transaction is rolled back.</exception>
        Task<ErrorOr<Success>> CommitAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Rolls the transaction back when this scope owns it; a joined scope marks the owning scope, whose commit then rolls back.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the rollback is settled.</returns>
        Task RollbackAsync(CancellationToken cancellationToken);
    }
}
