// ------------------------------------------------------------------------------------------------
//  <copyright file="ContainmentChainValidator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    /// <summary>
    /// Validates, for one stored object of any class, that a chain of identifiers names its owners. It is the entry point of that validation: it
    /// opens one read through the <see cref="IThingChangeProcessor"/> and passes the object and the chain to the <see cref="IThingService"/> of the
    /// object, which compares its owner and continues with the service of that owner. It names no model class or property.
    /// </summary>
    public sealed class ContainmentChainValidator : IContainmentChainValidator
    {
        /// <summary>
        /// The name of the read that validates a chain, as logged.
        /// </summary>
        private const string ValidateOwnersOperation = "ValidateOwners";

        /// <summary>
        /// Initializes a new instance of the <see cref="ContainmentChainValidator"/> class.
        /// </summary>
        /// <param name="thingChangeProcessor">The processor that runs the read of the owners in its transaction.</param>
        /// <param name="thingServiceProvider">The provider of the service of the object and of each owner.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public ContainmentChainValidator(IThingChangeProcessor thingChangeProcessor, IThingServiceProvider thingServiceProvider)
        {
            this.ThingChangeProcessor = thingChangeProcessor ?? throw new ArgumentNullException(nameof(thingChangeProcessor));
            this.ThingServiceProvider = thingServiceProvider ?? throw new ArgumentNullException(nameof(thingServiceProvider));
        }

        /// <summary>
        /// Gets the processor that runs the read of the owners in its transaction.
        /// </summary>
        private IThingChangeProcessor ThingChangeProcessor { get; }

        /// <summary>
        /// Gets the provider of the service of the object and of each owner.
        /// </summary>
        private IThingServiceProvider ThingServiceProvider { get; }

        /// <summary>
        /// Validates that each identifier of a chain names the owner of the level below it, from the direct owner of the object outwards. The whole
        /// chain runs in one read of the <see cref="IThingChangeProcessor"/>, which returns no object, so that the processor adds no include and
        /// checks no object itself.
        /// </summary>
        /// <param name="thing">The stored object, as its service returned it.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <param name="ownerIds">
        /// The identifiers of the owners, the direct owner of <paramref name="thing"/> last and the owner of each owner before it; the first one need
        /// not name an object without owner.
        /// </param>
        /// <returns>
        /// <see cref="Success"/>; or the errors of the first level that fails: the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the object of that level is not owned by the one the chain names, or
        /// the errors of the read of its owner.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> or <paramref name="ownerIds"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="ownerIds"/> is empty.</exception>
        /// <exception cref="InvalidOperationException">
        /// A transaction is already open in the same dependency injection scope.
        /// </exception>
        public Task<ErrorOr<Success>> ValidateAsync(IThing thing, CancellationToken cancellationToken, params Guid[] ownerIds)
        {
            ArgumentNullException.ThrowIfNull(thing);
            ArgumentNullException.ThrowIfNull(ownerIds);

            if (ownerIds.Length == 0)
            {
                throw new ArgumentException("The chain must hold at least the identifier of the direct owner", nameof(ownerIds));
            }

            var service = this.ThingServiceProvider.Resolve(thing);

            return this.ThingChangeProcessor.ReadAsync(service.ClassKind, ValidateOwnersOperation, new QueryParameter(),
                    transaction => service.ValidateOwnersAsync(thing, ownerIds, this.ThingServiceProvider, transaction, cancellationToken)
                        .Then(_ => (IReadOnlyList<IThing>)[]), cancellationToken)
                .Then(_ => Result.Success);
        }
    }
}
