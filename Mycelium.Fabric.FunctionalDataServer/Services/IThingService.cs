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
    using System.Data.Common;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// The non-generic contract of every Functional Data service: the per-object steps that the service of a concrete class runs on the objects of
    /// its own class, inside the transaction of the operation that dispatched them.
    /// </summary>
    public interface IThingService
    {
        /// <summary>
        /// Gets a value indicating whether an object of the class must have a composite owner.
        /// </summary>
        bool RequiresOwner { get; }

        /// <summary>
        /// Queries the composite owners that an object of the class references.
        /// </summary>
        /// <param name="thing">The object whose owner references are read.</param>
        /// <returns>The modeled name of each owner reference with the identifier it holds.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<(string PropertyName, Guid Id)> QueryOwnerIds(IThing thing);

        /// <summary>
        /// Queries the parts that an object of the class holds through its composite properties.
        /// </summary>
        /// <param name="thing">The object whose parts are read.</param>
        /// <returns>The modeled name of each composite property with each identifier it holds.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<(string PropertyName, Guid Id)> QueryPartIds(IThing thing);

        /// <summary>
        /// Queries the objects that an object of the class references other than by composition.
        /// </summary>
        /// <param name="thing">The object whose references are read.</param>
        /// <returns>The modeled name of each reference with each identifier it holds.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<(string PropertyName, Guid Id)> QueryReferencedIds(IThing thing);

        /// <summary>
        /// Creates the required parts that a new object of the class lacks and assigns their identifiers to it.
        /// </summary>
        /// <param name="thing">The object being created.</param>
        /// <returns>The created parts; empty when the object already holds every required part.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<IThing> CreateRequiredParts(IThing thing);

        /// <summary>
        /// Prepares a new object of the class for storage: runs its before-create hook, then validates it.
        /// </summary>
        /// <param name="thing">The object being created.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<Success>> PrepareCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Prepares the new state of a stored object of the class: runs its before-update hook, then validates it.
        /// </summary>
        /// <param name="thing">The new state of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<Success>> PrepareUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Stores a new object of the class through its data access object, then runs its after-create hook.
        /// </summary>
        /// <param name="thing">The prepared object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or the errors of the hook.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="DbException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<IThing>> StoreCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Stores the new state of an object of the class through its data access object, then runs its after-update hook.
        /// </summary>
        /// <param name="thing">The prepared new state of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, a not-found error when no object of the class has its identifier, or the errors of the hook.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="DbException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<IThing>> StoreUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes a stored object of the class: runs its before-delete hook, deletes it through the data access object, then runs its after-delete
        /// hook. An object already removed with its composite owner counts as deleted.
        /// </summary>
        /// <param name="id">The identifier of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Deleted, a conflict when the database refuses the delete, or the errors of a hook.</returns>
        /// <exception cref="DbException">The database fails the statement for a reason other than a refused delete.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<Deleted>> DeleteThingAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken);

        /// <summary>
        /// Runs the after-read hook of an object of the class that a read returns.
        /// </summary>
        /// <param name="thing">The object read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or the errors of the hook.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<Success>> CheckReadAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken);
    }
}
