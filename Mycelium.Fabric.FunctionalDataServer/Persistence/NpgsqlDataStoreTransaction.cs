// ------------------------------------------------------------------------------------------------
//  <copyright file="NpgsqlDataStoreTransaction.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;
    using System.Diagnostics.CodeAnalysis;
    using System.Threading;
    using System.Threading.Tasks;

    using Npgsql;

    /// <summary>
    /// The Npgsql implementation of <see cref="IDataStoreTransaction"/>: it owns one connection and the transaction begun on it, and carries the
    /// <see cref="NpgsqlTransaction"/> that the persistence types recover.
    /// </summary>
    [ExcludeFromCodeCoverage]
    internal sealed class NpgsqlDataStoreTransaction : IDataStoreTransaction
    {
        /// <summary>
        /// The statement that defers every deferrable constraint of the transaction.
        /// </summary>
        private const string DeferConstraintsSql = "SET CONSTRAINTS ALL DEFERRED";

        /// <summary>
        /// Initializes a new instance of the <see cref="NpgsqlDataStoreTransaction"/> class.
        /// </summary>
        /// <param name="connection">The open connection, which this instance owns and disposes.</param>
        /// <param name="transaction">The transaction begun on <paramref name="connection"/>, which this instance owns and disposes.</param>
        /// <exception cref="ArgumentNullException"><paramref name="connection"/> or <paramref name="transaction"/> is null.</exception>
        public NpgsqlDataStoreTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            this.Connection = connection ?? throw new ArgumentNullException(nameof(connection));
            this.Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        }

        /// <summary>
        /// Gets the Npgsql transaction that the persistence types run their statements in.
        /// </summary>
        public NpgsqlTransaction Transaction { get; }

        /// <summary>
        /// Gets the connection the transaction runs on.
        /// </summary>
        private NpgsqlConnection Connection { get; }

        /// <summary>
        /// Recovers the Npgsql transaction that an <see cref="IDataStoreTransaction"/> carries.
        /// </summary>
        /// <param name="transaction">The transaction a caller supplied.</param>
        /// <returns>The <see cref="NpgsqlTransaction"/> it carries.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a <see cref="NpgsqlDataStoreTransaction"/>.</exception>
        public static NpgsqlTransaction Recover(IDataStoreTransaction transaction)
        {
            ArgumentNullException.ThrowIfNull(transaction);

            return transaction is NpgsqlDataStoreTransaction npgsqlTransaction
                ? npgsqlTransaction.Transaction
                : throw new ArgumentException("The transaction is not the Npgsql transaction of the Functional Data server.", nameof(transaction));
        }

        /// <summary>
        /// Commits every write of the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is committed.</returns>
        /// <exception cref="NpgsqlException">The database rejects or fails the commit.</exception>
        public Task CommitAsync(CancellationToken cancellationToken)
        {
            return this.Transaction.CommitAsync(cancellationToken);
        }

        /// <summary>
        /// Rolls back every write of the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is rolled back.</returns>
        /// <exception cref="NpgsqlException">The database fails the rollback.</exception>
        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            return this.Transaction.RollbackAsync(cancellationToken);
        }

        /// <summary>
        /// Defers the deferrable constraints of the transaction, so that they are checked at commit.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the constraints are deferred.</returns>
        /// <exception cref="NpgsqlException">The database rejects or fails the statement.</exception>
        public async Task DeferConstraintsAsync(CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(DeferConstraintsSql, this.Connection, this.Transaction);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>
        /// Disposes the transaction, which rolls back when it has not been committed, and then its connection.
        /// </summary>
        /// <returns>A task that completes when both are disposed.</returns>
        public async ValueTask DisposeAsync()
        {
            try
            {
                await this.Transaction.DisposeAsync();
            }
            finally
            {
                await this.Connection.DisposeAsync();
            }
        }
    }
}
