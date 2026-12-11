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
    /// Opens one transaction per unit of work on a connection of the registered data source, and lets the operations called while it is open
    /// join it. It is scoped, so that the open transaction belongs to one dependency injection scope.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public sealed class DatabaseHandler : IDatabaseHandler
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DatabaseHandler"/> class.
        /// </summary>
        /// <param name="dataSource">The data source of the Functional Data database, from which each owning scope opens one connection.</param>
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
        /// Gets or sets the scope that owns the transaction currently open, or <see langword="null"/> when none is open.
        /// </summary>
        private OwningTransactionScope ActiveScope { get; set; }

        /// <summary>
        /// Opens a transaction and returns its owning scope, or returns a joined scope over the transaction already open in this scope. An owning
        /// <see cref="TransactionMode.ReadOnly"/> scope makes its database transaction read-only before it is returned, so that the database refuses
        /// every write issued in it.
        /// </summary>
        /// <param name="mode">The <see cref="TransactionMode"/> of the work to run.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The owning or joined <see cref="ITransactionScope"/>.</returns>
        /// <exception cref="InvalidOperationException">A write tries to join a read-only transaction.</exception>
        /// <exception cref="NpgsqlException">
        /// The connection cannot be opened, the transaction cannot be begun or cannot be made read-only; the transaction and its connection are
        /// disposed.
        /// </exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<ITransactionScope> BeginTransactionAsync(TransactionMode mode, CancellationToken cancellationToken)
        {
            if (this.ActiveScope != null)
            {
                return this.ActiveScope.Mode == TransactionMode.ReadOnly && mode == TransactionMode.ReadWrite
                    ? throw new InvalidOperationException("A write cannot join the read-only transaction that is open in the current scope.")
                    : new JoinedTransactionScope(this.ActiveScope);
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

            this.ActiveScope = new OwningTransactionScope(this, dataStoreTransaction, mode);

            return this.ActiveScope;
        }

        /// <summary>
        /// Releases the handler for the next transaction once the owning scope is disposed.
        /// </summary>
        /// <param name="scope">The owning scope being disposed.</param>
        private void Release(OwningTransactionScope scope)
        {
            if (ReferenceEquals(this.ActiveScope, scope))
            {
                this.ActiveScope = null;
            }
        }

        /// <summary>
        /// The scope of the operation that opened the transaction: it commits, rolls back and disposes it.
        /// </summary>
        private sealed class OwningTransactionScope : ITransactionScope
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="OwningTransactionScope"/> class.
            /// </summary>
            /// <param name="handler">The handler that opened the transaction and is released when this scope is disposed.</param>
            /// <param name="transaction">The open transaction.</param>
            /// <param name="mode">The <see cref="TransactionMode"/> the transaction was opened with.</param>
            public OwningTransactionScope(DatabaseHandler handler, IDataStoreTransaction transaction, TransactionMode mode)
            {
                this.Handler = handler;
                this.Transaction = transaction;
                this.Mode = mode;
            }

            /// <summary>
            /// Gets a value indicating whether this scope opened the transaction; always <see langword="true"/>.
            /// </summary>
            public bool IsOwner => true;

            /// <summary>
            /// Gets the <see cref="TransactionMode"/> the transaction was opened with.
            /// </summary>
            public TransactionMode Mode { get; }

            /// <summary>
            /// Gets the open transaction.
            /// </summary>
            public IDataStoreTransaction Transaction { get; }

            /// <summary>
            /// Gets or sets a value indicating whether an operation that joined the transaction rolled it back.
            /// </summary>
            public bool IsDoomed { get; set; }

            /// <summary>
            /// Gets the handler that opened the transaction.
            /// </summary>
            private DatabaseHandler Handler { get; }

            /// <summary>
            /// Gets or sets a value indicating whether the transaction has been committed or rolled back.
            /// </summary>
            private bool IsCompleted { get; set; }

            /// <summary>
            /// Commits the transaction, or rolls it back when an operation that joined it rolled it back.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>
            /// <see cref="Success"/> when the transaction is committed; or the <see cref="DataStoreErrors"/> error, naming the violated constraint,
            /// when the database rejects the commit, in which case the database has rolled the transaction back.
            /// </returns>
            /// <exception cref="InvalidOperationException">An operation that joined the transaction rolled it back; the transaction is rolled back.</exception>
            public async Task<ErrorOr<Success>> CommitAsync(CancellationToken cancellationToken)
            {
                if (this.IsDoomed)
                {
                    await this.RollbackAsync(cancellationToken);

                    throw new InvalidOperationException("The transaction was rolled back because an operation that took part in it failed.");
                }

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

        /// <summary>
        /// The scope of an operation called while a transaction is open: it takes part in that transaction without committing or disposing it.
        /// </summary>
        private sealed class JoinedTransactionScope : ITransactionScope
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="JoinedTransactionScope"/> class.
            /// </summary>
            /// <param name="owner">The scope that owns the transaction.</param>
            public JoinedTransactionScope(OwningTransactionScope owner)
            {
                this.Owner = owner;
            }

            /// <summary>
            /// Gets a value indicating whether this scope opened the transaction; always <see langword="false"/>.
            /// </summary>
            public bool IsOwner => false;

            /// <summary>
            /// Gets the <see cref="TransactionMode"/> the transaction was opened with.
            /// </summary>
            public TransactionMode Mode => this.Owner.Mode;

            /// <summary>
            /// Gets the open transaction.
            /// </summary>
            public IDataStoreTransaction Transaction => this.Owner.Transaction;

            /// <summary>
            /// Gets the scope that owns the transaction.
            /// </summary>
            private OwningTransactionScope Owner { get; }

            /// <summary>
            /// Does nothing: the owning scope commits the transaction.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>A completed task whose result is <see cref="Success"/>.</returns>
            public Task<ErrorOr<Success>> CommitAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult<ErrorOr<Success>>(Result.Success);
            }

            /// <summary>
            /// Marks the owning scope, so that its commit rolls the transaction back.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>A completed task.</returns>
            public Task RollbackAsync(CancellationToken cancellationToken)
            {
                this.Owner.IsDoomed = true;

                return Task.CompletedTask;
            }

            /// <summary>
            /// Does nothing: the owning scope disposes the transaction.
            /// </summary>
            /// <returns>A completed task.</returns>
            public ValueTask DisposeAsync()
            {
                return ValueTask.CompletedTask;
            }
        }
    }
}
