// ------------------------------------------------------------------------------------------------
//  <copyright file="IdentityProviderErrors.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Identity
{
    using ErrorOr;

    /// <summary>
    /// The catalogue of the errors that an <see cref="IIdentityProviderClient"/> returns when the identity provider refuses a request or does not
    /// answer it. No description holds a user name, an e-mail, a token or a secret.
    /// </summary>
    public static class IdentityProviderErrors
    {
        /// <summary>
        /// The code of the error of a user whose user name or e-mail the identity provider already holds.
        /// </summary>
        public const string UserConflictCode = "identityProvider.user.conflict";

        /// <summary>
        /// The code of the error of an identifier of which the identity provider holds no user.
        /// </summary>
        public const string UserNotFoundCode = "identityProvider.user.notFound";

        /// <summary>
        /// The code of the error of a user whose values the identity provider refuses.
        /// </summary>
        public const string UserInvalidCode = "identityProvider.user.invalid";

        /// <summary>
        /// The code of the error of a request for which the identity provider refuses the credentials or the rights of the Functional Data server.
        /// </summary>
        public const string AccessDeniedCode = "identityProvider.accessDenied";

        /// <summary>
        /// The code of the error of a request the identity provider does not answer, or answers with a failure of its own.
        /// </summary>
        public const string UnavailableCode = "identityProvider.unavailable";

        /// <summary>
        /// Gives the <see cref="ErrorType.Conflict"/> error of a user whose user name or e-mail the identity provider already holds.
        /// </summary>
        /// <returns>The error, with the code <see cref="UserConflictCode"/>.</returns>
        public static Error UserConflict()
        {
            return Error.Conflict(UserConflictCode, "The identity provider refuses the user because it already holds a user with that user name or e-mail");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.NotFound"/> error of a request that names a user the identity provider does not hold.
        /// </summary>
        /// <param name="externalIdentifier">The identifier of the user; when null or blank, as for a creation, the description names no identifier.</param>
        /// <returns>The error, with the code <see cref="UserNotFoundCode"/>.</returns>
        public static Error UserNotFound(string externalIdentifier)
        {
            return Error.NotFound(UserNotFoundCode, string.IsNullOrWhiteSpace(externalIdentifier)
                ? "The identity provider does not hold the user, or the realm of users, that the request names"
                : $"The identity provider holds no user with the identifier {externalIdentifier}");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Validation"/> error of a user whose values the identity provider refuses.
        /// </summary>
        /// <returns>The error, with the code <see cref="UserInvalidCode"/>.</returns>
        public static Error UserInvalid()
        {
            return Error.Validation(UserInvalidCode, "The identity provider refuses the values of the user");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Unexpected"/> error of a request for which the identity provider refuses the credentials or the rights of
        /// the Functional Data server.
        /// </summary>
        /// <param name="reason">What the identity provider answered, as a clause that holds no secret.</param>
        /// <returns>The error, with the code <see cref="AccessDeniedCode"/>.</returns>
        public static Error AccessDenied(string reason)
        {
            return Error.Unexpected(AccessDeniedCode, $"The identity provider refuses the credentials or the rights of the Functional Data server: {reason}");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Unexpected"/> error of a request the identity provider does not answer, or answers with a failure of its own.
        /// </summary>
        /// <param name="reason">What happened to the request, as a clause that holds no secret.</param>
        /// <returns>The error, with the code <see cref="UnavailableCode"/>.</returns>
        public static Error Unavailable(string reason)
        {
            return Error.Unexpected(UnavailableCode, $"The identity provider is unavailable: {reason}");
        }
    }
}
