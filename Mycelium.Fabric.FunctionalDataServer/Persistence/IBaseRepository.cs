// ------------------------------------------------------------------------------------------------
//  <copyright file="IBaseRepository.cs" company="Starion Group S.A.">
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

    /// <summary>
    /// The non-generic base of the type repositories: it identifies them as one family for registration and reads the stored objects of an
    /// abstract class as <see cref="IThing"/>, whatever their concrete classes.
    /// </summary>
    public interface IBaseRepository
    {
        /// <summary>
        /// Gets the class kinds of the concrete subclasses of the abstract class of this repository, whose objects it reads.
        /// </summary>
        IReadOnlyCollection<string> ClassKinds { get; }

        /// <summary>
        /// Reads the stored objects of the abstract class of this repository among the specified identifiers.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the queries.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, in no guaranteed order; identifiers with no object of a concrete subclass are skipped, and an empty list of
        /// identifiers gives an empty list without a query.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<IReadOnlyList<IThing>> ReadThingsByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);
    }
}
