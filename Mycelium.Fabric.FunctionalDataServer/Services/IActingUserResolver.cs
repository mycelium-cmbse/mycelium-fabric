// ------------------------------------------------------------------------------------------------
//  <copyright file="IActingUserResolver.cs" company="Starion Group S.A.">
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

    /// <summary>
    /// Makes the identity of a request the acting user of its unit of work.
    /// </summary>
    public interface IActingUserResolver
    {
        /// <summary>
        /// Records, as the acting user of the current unit of work, the stored <c>User</c> of an identity. It is called before the service
        /// operations of the unit of work, never inside one, because operations do not nest.
        /// </summary>
        /// <param name="externalIdentifier">
        /// The identifier the identity provider gives the identity, which <c>User.ExternalIdentifier</c> stores, or null when the request carries none.
        /// </param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Success"/>, also when <paramref name="externalIdentifier"/> is null or blank or no stored <c>User</c> has it, in which cases no
        /// acting user is recorded; or the errors of the read, in which case none is recorded either.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// The <c>User</c> must be read while a transaction is already open in the same dependency injection scope.
        /// </exception>
        Task<ErrorOr<Success>> ResolveAsync(string externalIdentifier, CancellationToken cancellationToken);
    }
}
