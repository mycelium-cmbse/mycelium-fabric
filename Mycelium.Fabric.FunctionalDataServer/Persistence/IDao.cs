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
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;

    using Npgsql;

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
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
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
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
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
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<TDto>> ReadByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

        /// <summary>
        /// Queries whether the exact concrete class has an index with the specified name, compared ordinally; no statement is run. An index is a
        /// property marked as an index in the model.
        /// </summary>
        /// <param name="indexName">The modeled name of the index property.</param>
        /// <returns><see langword="true"/> when the class has an index named <paramref name="indexName"/>; otherwise <see langword="false"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="indexName"/> is null.</exception>
        bool HasIndex(string indexName);

        /// <summary>
        /// Reads the stored objects of the exact concrete class whose index has the specified stored text value, ordered by identifier. An index
        /// is a property marked as an index in the model.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="indexName">The modeled name of the index property.</param>
        /// <param name="value">The searched value, compared with the stored text without conversion.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored objects found, or an empty list when none matches.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="indexName"/> or <paramref name="value"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The class has no index named <paramref name="indexName"/>, which a caller rules out through <see cref="HasIndex"/>, or
        /// <paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.
        /// </exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<TDto>> ReadByIndexAsync(IDataStoreTransaction transaction, string indexName, string value, CancellationToken cancellationToken);

        /// <summary>
        /// Stores a new object: its JSON document, one row per class of its inheritance chain and its link-table rows. The database assigns the
        /// managed times; the managed user references are stored as the DTO carries them.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The object to store, identified by its application-supplied <see cref="IThing.Id"/>; it receives the assigned times.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <paramref name="dto"/>, with the managed date and time values the database assigned applied to it, nothing being read back; or the
        /// <see cref="DataStoreErrors"/> error, naming the class kind and the identifier, of a statement the database refuses, after which the
        /// transaction accepts no further statement.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database fails a statement in a way that maps to no data-store error.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<TDto>> CreateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken);

        /// <summary>
        /// Writes the JSON document of a stored object and only the scalar reference columns and link-table rows that differ from
        /// <paramref name="dto"/>; the database assigns the update time, and the creation-only values keep their stored values.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The new state of the object, identified by its <see cref="IThing.Id"/>; it receives the stored times.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <paramref name="dto"/>, with the managed date and time values the update stored applied to it, nothing being read back; the
        /// <see cref="DataStoreErrors.NotFound"/> error when no object of the class has the identifier, in which case nothing is written; or the
        /// <see cref="DataStoreErrors"/> error, naming the class kind and the identifier, of a statement the database refuses, after which the
        /// transaction accepts no further statement.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database fails a statement in a way that maps to no data-store error.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<TDto>> UpdateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes a stored object; the database removes its inheritance rows, link rows and contained objects.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statement.</param>
        /// <param name="id">The identifier of the object to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see langword="true"/> when the object was deleted; <see langword="false"/> when no object of the class has <paramref name="id"/>; or the
        /// <see cref="DataStoreErrors"/> error, naming the class kind and the identifier, of a delete the database refuses, after which the
        /// transaction accepts no further statement.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database fails the statement in a way that maps to no data-store error.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<bool>> DeleteAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken);

        /// <summary>
        /// Replaces, in each specified object, every collection stored through its opposite reference with the list the data store holds, read
        /// in one query for all of them. Such a collection is never written from its own side, so the list an object carries can differ from the
        /// stored one.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="dtos">The objects that receive the stored collections, identified by their <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// A task that completes when every object holds the stored collections; no query runs for an empty list or for a class without a
        /// collection stored through its opposite.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dtos"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task ApplyOppositeCollectionsAsync(IDataStoreTransaction transaction, IReadOnlyList<TDto> dtos, CancellationToken cancellationToken);
    }
}
