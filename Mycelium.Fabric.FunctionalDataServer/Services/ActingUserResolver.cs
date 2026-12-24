// ------------------------------------------------------------------------------------------------
//  <copyright file="ActingUserResolver.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    /// <summary>
    /// Reads the stored <see cref="IUser"/> of an identity through <see cref="IUserService"/> and records it through <see cref="IActingUserSetter"/>.
    /// It creates no <see cref="IUser"/> for an identity that has none, and logs nothing.
    /// </summary>
    public sealed class ActingUserResolver : IActingUserResolver
    {
        /// <summary>
        /// The name of the searchable index of <see cref="IUser.ExternalIdentifier"/>.
        /// </summary>
        private const string ExternalIdentifierIndexName = "externalIdentifier";

        /// <summary>
        /// Initializes a new instance of the <see cref="ActingUserResolver"/> class.
        /// </summary>
        /// <param name="userService">The service that reads the user of an identity.</param>
        /// <param name="actingUserSetter">The setter that records the acting user of the current unit of work.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public ActingUserResolver(IUserService userService, IActingUserSetter actingUserSetter)
        {
            this.UserService = userService ?? throw new ArgumentNullException(nameof(userService));
            this.ActingUserSetter = actingUserSetter ?? throw new ArgumentNullException(nameof(actingUserSetter));
        }

        /// <summary>
        /// Gets the service that reads the user of an identity.
        /// </summary>
        private IUserService UserService { get; }

        /// <summary>
        /// Gets the setter that records the acting user of the current unit of work.
        /// </summary>
        private IActingUserSetter ActingUserSetter { get; }

        /// <summary>
        /// Records, as the acting user of the current unit of work, the stored <see cref="IUser"/> of an identity. A null or blank identifier is not
        /// read.
        /// </summary>
        /// <param name="externalIdentifier">
        /// The identifier the identity provider gives the identity, which <see cref="IUser.ExternalIdentifier"/> stores, or null when the request
        /// carries none.
        /// </param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Success"/>, also when <paramref name="externalIdentifier"/> is null or blank or no stored <see cref="IUser"/> has it, in which
        /// cases no acting user is recorded; or the errors of the read, in which case none is recorded either.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// The <see cref="IUser"/> must be read while a transaction is already open in the same dependency injection scope.
        /// </exception>
        public async Task<ErrorOr<Success>> ResolveAsync(string externalIdentifier, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(externalIdentifier))
            {
                return Result.Success;
            }

            var read = await this.UserService.ReadByIndexAsync(ExternalIdentifierIndexName, externalIdentifier, new QueryParameter(), cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            var user = read.Value.OfType<IUser>().FirstOrDefault();

            if (user != null)
            {
                this.ActingUserSetter.SetActingUserId(user.Id);
            }

            return Result.Success;
        }
    }
}
