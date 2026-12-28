// ------------------------------------------------------------------------------------------------
//  <copyright file="IIdentityProviderClient.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Identity
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    /// <summary>
    /// Reaches the identity provider, which holds the accounts the users sign in with. It creates and deactivates users; it declares no read and no removal.
    /// </summary>
    public interface IIdentityProviderClient
    {
        /// <summary>
        /// Creates an enabled user in the identity provider. It sets no password and sends no e-mail.
        /// </summary>
        /// <param name="userName">The user name of the user.</param>
        /// <param name="email">The e-mail of the user.</param>
        /// <param name="cancellationToken">The token that cancels the creation.</param>
        /// <returns>
        /// The identifier the identity provider gives the user, which <c>User.ExternalIdentifier</c> stores, or an error of <see cref="IdentityProviderErrors"/>.
        /// </returns>
        /// <exception cref="ArgumentException"><paramref name="userName"/> or <paramref name="email"/> is null or blank.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        Task<ErrorOr<string>> CreateUserAsync(string userName, string email, CancellationToken cancellationToken);

        /// <summary>
        /// Disables a user of the identity provider: the user can no longer sign in, and nothing else of the user changes. It removes nothing.
        /// </summary>
        /// <param name="externalIdentifier">The identifier the identity provider gave the user.</param>
        /// <param name="cancellationToken">The token that cancels the deactivation.</param>
        /// <returns><see cref="Result.Success"/>, or an error of <see cref="IdentityProviderErrors"/>.</returns>
        /// <exception cref="ArgumentException"><paramref name="externalIdentifier"/> is null or blank.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        Task<ErrorOr<Success>> DeactivateUserAsync(string externalIdentifier, CancellationToken cancellationToken);
    }
}
