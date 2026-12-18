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
    /// The transaction of one operation, which the operation commits or rolls back and disposes.
    /// </summary>
    public interface ITransactionScope : IAsyncDisposable
    {
        /// <summary>
        /// Gets the <see cref="TransactionMode"/> the transaction was opened with.
        /// </summary>
        TransactionMode Mode { get; }

        /// <summary>
        /// Gets the open transaction.
        /// </summary>
        IDataStoreTransaction Transaction { get; }

        /// <summary>
        /// Commits the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Success"/> when the transaction is committed; or the <see cref="DataStoreErrors"/> error, naming the violated constraint, when
        /// the database rejects the commit, in which case the database has rolled the transaction back.
        /// </returns>
        Task<ErrorOr<Success>> CommitAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Rolls the transaction back, unless it has already been committed or rolled back.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is rolled back.</returns>
        Task RollbackAsync(CancellationToken cancellationToken);
    }
}
