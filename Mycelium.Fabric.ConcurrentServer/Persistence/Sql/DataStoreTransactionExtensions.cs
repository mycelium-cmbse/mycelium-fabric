// ------------------------------------------------------------------------------------------------
//  <copyright file="DataStoreTransactionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Sql
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    /// <summary>
    /// Narrows the store-agnostic transaction of a request to the <see cref="ISqlTransaction"/> the SQL repositories run their statements in.
    /// </summary>
    public static class DataStoreTransactionExtensions
    {
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> an operation takes part in.</param>
        extension(IDataStoreTransaction transaction)
        {
            /// <summary>
            /// Narrows the transaction to the <see cref="ISqlTransaction"/> the statements run in.
            /// </summary>
            /// <returns>The <see cref="ISqlTransaction"/>.</returns>
            /// <exception cref="ArgumentNullException">The transaction is <c>null</c>.</exception>
            /// <exception cref="ArgumentException">The transaction is not an <see cref="ISqlTransaction"/>.</exception>
            public ISqlTransaction AsSqlTransaction()
            {
                ArgumentNullException.ThrowIfNull(transaction);

                return transaction as ISqlTransaction
                       ?? throw new ArgumentException($"A {transaction.GetType().Name} is not the {nameof(ISqlTransaction)} the SQL repositories run in.", nameof(transaction));
            }
        }
    }
}
