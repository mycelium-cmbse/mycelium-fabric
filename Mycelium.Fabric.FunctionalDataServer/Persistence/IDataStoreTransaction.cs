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
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    /// <summary>
    /// The open transaction of one unit of work on the Functional Data database, as the data access objects, the repositories and the services
    /// receive it. It names no database driver type, so that the service layer never names one.
    /// </summary>
    public interface IDataStoreTransaction : IAsyncDisposable
    {
        /// <summary>
        /// Commits every write of the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Success"/> when the transaction is committed; or the <see cref="DataStoreErrors"/> error, naming the violated constraint, when
        /// the database rejects the commit, as a deferred constraint does, in which case the database has rolled the transaction back.
        /// </returns>
        Task<ErrorOr<Success>> CommitAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Rolls back every write of the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is rolled back.</returns>
        Task RollbackAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Defers the deferrable constraints of the transaction, so that they are checked at commit and a cyclic graph can be written.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the constraints are deferred.</returns>
        Task DeferConstraintsAsync(CancellationToken cancellationToken);
    }
}
