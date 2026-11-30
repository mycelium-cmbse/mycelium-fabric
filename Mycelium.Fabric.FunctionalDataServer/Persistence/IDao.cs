// ------------------------------------------------------------------------------------------------
//  <copyright file="IDao.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;
    using System.Collections.Generic;
    using System.Data.Common;
    using System.Threading;
    using System.Threading.Tasks;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Stores the objects of one concrete model class in the Functional Data database, inside the caller's transaction.
    /// </summary>
    /// <typeparam name="TDto">The DTO interface of the concrete model class.</typeparam>
    public interface IDao<TDto> : IBaseDao where TDto : class, IThing
    {
        /// <summary>
        /// Reads every stored object of the exact concrete class, ordered by identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored objects, or an empty list when none exists.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="DbException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<TDto>> ReadAllAsync(IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the stored object of the exact concrete class that has the specified identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or <see langword="null"/> when no object of the class has <paramref name="id"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="DbException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<TDto> ReadByIdAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the stored objects of the exact concrete class among the specified identifiers.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, in no guaranteed order; identifiers with no object of the class are skipped, and an empty list of identifiers
        /// gives an empty list.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="DbException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<TDto>> ReadByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the stored objects of the exact concrete class whose «index» property named <paramref name="indexName"/> has the stored text
        /// <paramref name="value"/>, compared without conversion and ordered by identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="indexName">The modeled name of the «index» property searched.</param>
        /// <param name="value">The stored text form of the searched value.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The matching objects, or an empty list when none matches.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="indexName"/> or <paramref name="value"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="transaction"/> is not a transaction opened by the Functional Data database handler, or the class has no index named
        /// <paramref name="indexName"/>.
        /// </exception>
        /// <exception cref="DbException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<TDto>> ReadByIndexAsync(IDataStoreTransaction transaction, string indexName, string value, CancellationToken cancellationToken);

        /// <summary>
        /// Assigns the managed values of a new object, then stores it: its JSON document, one row per class of its inheritance chain and its
        /// link-table rows.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The object to store, identified by its application-supplied <see cref="IThing.Id"/>; it receives the acting user.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, read back in the same transaction with the values the database assigned.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="InvalidOperationException">No acting user is known for the current unit of work.</exception>
        /// <exception cref="DbException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<TDto> CreateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken);

        /// <summary>
        /// Assigns the managed values of a stored object, then writes its JSON document and only the scalar reference columns and link-table rows
        /// that differ from <paramref name="dto"/>; the creation-only values keep their stored values.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The new state of the object, identified by its <see cref="IThing.Id"/>; it receives the acting user.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored object, read back in the same transaction with the values the database assigned; <see langword="null"/> when no object of the
        /// class has the identifier, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="InvalidOperationException">No acting user is known for the current unit of work.</exception>
        /// <exception cref="DbException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<TDto> UpdateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes a stored object; the database removes its inheritance rows, link rows and contained objects.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statement.</param>
        /// <param name="id">The identifier of the object to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see langword="true"/> when the object was deleted; <see langword="false"/> when no object of the class has <paramref name="id"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="DbException">The database rejects or fails the statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<bool> DeleteAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken);
    }
}
