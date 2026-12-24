// ------------------------------------------------------------------------------------------------
//  <copyright file="IContainmentChainValidator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Validates, for one stored object of any class, that a chain of identifiers names its owners.
    /// </summary>
    public interface IContainmentChainValidator
    {
        /// <summary>
        /// Validates that each identifier of a chain names the owner of the level below it, from the direct owner of the object outwards. It is called
        /// between service operations, never inside one, because operations do not nest.
        /// </summary>
        /// <param name="thing">The stored object, as its service returned it.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <param name="ownerIds">
        /// The identifiers of the owners, the direct owner of <paramref name="thing"/> last and the owner of each owner before it; the first one need
        /// not name an object without owner.
        /// </param>
        /// <returns>
        /// <see cref="Success"/>; or the not-found error <c>thing.container.notFound</c> of the first level that fails, because its owner reference
        /// names another object than the chain or because it is no longer stored.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> or <paramref name="ownerIds"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="ownerIds"/> is empty.</exception>
        /// <exception cref="InvalidOperationException">
        /// A level must be read while a transaction is already open in the same dependency injection scope.
        /// </exception>
        Task<ErrorOr<Success>> ValidateAsync(IThing thing, CancellationToken cancellationToken, params Guid[] ownerIds);
    }
}
