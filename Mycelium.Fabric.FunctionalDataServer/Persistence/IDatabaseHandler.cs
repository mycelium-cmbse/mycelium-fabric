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
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Opens the transaction of a unit of work, or joins the one already open in the same dependency injection scope.
    /// </summary>
    public interface IDatabaseHandler
    {
        /// <summary>
        /// Opens a transaction and returns its owning scope, or returns a joined scope over the transaction already open in this scope.
        /// </summary>
        /// <param name="mode">The <see cref="TransactionMode"/> of the work to run.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The owning or joined <see cref="ITransactionScope"/>.</returns>
        /// <exception cref="InvalidOperationException">A write tries to join a read-only transaction.</exception>
        Task<ITransactionScope> BeginTransactionAsync(TransactionMode mode, CancellationToken cancellationToken);
    }
}
