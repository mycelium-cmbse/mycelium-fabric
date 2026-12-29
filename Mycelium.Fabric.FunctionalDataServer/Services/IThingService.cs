// ------------------------------------------------------------------------------------------------
//  <copyright file="IThingService.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// The steps that one service runs on the objects of its own class inside the caller's transaction, so that an operation on objects of several
    /// classes lets the service of each class handle its objects.
    /// </summary>
    public interface IThingService
    {
        /// <summary>
        /// Gets the class kind of the objects the service handles: the modeled name of its concrete class.
        /// </summary>
        string ClassKind { get; }

        /// <summary>
        /// Gets a value indicating whether an object of the class must have an owner, on create and on update.
        /// </summary>
        bool RequiresOwner { get; }

        /// <summary>
        /// Collects the identifiers of the composite owners that an object references.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the owners.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> or <paramref name="idsByClassKind"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void CollectOwnerIds(IThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind);

        /// <summary>
        /// Collects the identifiers of the parts that an object contains.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the parts.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> or <paramref name="idsByClassKind"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void CollectPartIds(IThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind);

        /// <summary>
        /// Collects the identifiers of the objects that an object references without owning or being owned by them.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the references.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> or <paramref name="idsByClassKind"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void CollectReferencedIds(IThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind);

        /// <summary>
        /// Creates the required parts that an object lacks and that the server can create, and assigns their identifiers to the object.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <returns>The parts created, or an empty list.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        IReadOnlyList<IThing> CreateRequiredParts(IThing thing);

        /// <summary>
        /// Assigns to a new object the managed values that the server sets on creation.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="actingUserId">The identifier of the acting user.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void AssignManagedValuesOnCreate(IThing thing, Guid actingUserId);

        /// <summary>
        /// Assigns to an updated object the managed values that the server sets on update.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="actingUserId">The identifier of the acting user.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void AssignManagedValuesOnUpdate(IThing thing, Guid actingUserId);

        /// <summary>
        /// Runs the before-create hook on a new object, then validates it.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        Task<ErrorOr<Success>> PrepareCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Runs the before-update hook on an updated object, then validates it.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        Task<ErrorOr<Success>> PrepareUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Stores a new object through the data access object of the class, then runs the after-create hook.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, the data-store error of the write, or the errors of the hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        Task<ErrorOr<IThing>> StoreCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Stores the new state of an object through the data access object of the class, then runs the after-update hook.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored object, the data-store error of the write, which is a not-found error when no object of the class has its identifier, or the
        /// errors of the hook.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        Task<ErrorOr<IThing>> StoreUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Replaces, in each specified object, every collection stored through its opposite reference with the list the data store holds, through
        /// the data access object of the class.
        /// </summary>
        /// <param name="things">The objects written, each of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when every object holds the stored collections.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> or one of its objects is null.</exception>
        /// <exception cref="ArgumentException">An object of <paramref name="things"/> is not of the class of this service.</exception>
        Task ApplyOppositeCollectionsAsync(IReadOnlyList<IThing> things, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Runs the before-delete hook, deletes the object through the data access object of the class, then runs the after-delete hook.
        /// </summary>
        /// <param name="id">The identifier of the object to delete, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Deleted"/>, the data-store error of the delete, or the errors of a hook.</returns>
        Task<ErrorOr<Deleted>> DeleteThingAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Runs the after-read hook on an object that a read returns.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors of the hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        Task<ErrorOr<Success>> CheckReadAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Reads an object through the data access object of the class, then runs the after-read hook on it.
        /// </summary>
        /// <param name="id">The identifier of the object to read, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The object read; a not-found error naming the class kind and <paramref name="id"/> when no object of the class has it; or the errors of
        /// the hook.
        /// </returns>
        Task<ErrorOr<IThing>> ReadThingAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Validates that a chain of identifiers names the owners of a stored object, from its direct owner outwards. Each owner the chain names is
        /// read through the service of its class.
        /// </summary>
        /// <param name="thing">The stored object, of the class of this service.</param>
        /// <param name="ownerIds">
        /// The identifiers of the owners, the direct owner of <paramref name="thing"/> last and the owner of each owner before it; an empty chain is
        /// valid.
        /// </param>
        /// <param name="thingServiceProvider">The provider of the service of each owner.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Success"/>; the not-found error <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> of the first object whose owner
        /// is not the one the chain names; or the errors of the read of an owner.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        Task<ErrorOr<Success>> ValidateOwnersAsync(IThing thing, ReadOnlyMemory<Guid> ownerIds, IThingServiceProvider thingServiceProvider,
            IDataStoreTransaction transaction, CancellationToken cancellationToken);
    }
}
