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
        /// The code of the not-found error of an object whose owner is not the one a chain names.
        /// </summary>
        const string ContainerNotFoundCode = "thing.container.notFound";

        /// <summary>
        /// Validates that each identifier of a chain names the owner of the level below it, from the direct owner of the object outwards. It is called
        /// between service operations, never inside one, because operations do not nest. Every owner the chain names is read, in one read-only
        /// transaction, through the service of its class.
        /// </summary>
        /// <param name="thing">The stored object, as its service returned it.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <param name="ownerIds">
        /// The identifiers of the owners, the direct owner of <paramref name="thing"/> last and the owner of each owner before it; the first one need
        /// not name an object without owner.
        /// </param>
        /// <returns>
        /// <see cref="Success"/>; or the errors of the first level that fails: the not-found error <see cref="ContainerNotFoundCode"/> when the object
        /// of that level is not owned by the one the chain names, or the errors of the read of its owner.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> or <paramref name="ownerIds"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="ownerIds"/> is empty.</exception>
        /// <exception cref="InvalidOperationException">
        /// A transaction is already open in the same dependency injection scope.
        /// </exception>
        Task<ErrorOr<Success>> ValidateAsync(IThing thing, CancellationToken cancellationToken, params Guid[] ownerIds);
    }
}
