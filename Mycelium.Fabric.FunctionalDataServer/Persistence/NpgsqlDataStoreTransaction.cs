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
    /// The Npgsql implementation of <see cref="IDataStoreTransaction"/>: it owns one connection and the transaction open on it, and carries that
    /// <see cref="NpgsqlTransaction"/> to the data access objects and <see cref="ThingRepository"/>, which recover it.
    /// </summary>
    [ExcludeFromCodeCoverage]
    internal sealed class NpgsqlDataStoreTransaction : IDataStoreTransaction
    {
        /// <summary>
        /// The statement that defers the deferrable constraints of the transaction to its commit.
        /// </summary>
        private const string DeferConstraintsSql = "SET CONSTRAINTS ALL DEFERRED;";

        /// <summary>
        /// Initializes a new instance of the <see cref="NpgsqlDataStoreTransaction"/> class, which takes ownership of the connection and its
        /// transaction.
        /// </summary>
        /// <param name="connection">The open connection, disposed with this instance.</param>
        /// <param name="transaction">The transaction open on <paramref name="connection"/>, disposed with this instance.</param>
        private NpgsqlDataStoreTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            this.Connection = connection;
            this.Transaction = transaction;
        }

        /// <summary>
        /// Gets the transaction open on <see cref="Connection"/>, on which the data access objects run their statements.
        /// </summary>
        internal NpgsqlTransaction Transaction { get; }

        /// <summary>
        /// Gets the open connection the transaction runs on.
        /// </summary>
        private NpgsqlConnection Connection { get; }

        /// <summary>
        /// Opens a connection from the data source and begins a transaction on it.
        /// </summary>
        /// <param name="dataSource">The data source the connection is opened from.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The transaction, which owns the connection.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is null.</exception>
        /// <exception cref="NpgsqlException">The database cannot be reached or rejects the transaction.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        /// <remarks>The connection is disposed when the transaction cannot be begun.</remarks>
        internal static async Task<NpgsqlDataStoreTransaction> BeginAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(dataSource);

            var connection = await dataSource.OpenConnectionAsync(cancellationToken);

            try
            {
                var transaction = await connection.BeginTransactionAsync(cancellationToken);

                return new NpgsqlDataStoreTransaction(connection, transaction);
            }
            catch
            {
                await connection.DisposeAsync();

                throw;
            }
        }

        /// <summary>
        /// Recovers the <see cref="NpgsqlTransaction"/> that a transaction of the Functional Data database handler carries.
        /// </summary>
        /// <param name="transaction">The transaction passed to a data access object or to <see cref="ThingRepository"/>.</param>
        /// <returns>The <see cref="NpgsqlTransaction"/> on which the statements run.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="transaction"/> is not a <see cref="NpgsqlDataStoreTransaction"/>, so it was not opened by the Functional Data database
        /// handler.
        /// </exception>
        internal static NpgsqlTransaction Recover(IDataStoreTransaction transaction)
        {
            ArgumentNullException.ThrowIfNull(transaction);

            return transaction is NpgsqlDataStoreTransaction npgsqlDataStoreTransaction
                ? npgsqlDataStoreTransaction.Transaction
                : throw new ArgumentException($"The transaction {transaction.GetType().Name} was not opened by the Functional Data database handler.",
                    nameof(transaction));
        }

        /// <summary>
        /// Commits every write of the transaction.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the transaction is committed.</returns>
        /// <exception cref="NpgsqlException">The database rejects the commit, for example when a deferred constraint is violated.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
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
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            return this.Transaction.RollbackAsync(cancellationToken);
        }

        /// <summary>
        /// Defers the deferrable constraints of the transaction to its commit by running <c>SET CONSTRAINTS ALL DEFERRED</c>.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the constraints are deferred.</returns>
        /// <exception cref="NpgsqlException">The database rejects or fails the statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task DeferConstraintsAsync(CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(DeferConstraintsSql, this.Connection, this.Transaction);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>
        /// Disposes the transaction, which rolls it back when it has not been committed, then closes the connection.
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
