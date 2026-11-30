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

    using Npgsql;

    /// <summary>
    /// Opens the transaction of one unit of work on its own connection from the <see cref="NpgsqlDataSource"/>, and lets the operations called
    /// while it is open join it. Registered as scoped, so that each scope has its own transaction.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public sealed class DatabaseHandler : IDatabaseHandler
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DatabaseHandler"/> class.
        /// </summary>
        /// <param name="dataSource">The data source the connection of each owning transaction is opened from.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is null.</exception>
        public DatabaseHandler(NpgsqlDataSource dataSource)
        {
            this.DataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
        }

        /// <summary>
        /// Gets the data source the connection of each owning transaction is opened from.
        /// </summary>
        private NpgsqlDataSource DataSource { get; }

        /// <summary>
        /// Gets or sets the owning scope of the open transaction, or <see langword="null"/> when none is open.
        /// </summary>
        private OwningTransactionScope ActiveScope { get; set; }

        /// <summary>
        /// Opens a transaction and returns its owning scope, or, when a transaction is already open in the same scope, returns a joined scope over it.
        /// </summary>
        /// <param name="mode">The access the operation needs.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The owning or joined transaction scope, to be disposed when the operation ends.</returns>
        /// <exception cref="InvalidOperationException">
        /// <paramref name="mode"/> is <see cref="TransactionMode.ReadWrite"/> and the open transaction is <see cref="TransactionMode.ReadOnly"/>.
        /// </exception>
        /// <exception cref="NpgsqlException">The database cannot be reached or rejects the transaction.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<ITransactionScope> BeginTransactionAsync(TransactionMode mode, CancellationToken cancellationToken)
        {
            if (this.ActiveScope != null)
            {
                return this.ActiveScope.Mode == TransactionMode.ReadOnly && mode == TransactionMode.ReadWrite
                    ? throw new InvalidOperationException("A write cannot take part in the read-only transaction of the current unit of work.")
                    : new JoinedTransactionScope(this.ActiveScope);
            }

            var transaction = await NpgsqlDataStoreTransaction.BeginAsync(this.DataSource, cancellationToken);

            this.ActiveScope = new OwningTransactionScope(this, transaction, mode);

            return this.ActiveScope;
        }

        /// <summary>
        /// Forgets the owning scope of the open transaction once it is disposed, so that the next operation opens a new transaction.
        /// </summary>
        /// <param name="scope">The disposed owning scope.</param>
        private void Release(OwningTransactionScope scope)
        {
            if (ReferenceEquals(this.ActiveScope, scope))
            {
                this.ActiveScope = null;
            }
        }

        /// <summary>
        /// The scope that opened the transaction: it commits or rolls it back, and disposes it with its connection.
        /// </summary>
        private sealed class OwningTransactionScope : ITransactionScope
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="OwningTransactionScope"/> class.
            /// </summary>
            /// <param name="handler">The handler that opened the transaction and is released when the scope is disposed.</param>
            /// <param name="transaction">The opened transaction.</param>
            /// <param name="mode">The access mode the transaction was opened with.</param>
            public OwningTransactionScope(DatabaseHandler handler, IDataStoreTransaction transaction, TransactionMode mode)
            {
                this.Handler = handler;
                this.Transaction = transaction;
                this.Mode = mode;
            }

            /// <summary>
            /// Gets a value indicating whether this scope owns the transaction; always <see langword="true"/>.
            /// </summary>
            public bool IsOwner => true;

            /// <summary>
            /// Gets the access mode the transaction was opened with.
            /// </summary>
            public TransactionMode Mode { get; }

            /// <summary>
            /// Gets the opened transaction.
            /// </summary>
            public IDataStoreTransaction Transaction { get; }

            /// <summary>
            /// Gets or sets a value indicating whether a joined scope has rolled back, so that the transaction must not be committed.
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
            /// Commits the transaction, or rolls it back when a joined scope has rolled back.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>A task that completes when the transaction is committed.</returns>
            /// <exception cref="InvalidOperationException">A joined scope has rolled back, so the transaction was rolled back instead.</exception>
            /// <exception cref="NpgsqlException">The database rejects the commit.</exception>
            /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
            public async Task CommitAsync(CancellationToken cancellationToken)
            {
                if (this.IsDoomed)
                {
                    await this.RollbackAsync(cancellationToken);

                    throw new InvalidOperationException("The transaction was rolled back because an operation that took part in it failed.");
                }

                this.IsCompleted = true;

                await this.Transaction.CommitAsync(cancellationToken);
            }

            /// <summary>
            /// Rolls the transaction back, unless it has already been committed or rolled back.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>A task that completes when the transaction is rolled back.</returns>
            /// <exception cref="NpgsqlException">The database fails the rollback.</exception>
            /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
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
            /// Disposes the transaction, which rolls it back when it has not been committed, and its connection, then releases the handler.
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
        /// A scope that joined the open transaction: it never commits, and its rollback makes the owning scope roll back.
        /// </summary>
        private sealed class JoinedTransactionScope : ITransactionScope
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="JoinedTransactionScope"/> class.
            /// </summary>
            /// <param name="owner">The owning scope of the joined transaction.</param>
            public JoinedTransactionScope(OwningTransactionScope owner)
            {
                this.Owner = owner;
            }

            /// <summary>
            /// Gets a value indicating whether this scope owns the transaction; always <see langword="false"/>.
            /// </summary>
            public bool IsOwner => false;

            /// <summary>
            /// Gets the access mode the joined transaction was opened with.
            /// </summary>
            public TransactionMode Mode => this.Owner.Mode;

            /// <summary>
            /// Gets the joined transaction.
            /// </summary>
            public IDataStoreTransaction Transaction => this.Owner.Transaction;

            /// <summary>
            /// Gets the owning scope of the joined transaction.
            /// </summary>
            private OwningTransactionScope Owner { get; }

            /// <summary>
            /// Commits nothing: the owning scope commits the transaction.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>A completed task.</returns>
            public Task CommitAsync(CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            /// <summary>
            /// Marks the owning scope so that it rolls the transaction back instead of committing it.
            /// </summary>
            /// <param name="cancellationToken">The token canceling the operation.</param>
            /// <returns>A completed task.</returns>
            public Task RollbackAsync(CancellationToken cancellationToken)
            {
                this.Owner.IsDoomed = true;

                return Task.CompletedTask;
            }

            /// <summary>
            /// Disposes nothing: the owning scope disposes the transaction.
            /// </summary>
            /// <returns>A completed task.</returns>
            public ValueTask DisposeAsync()
            {
                return ValueTask.CompletedTask;
            }
        }
    }
}
