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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Validates, once for the objects of every class, that a chain of identifiers names the owners of a stored object. It takes the owner
    /// references of an object from the <see cref="IThingService"/> that <see cref="IThingServiceProvider"/> resolves, and names no model class or
    /// property.
    /// </summary>
    public sealed class ContainmentChainValidator : IContainmentChainValidator
    {
        /// <summary>
        /// The code of the not-found error of a chain that does not hold.
        /// </summary>
        private const string ContainerNotFoundCode = "thing.container.notFound";

        /// <summary>
        /// Initializes a new instance of the <see cref="ContainmentChainValidator"/> class.
        /// </summary>
        /// <param name="thingRepository">The repository that reads the levels above the direct owner reference.</param>
        /// <param name="thingServiceProvider">The provider of the service of each object.</param>
        /// <param name="databaseHandler">The handler that opens the transaction of the reads.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public ContainmentChainValidator(IThingRepository thingRepository, IThingServiceProvider thingServiceProvider, IDatabaseHandler databaseHandler)
        {
            this.ThingRepository = thingRepository ?? throw new ArgumentNullException(nameof(thingRepository));
            this.ThingServiceProvider = thingServiceProvider ?? throw new ArgumentNullException(nameof(thingServiceProvider));
            this.DatabaseHandler = databaseHandler ?? throw new ArgumentNullException(nameof(databaseHandler));
        }

        /// <summary>
        /// Gets the repository that reads objects without naming their class.
        /// </summary>
        private IThingRepository ThingRepository { get; }

        /// <summary>
        /// Gets the provider of the service of each object.
        /// </summary>
        private IThingServiceProvider ThingServiceProvider { get; }

        /// <summary>
        /// Gets the handler that opens the transaction of the reads.
        /// </summary>
        private IDatabaseHandler DatabaseHandler { get; }

        /// <summary>
        /// Validates that each identifier of a chain names the owner of the level below it, from the direct owner of the object outwards. The direct
        /// owner is checked without reading, and the first identifier of the chain is never read; the levels between them are read in one read-only
        /// transaction, which is disposed without a commit.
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
        public Task<ErrorOr<Success>> ValidateAsync(IThing thing, CancellationToken cancellationToken, params Guid[] ownerIds)
        {
            ArgumentNullException.ThrowIfNull(thing);
            ArgumentNullException.ThrowIfNull(ownerIds);

            if (ownerIds.Length == 0)
            {
                throw new ArgumentException("The chain must hold at least the identifier of the direct owner", nameof(ownerIds));
            }

            return this.ValidateChainAsync(thing, ownerIds, cancellationToken);
        }

        /// <summary>
        /// Creates the error of a level that is not stored with the owner the chain names.
        /// </summary>
        /// <param name="classKind">The class kind of the object whose owner is checked.</param>
        /// <param name="id">The identifier of the object whose owner is checked.</param>
        /// <param name="ownerId">The identifier the chain names as the owner of the object.</param>
        /// <returns>The not-found error.</returns>
        private static Error CreateContainerNotFoundError(string classKind, Guid id, Guid ownerId)
        {
            return Error.NotFound(ContainerNotFoundCode, $"The data store holds no {classKind} {id} owned by {ownerId}");
        }

        /// <summary>
        /// Checks that an object references the owner the chain names, among the owner references that the service of its class collects.
        /// </summary>
        /// <param name="thing">The stored object.</param>
        /// <param name="ownerId">The identifier the chain names as the owner of <paramref name="thing"/>.</param>
        /// <returns>The class kind of the declared type of the owner, or the not-found error when no owner reference names it.</returns>
        private ErrorOr<string> CheckOwner(IThing thing, Guid ownerId)
        {
            var service = this.ThingServiceProvider.Resolve(thing);
            var ownerIdsByClassKind = new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);

            service.CollectOwnerIds(thing, ownerIdsByClassKind);

            var ownerClassKind = ownerIdsByClassKind.Where(classKindIds => classKindIds.Value.Contains(ownerId))
                .Select(classKindIds => classKindIds.Key)
                .FirstOrDefault();

            return ownerClassKind is null ? CreateContainerNotFoundError(service.ClassKind, thing.Id, ownerId) : ownerClassKind;
        }

        /// <summary>
        /// Walks a chain from the direct owner of an object outwards, and opens the read-only transaction only when a level must be read.
        /// </summary>
        /// <param name="thing">The stored object.</param>
        /// <param name="ownerIds">The identifiers of the owners, at least one, the direct owner of <paramref name="thing"/> last.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the not-found error of the first level that fails.</returns>
        private async Task<ErrorOr<Success>> ValidateChainAsync(IThing thing, Guid[] ownerIds, CancellationToken cancellationToken)
        {
            var ownerClassKind = this.CheckOwner(thing, ownerIds[^1]);

            if (ownerClassKind.IsError)
            {
                return ownerClassKind.FirstError;
            }

            if (ownerIds.Length == 1)
            {
                return Result.Success;
            }

            await using var scope = await this.DatabaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, cancellationToken);

            for (var ownerIndex = ownerIds.Length - 1; ownerIndex > 0; ownerIndex--)
            {
                var stored = await this.ThingRepository.ReadByTypeAsync(scope.Transaction, ownerClassKind.Value, [ownerIds[ownerIndex]], cancellationToken);

                if (stored.Count == 0)
                {
                    return CreateContainerNotFoundError(ownerClassKind.Value, ownerIds[ownerIndex], ownerIds[ownerIndex - 1]);
                }

                ownerClassKind = this.CheckOwner(stored[0], ownerIds[ownerIndex - 1]);

                if (ownerClassKind.IsError)
                {
                    return ownerClassKind.FirstError;
                }
            }

            return Result.Success;
        }
    }
}
