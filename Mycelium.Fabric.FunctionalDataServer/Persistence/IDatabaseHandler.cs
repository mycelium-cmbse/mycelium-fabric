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
    /// Opens the transaction of a unit of work; operations do not nest, so no transaction is opened while another is open in the same dependency
    /// injection scope.
    /// </summary>
    public interface IDatabaseHandler
    {
        /// <summary>
        /// Opens a transaction and returns its scope.
        /// </summary>
        /// <param name="mode">The <see cref="TransactionMode"/> of the work to run.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The <see cref="ITransactionScope"/> of the new transaction.</returns>
        /// <exception cref="InvalidOperationException">A transaction is already open in the same dependency injection scope.</exception>
        Task<ITransactionScope> BeginTransactionAsync(TransactionMode mode, CancellationToken cancellationToken);
    }
}
