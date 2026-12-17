// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingRepository.cs" company="Starion Group S.A.">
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
    using System.Diagnostics.CodeAnalysis;
    using System.Threading;
    using System.Threading.Tasks;

    using Mycelium.SDK.DTO;

    using Npgsql;

    /// <summary>
    /// Reads stored objects without the caller naming their concrete class: by identifier, after reading the class kind from the
    /// <c>fabric.thing</c> root table; by several identifiers, through the type repository of <c>Thing</c>; and by declared type, through the
    /// type repository of a class that has subclasses, an abstract class or a concrete parent, or the data access object of a concrete class
    /// without subclasses.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public class ThingRepository : IThingRepository
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ThingRepository"/> class.
        /// </summary>
        /// <param name="daoProvider">The provider of the data access object of each concrete class kind.</param>
        /// <param name="repositoryProvider">The provider of the type repository of each class kind that has subclasses.</param>
        /// <param name="thingTypeRepository">The type repository of <c>Thing</c>, which reads the objects of every concrete class.</param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="daoProvider"/>, <paramref name="repositoryProvider"/> or <paramref name="thingTypeRepository"/> is null.
        /// </exception>
        public ThingRepository(IDaoProvider daoProvider, IRepositoryProvider repositoryProvider, ITypeRepository<IThing> thingTypeRepository)
        {
            this.DaoProvider = daoProvider ?? throw new ArgumentNullException(nameof(daoProvider));
            this.RepositoryProvider = repositoryProvider ?? throw new ArgumentNullException(nameof(repositoryProvider));
            this.ThingTypeRepository = thingTypeRepository ?? throw new ArgumentNullException(nameof(thingTypeRepository));
        }

        /// <summary>
        /// Gets the provider of the data access object of each concrete class kind.
        /// </summary>
        private IDaoProvider DaoProvider { get; }

        /// <summary>
        /// Gets the provider of the type repository of each class kind that has subclasses.
        /// </summary>
        private IRepositoryProvider RepositoryProvider { get; }

        /// <summary>
        /// Gets the type repository of <c>Thing</c>.
        /// </summary>
        private ITypeRepository<IThing> ThingTypeRepository { get; }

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
        public async Task<IThing> ReadByIdAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken)
        {
            var classKinds = await ClassKindReader.ReadAsync(transaction, [id], cancellationToken);

            return classKinds is [var (_, classKind)]
                ? await this.DaoProvider.Resolve(classKind).ReadThingByIdAsync(transaction, id, cancellationToken)
                : null;
        }

        /// <summary>
        /// Reads the stored objects that have the specified identifiers, whatever their concrete classes, through the type repository of
        /// <c>Thing</c>.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the queries.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, each once and in no guaranteed order; identifiers with no object are skipped, and an empty list of identifiers
        /// gives an empty list without a query.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails a query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<IThing>> ReadByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);
            NpgsqlDataStoreTransaction.Recover(transaction);

            if (ids.Count == 0)
            {
                return [];
            }

            return await this.ThingTypeRepository.ReadThingsByIdsAsync(transaction, ids, cancellationToken);
        }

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
        public async Task<IReadOnlyList<(Guid Id, string ClassKind)>> ReadClassKindsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);

            return await ClassKindReader.ReadAsync(transaction, ids, cancellationToken);
        }

        /// <summary>
        /// Reads the stored objects of the class that a class kind names, and of its subclasses, among the specified identifiers: through the type
        /// repository when the class has subclasses, and otherwise through the data access object of the class.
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
        public async Task<IReadOnlyList<IThing>> ReadByTypeAsync(IDataStoreTransaction transaction, string classKind, IReadOnlyList<Guid> ids,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(classKind);
            ArgumentNullException.ThrowIfNull(ids);
            NpgsqlDataStoreTransaction.Recover(transaction);

            if (ids.Count == 0)
            {
                return [];
            }

            return this.RepositoryProvider.TryResolve(classKind, out var repository)
                ? await repository.ReadThingsByIdsAsync(transaction, ids, cancellationToken)
                : await this.DaoProvider.Resolve(classKind).ReadThingsByIdsAsync(transaction, ids, cancellationToken);
        }

        /// <summary>
        /// Gives the class kinds whose objects the class that a class kind names can hold, without a query and without resolving a repository: those
        /// that <see cref="IRepositoryProvider.TryQueryConcreteClassKinds"/> holds when the class has subclasses, and otherwise the class kind
        /// itself.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a class, abstract or concrete.</param>
        /// <returns>
        /// The class kinds of the concrete classes of the subtree when the class has subclasses; otherwise <paramref name="classKind"/> alone.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        public IReadOnlyCollection<string> QueryConcreteClassKinds(string classKind)
        {
            ArgumentNullException.ThrowIfNull(classKind);

            return this.RepositoryProvider.TryQueryConcreteClassKinds(classKind, out var concreteClassKinds) ? concreteClassKinds : [classKind];
        }
    }
}
