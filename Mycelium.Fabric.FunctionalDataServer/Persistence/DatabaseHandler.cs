// ------------------------------------------------------------------------------------------------
//  <copyright file="DatabaseHandler.cs" company="Starion Group S.A.">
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

    using ErrorOr;

    using Npgsql;

    /// <summary>
    /// Opens one transaction per unit of work on a connection of the registered data source; operations do not nest, so no transaction is opened
    /// while another is open in the same scope. It is scoped, so that the open transaction belongs to one dependency injection scope.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public sealed class DatabaseHandler : IDatabaseHandler
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DatabaseHandler"/> class.
        /// </summary>
        /// <param name="dataSource">The data source of the Functional Data database, from which each scope opens one connection.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is null.</exception>
        public DatabaseHandler(NpgsqlDataSource dataSource)
        {
            this.DataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
        }

        /// <summary>
        /// Gets the data source of the Functional Data database.
        /// </summary>
        private NpgsqlDataSource DataSource { get; }

        /// <summary>
        /// Gets or sets the scope of the transaction currently open, or <see langword="null"/> when none is open.
        /// </summary>
        private DatabaseTransactionScope ActiveScope { get; set; }

        /// <summary>
        /// Opens a transaction and returns its scope. A <see cref="TransactionMode.ReadOnly"/> scope makes its database transaction read-only before
        /// it is returned, so that the database refuses every write issued in it.
        /// </summary>
        /// <param name="mode">The <see cref="TransactionMode"/> of the work to run.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The <see cref="ITransactionScope"/> of the new transaction.</returns>
        /// <exception cref="InvalidOperationException">A transaction is already open in the current scope.</exception>
        /// <exception cref="NpgsqlException">
        /// The connection cannot be opened, the transaction cannot be begun or cannot be made read-only; the transaction and its connection are
        /// disposed.
        /// </exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<ITransactionScope> BeginTransactionAsync(TransactionMode mode, CancellationToken cancellationToken)
        {
            if (this.ActiveScope != null)
            {
                throw new InvalidOperationException("A transaction is already open in the current scope; operations do not nest.");
            }

            var connection = await this.DataSource.OpenConnectionAsync(cancellationToken);
            NpgsqlDataStoreTransaction dataStoreTransaction;

            try
            {
                var transaction = await connection.BeginTransactionAsync(cancellationToken);

                dataStoreTransaction = new NpgsqlDataStoreTransaction(connection, transaction);
            }
            catch
            {
                await connection.DisposeAsync();

                throw;
            }

            if (mode == TransactionMode.ReadOnly)
            {
                try
                {
                    await dataStoreTransaction.SetReadOnlyAsync(cancellationToken);
                }
                catch
                {
                    // Disposes the transaction and then its connection.
                    await dataStoreTransaction.DisposeAsync();

                    throw;
                }
            }

            this.ActiveScope = new DatabaseTransactionScope(this, dataStoreTransaction, mode);

            return this.ActiveScope;
        }

        /// <summary>
        /// Releases the handler for the next transaction once the scope is disposed.
        /// </summary>
        /// <param name="scope">The scope being disposed.</param>
        private void Release(DatabaseTransactionScope scope)
        {
            if (ReferenceEquals(this.ActiveScope, scope))
            {
                this.ActiveScope = null;
            }
        }

        /// <summary>
        /// The scope of the operation that opened the transaction: it commits, rolls back and disposes it.
        /// </summary>
        private sealed class DatabaseTransactionScope : ITransactionScope
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="DatabaseTransactionScope"/> class.
            /// </summary>
            /// <param name="handler">The handler that opened the transaction and is released when this scope is disposed.</param>
            /// <param name="transaction">The open transaction.</param>
            /// <param name="mode">The <see cref="TransactionMode"/> the transaction was opened with.</param>
            public DatabaseTransactionScope(DatabaseHandler handler, IDataStoreTransaction transaction, TransactionMode mode)
            {
                this.Handler = handler;
                this.Transaction = transaction;
                this.Mode = mode;
            }

            /// <summary>
            /// Gets the <see cref="TransactionMode"/> the transaction was opened with.
            /// </summary>
            public TransactionMode Mode { get; }

            /// <summary>
            /// Gets the open transaction.
            /// </summary>
            public IDataStoreTransaction Transaction { get; }

            /// <summary>
            /// Gets the handler that opened the transaction.
            /// </summary>
            private DatabaseHandler Handler { get; }

            /// <summary>
            /// Gets or sets a value indicating whether the transaction has been committed or rolled back.
            /// </summary>
            private bool IsCompleted { get; set; }

            /// <summary>
            /// Commits the transaction.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>
            /// <see cref="Success"/> when the transaction is committed; or the <see cref="DataStoreErrors"/> error, naming the violated constraint,
            /// when the database rejects the commit, in which case the database has rolled the transaction back.
            /// </returns>
            public async Task<ErrorOr<Success>> CommitAsync(CancellationToken cancellationToken)
            {
                // A commit settles the transaction whether it succeeds or fails, so no rollback follows a rejected commit.
                this.IsCompleted = true;

                return await this.Transaction.CommitAsync(cancellationToken);
            }

            /// <summary>
            /// Rolls the transaction back, unless it has already been committed or rolled back.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>A task that completes when the transaction is rolled back.</returns>
            public async Task RollbackAsync(CancellationToken cancellationToken)
            {
                if (this.IsCompleted)
                {
                    return;
                }

                this.IsCompleted = true;

                await this.Transaction.RollbackAsync(cancellationToken);
            }

            /// <summary>
            /// Disposes the transaction and its connection, and releases the handler for the next transaction.
            /// </summary>
            /// <returns>A task that completes when the transaction is disposed.</returns>
            public async ValueTask DisposeAsync()
            {
                try
                {
                    await this.Transaction.DisposeAsync();
                }
                finally
                {
                    this.Handler.Release(this);
                }
            }
        }
    }
}
