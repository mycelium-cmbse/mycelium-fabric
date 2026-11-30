// ------------------------------------------------------------------------------------------------
//  <copyright file="IDatabaseHandler.cs" company="Starion Group S.A.">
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
    /// Opens the transaction of one unit of work on the Functional Data database, or joins the transaction already open in the same scope.
    /// </summary>
    public interface IDatabaseHandler
    {
        /// <summary>
        /// Opens a transaction and returns its owning scope, or, when a transaction is already open in the same scope, returns a joined scope over it.
        /// </summary>
        /// <param name="mode">The access the operation needs.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The owning or joined transaction scope, to be disposed when the operation ends.</returns>
        /// <exception cref="InvalidOperationException">
        /// <paramref name="mode"/> is <see cref="TransactionMode.ReadWrite"/> and the open transaction is <see cref="TransactionMode.ReadOnly"/>.
        /// </exception>
        /// <exception cref="DbException">The database cannot be reached or rejects the transaction.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ITransactionScope> BeginTransactionAsync(TransactionMode mode, CancellationToken cancellationToken);
    }
}
