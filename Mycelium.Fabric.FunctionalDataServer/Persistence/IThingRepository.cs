// ------------------------------------------------------------------------------------------------
//  <copyright file="IThingRepository.cs" company="Starion Group S.A.">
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

    using Mycelium.SDK.DTO;

    using Npgsql;

    /// <summary>
    /// Reads stored objects of any concrete class from their identifiers, inside the caller's transaction, without the caller naming their class.
    /// </summary>
    public interface IThingRepository
    {
        /// <summary>
        /// Reads the stored object that has the specified identifier, whatever its concrete class.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the queries.</param>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or <see langword="null"/> when no object has <paramref name="id"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The stored class kind of the object is handled by no data access object, or <paramref name="transaction"/> is not the Npgsql transaction of the
        /// Functional Data server.
        /// </exception>
        /// <exception cref="NpgsqlException">The database rejects or fails a query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IThing> ReadByIdAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the stored objects that have the specified identifiers, whatever their concrete classes.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the queries.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, each once and in no guaranteed order; identifiers with no object are skipped, and an empty list of identifiers
        /// gives an empty list.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails a query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<IThing>> ReadByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the identifier and class kind of every stored object among the specified identifiers.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="ids">The identifiers of the objects.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// One row per stored object found, in no guaranteed order; identifiers with no object are skipped, and an empty list of identifiers gives an
        /// empty list without a query.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<(Guid Id, string ClassKind)>> ReadClassKindsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the stored objects of the class that a class kind names, and of its subclasses, among the specified identifiers.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the queries.</param>
        /// <param name="classKind">The class kind: the modeled name of a class, abstract or concrete.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, in no guaranteed order; identifiers with no such object are skipped, and an empty list of identifiers gives an
        /// empty list without a call.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="classKind"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// No data access object handles <paramref name="classKind"/>, or <paramref name="transaction"/> is not the Npgsql transaction of the Functional
        /// Data server.
        /// </exception>
        /// <exception cref="NpgsqlException">The database rejects or fails a query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<IThing>> ReadByTypeAsync(IDataStoreTransaction transaction, string classKind, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

        /// <summary>
        /// Gives the class kinds whose objects the class that a class kind names can hold, without a query and without resolving a repository: those
        /// of the concrete classes of the subtree of a class that has subclasses, an abstract class or a concrete parent, as the generated
        /// repository provider holds them, or the class kind itself.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a class, abstract or concrete.</param>
        /// <returns>
        /// The class kinds of the concrete classes of the subtree when the class has subclasses; otherwise <paramref name="classKind"/> alone.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        IReadOnlyCollection<string> QueryConcreteClassKinds(string classKind);
    }
}
