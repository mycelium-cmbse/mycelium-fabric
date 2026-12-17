// ------------------------------------------------------------------------------------------------
//  <copyright file="TypeRepositoryBase.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Holds once the read that every generated type repository shares: it reads the class kinds of the identifiers in one query limited to the
    /// class kinds of its data access objects, then reads the objects only through the data access objects of the classes found. Each generated
    /// type repository supplies the data access objects of the concrete classes of the subtree of its class, which has subclasses: those of its
    /// concrete subclasses, and its own when it is a concrete parent.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public abstract class TypeRepositoryBase : IBaseRepository
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TypeRepositoryBase"/> class.
        /// </summary>
        /// <param name="daos">The data access object of every concrete class of the subtree of the class the repository reads.</param>
        /// <exception cref="ArgumentNullException"><paramref name="daos"/> is null or holds a null data access object.</exception>
        /// <exception cref="ArgumentException">Two data access objects of <paramref name="daos"/> have the same class kind.</exception>
        protected TypeRepositoryBase(params IBaseDao[] daos)
        {
            ArgumentNullException.ThrowIfNull(daos);

            if (Array.Exists(daos, dao => dao == null))
            {
                throw new ArgumentNullException(nameof(daos), "A type repository cannot read through a null data access object.");
            }

            var duplicate = daos.GroupBy(dao => dao.ClassKind, StringComparer.Ordinal).FirstOrDefault(sameClassKind => sameClassKind.Count() > 1);

            if (duplicate != null)
            {
                throw new ArgumentException($"Several data access objects have the class kind '{duplicate.Key}'.", nameof(daos));
            }

            this.DaosByClassKind = daos.ToDictionary(dao => dao.ClassKind, StringComparer.Ordinal);
            this.ClassKinds = [.. this.DaosByClassKind.Keys];
        }

        /// <summary>
        /// Gets the data access object of each concrete class of the subtree, by its class kind compared ordinally.
        /// </summary>
        private Dictionary<string, IBaseDao> DaosByClassKind { get; }

        /// <summary>
        /// Gets the class kinds of the data access objects, to which the class-kind query is limited.
        /// </summary>
        private string[] ClassKinds { get; }

        /// <summary>
        /// Reads the stored objects of the class of this repository, of whatever concrete class of its subtree, among the specified identifiers.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the queries.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, in no guaranteed order; identifiers with no object of a concrete class of the subtree are skipped, and an empty
        /// list of identifiers, or a repository without data access objects, gives an empty list without a query.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<IThing>> ReadThingsByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transaction);
            ArgumentNullException.ThrowIfNull(ids);

            if (ids.Count == 0 || this.ClassKinds.Length == 0)
            {
                return [];
            }

            var classKinds = await ClassKindReader.ReadAsync(transaction, ids, cancellationToken, this.ClassKinds);

            List<IThing> things = [];

            foreach (var classKindGroup in classKinds.GroupBy(row => row.ClassKind, row => row.Id, StringComparer.Ordinal))
            {
                var dao = this.DaosByClassKind[classKindGroup.Key];

                things.AddRange(await dao.ReadThingsByIdsAsync(transaction, [.. classKindGroup], cancellationToken));
            }

            return things;
        }
    }
}
