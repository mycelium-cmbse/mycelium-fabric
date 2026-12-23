// ------------------------------------------------------------------------------------------------
//  <copyright file="OperationsBase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    /// <summary>
    /// Base class of the operations classes, one per tag of the interface control document, holding the flows that are the same for every class of
    /// the model. It names no model class or property: the operations classes give the services, the owner reference of a part and the list of its
    /// parent through delegates, and the classes that the body of a creation can carry as types. It does not log: the frame of <see cref="ApiBase"/>
    /// logs the invocation and the failure, and the service layer logs the operation.
    /// </summary>
    /// <remarks>
    /// A route that names a part under its parent is served only when the owner reference of the part names that parent, at every level of the
    /// route. A part whose owner reference names its parent proves that the parent exists, so the parent is read only when its own list, its own
    /// path, or its existence before a creation is needed. Each read and each write is an operation of the service layer, with its own transaction.
    /// </remarks>
    public abstract class OperationsBase
    {
        /// <summary>
        /// Checks that the body of a creation carries exactly one object of the class the route creates, and otherwise only objects of the classes
        /// created with it. The class of an object is its exact runtime type, as <see cref="IThingServiceProvider"/> resolves its service.
        /// </summary>
        /// <param name="things">The objects the request body carries.</param>
        /// <param name="rootClass">The data transfer object class of the object the route creates.</param>
        /// <param name="partClasses">The data transfer object classes of the objects that can be created with it.</param>
        /// <returns>
        /// <paramref name="things"/>, or an <see cref="OperationErrors.BodyInvalid"/> error when the body is empty, carries an object of another
        /// class, or carries none or several of <paramref name="rootClass"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        protected static ErrorOr<IReadOnlyList<IThing>> CheckCreationBody(IReadOnlyList<IThing> things, Type rootClass, IReadOnlyCollection<Type> partClasses)
        {
            ArgumentNullException.ThrowIfNull(things);
            ArgumentNullException.ThrowIfNull(rootClass);
            ArgumentNullException.ThrowIfNull(partClasses);

            string[] refused =
            [
                .. things.Where(thing => thing.GetType() != rootClass && !partClasses.Contains(thing.GetType())).Select(thing => $"{thing.GetType().Name} {thing.Id}")
            ];

            if (refused.Length > 0)
            {
                return OperationErrors.BodyInvalid($"it carries {string.Join(", ", refused)}, where only objects of the classes "
                    + $"{string.Join(", ", partClasses.Prepend(rootClass).Select(allowedClass => allowedClass.Name))} are accepted");
            }

            Guid[] rootIds = [.. things.Where(thing => thing.GetType() == rootClass).Select(thing => thing.Id)];

            return rootIds.Length switch
            {
                1 => ErrorOrFactory.From(things),
                0 when things.Count == 0 => OperationErrors.BodyInvalid($"it is empty, where exactly one {rootClass.Name} is expected"),
                0 => OperationErrors.BodyInvalid($"it carries no {rootClass.Name}, where exactly one is expected"),
                _ => OperationErrors.BodyInvalid($"it carries {rootIds.Length} {rootClass.Name} objects, {string.Join(", ", rootIds)}, where exactly one is expected")
            };
        }

        /// <summary>
        /// Creates a part under the parent a route names: reads the parent, so that a missing parent is not found; sets the owner reference of the
        /// part to the parent when it is empty, and refuses a part whose owner reference names another object; then creates the part through its
        /// service.
        /// </summary>
        /// <typeparam name="TParent">The DTO interface of the class of the parent.</typeparam>
        /// <typeparam name="TPart">The DTO interface of the class of the part.</typeparam>
        /// <param name="readParent">The read of the parent, given the <see cref="CancellationToken"/>, with the check of its own path when it is a part.</param>
        /// <param name="service">The service of the class of the part.</param>
        /// <param name="part">The part the request body carries.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="assignOwnerId">Sets the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The objects created, as the service returns them; the errors of the read of the parent, which include its not-found error; an
        /// <see cref="OperationErrors.OwnerMismatch"/> error; or the errors of the creation.
        /// </returns>
        /// <exception cref="ArgumentNullException">An argument of a reference type is null.</exception>
        protected static Task<ErrorOr<IReadOnlyList<IThing>>> CreatePartAsync<TParent, TPart>(Func<CancellationToken, Task<ErrorOr<TParent>>> readParent,
            IBaseService<TPart> service, TPart part, Func<TPart, Guid> ownerId, Action<TPart, Guid> assignOwnerId, Guid parentId, CancellationToken cancellationToken)
            where TPart : class, IThing
        {
            ArgumentNullException.ThrowIfNull(readParent);
            ArgumentNullException.ThrowIfNull(service);
            ArgumentNullException.ThrowIfNull(part);
            ArgumentNullException.ThrowIfNull(ownerId);
            ArgumentNullException.ThrowIfNull(assignOwnerId);

            return readParent(cancellationToken).ThenAsync(_ =>
            {
                if (ownerId(part) == Guid.Empty)
                {
                    assignOwnerId(part, parentId);
                }

                return ownerId(part) == parentId
                    ? service.CreateAsync([part], cancellationToken)
                    : Task.FromResult<ErrorOr<IReadOnlyList<IThing>>>(OperationErrors.OwnerMismatch(part.Id, ownerId(part), parentId));
            });
        }

        /// <summary>
        /// Gives the <see cref="QueryParameter"/> of a read from the include flags of its request.
        /// </summary>
        /// <param name="includeReferenced">Whether the read adds every object referenced, other than by composition, by a returned object.</param>
        /// <param name="includeComposed">Whether the read adds every object composed, directly or transitively, into a returned object.</param>
        /// <returns>The <see cref="QueryParameter"/> carrying both flags.</returns>
        protected static QueryParameter CreateQueryParameter(bool includeReferenced, bool includeComposed)
        {
            return new QueryParameter { IncludeReferenced = includeReferenced, IncludeComposed = includeComposed };
        }

        /// <summary>
        /// Deletes a part that a route names under a parent that is not itself a part: checks the path on the stored part, then deletes it through its
        /// service.
        /// </summary>
        /// <typeparam name="TPart">The DTO interface of the class of the part.</typeparam>
        /// <param name="service">The service of the class of the part.</param>
        /// <param name="id">The identifier of the part, from the route.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; the errors of the read of the part, which include its not-found error; an <see cref="OperationErrors.PartNotFound"/>
        /// error; or the errors of the deletion.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> or <paramref name="ownerId"/> is null.</exception>
        protected static async Task<ErrorOr<Deleted>> DeletePartAsync<TPart>(IBaseService<TPart> service, Guid id, Func<TPart, Guid> ownerId, Guid parentId,
            CancellationToken cancellationToken)
            where TPart : class, IThing
        {
            var part = await ReadPartAsync(service, id, ownerId, parentId, cancellationToken);

            return part.IsError ? part.Errors : await service.DeleteAsync([id], cancellationToken);
        }

        /// <summary>
        /// Deletes a part that a route names under a parent that is itself a part: checks the path of the parent, then that of the stored part, then
        /// deletes the part through its service.
        /// </summary>
        /// <typeparam name="TParent">The DTO interface of the class of the parent.</typeparam>
        /// <typeparam name="TPart">The DTO interface of the class of the part.</typeparam>
        /// <param name="readParent">The read of the parent, given the <see cref="CancellationToken"/>, with the check of its own path.</param>
        /// <param name="service">The service of the class of the part.</param>
        /// <param name="id">The identifier of the part, from the route.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns><see cref="Deleted"/>, or the errors of the path of the parent, of the path of the part or of the deletion.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="readParent"/>, <paramref name="service"/> or <paramref name="ownerId"/> is null.</exception>
        protected static Task<ErrorOr<Deleted>> DeletePartAsync<TParent, TPart>(Func<CancellationToken, Task<ErrorOr<TParent>>> readParent, IBaseService<TPart> service,
            Guid id, Func<TPart, Guid> ownerId, Guid parentId, CancellationToken cancellationToken)
            where TPart : class, IThing
        {
            ArgumentNullException.ThrowIfNull(readParent);
            ArgumentNullException.ThrowIfNull(service);
            ArgumentNullException.ThrowIfNull(ownerId);

            return readParent(cancellationToken).ThenAsync(_ => DeletePartAsync(service, id, ownerId, parentId, cancellationToken));
        }

        /// <summary>
        /// Reads, with the include flags of the request, a part that a route names under a parent that is not itself a part, in one read, and checks
        /// the path on the requested object of the result.
        /// </summary>
        /// <typeparam name="TPart">The DTO interface of the class of the part.</typeparam>
        /// <param name="service">The service of the class of the part.</param>
        /// <param name="id">The identifier of the part.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The part, followed by the Things it includes; the errors of the read, which include its not-found error; or an
        /// <see cref="OperationErrors.PartNotFound"/> error.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> or <paramref name="ownerId"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The service returns no object of the class of the part with the requested identifier.</exception>
        protected static async Task<ErrorOr<IReadOnlyList<IThing>>> GetPartAsync<TPart>(IBaseService<TPart> service, Guid id, Func<TPart, Guid> ownerId, Guid parentId,
            bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
            where TPart : class, IThing
        {
            ArgumentNullException.ThrowIfNull(service);
            ArgumentNullException.ThrowIfNull(ownerId);

            var read = await service.ReadByIdAsync(id, CreateQueryParameter(includeReferenced, includeComposed), cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            var owned = CheckOwner(Requested<TPart>(read.Value, id), ownerId, parentId);

            return owned.IsError ? owned.Errors : read;
        }

        /// <summary>
        /// Reads the parts of the parent a route names through the list of the stored parent: reads the parent, then the parts its list names, with
        /// the include flags of the request.
        /// </summary>
        /// <typeparam name="TParent">The DTO interface of the class of the parent.</typeparam>
        /// <typeparam name="TPart">The DTO interface of the class of the parts.</typeparam>
        /// <param name="readParent">The read of the parent, given the <see cref="CancellationToken"/>, with the check of its own path when it is a part.</param>
        /// <param name="partIds">Gives the identifiers that the list of a parent holds.</param>
        /// <param name="service">The service of the class of the parts.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The parts, followed by the Things they include; the errors of the read of the parent, which include its not-found error; or the errors of
        /// the read of the parts.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="readParent"/>, <paramref name="partIds"/> or <paramref name="service"/> is null.</exception>
        protected static Task<ErrorOr<IReadOnlyList<IThing>>> GetPartsAsync<TParent, TPart>(Func<CancellationToken, Task<ErrorOr<TParent>>> readParent,
            Func<TParent, IReadOnlyList<Guid>> partIds, IBaseService<TPart> service, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
            where TPart : class, IThing
        {
            ArgumentNullException.ThrowIfNull(readParent);
            ArgumentNullException.ThrowIfNull(partIds);
            ArgumentNullException.ThrowIfNull(service);

            return readParent(cancellationToken).ThenAsync(parent =>
                service.ReadByIdsAsync(partIds(parent), CreateQueryParameter(includeReferenced, includeComposed), cancellationToken));
        }

        /// <summary>
        /// Gives the result of an operation that the server registers but does not implement yet.
        /// </summary>
        /// <typeparam name="TResult">The type of the result the operation returns.</typeparam>
        /// <returns>The completed <see cref="OperationErrors.NotImplemented"/> error.</returns>
        protected static Task<ErrorOr<TResult>> NotImplementedAsync<TResult>()
        {
            return Task.FromResult<ErrorOr<TResult>>(OperationErrors.NotImplemented());
        }

        /// <summary>
        /// Updates an object that a route names on its own with the patch that a <c>PATCH</c> request carries: reads the object with no includes,
        /// applies the patch, then updates the object with the patched state.
        /// </summary>
        /// <typeparam name="TService">The DTO interface of the class of the service.</typeparam>
        /// <typeparam name="TThing">The data transfer object class of the object the patch updates.</typeparam>
        /// <param name="service">The service of the class of the object.</param>
        /// <param name="thingPatcher">The <see cref="IThingPatcher"/> that applies the patch.</param>
        /// <param name="id">The identifier of the object, from the route.</param>
        /// <param name="patch">The patch the request body carries.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The updated object, as the service returns it; or the errors of the read, which include its not-found error, of the patch, or of the
        /// update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/>, <paramref name="thingPatcher"/> or <paramref name="patch"/> is null.</exception>
        /// <exception cref="InvalidCastException">The service returns an object of another class than <typeparamref name="TThing"/>.</exception>
        protected static Task<ErrorOr<IReadOnlyList<IThing>>> PatchAsync<TService, TThing>(IBaseService<TService> service, IThingPatcher thingPatcher, Guid id,
            ThingPatch<TThing> patch, CancellationToken cancellationToken)
            where TService : class, IThing
            where TThing : class, TService
        {
            ArgumentNullException.ThrowIfNull(service);

            return ApplyPatchAsync(service, thingPatcher, patch, token => ReadAsync(service, id, token), ErrorOrFactory.From, cancellationToken);
        }

        /// <summary>
        /// Updates a part that a route names under a parent that is not itself a part with the patch that a <c>PATCH</c> request carries: checks the
        /// path on the stored part, applies the patch, refuses a patched part whose owner reference no longer names the parent, then updates the part.
        /// </summary>
        /// <typeparam name="TService">The DTO interface of the class of the service.</typeparam>
        /// <typeparam name="TThing">The data transfer object class of the part the patch updates.</typeparam>
        /// <param name="service">The service of the class of the part.</param>
        /// <param name="thingPatcher">The <see cref="IThingPatcher"/> that applies the patch.</param>
        /// <param name="id">The identifier of the part.</param>
        /// <param name="patch">The patch the request body carries.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The updated part, as the service returns it; the errors of the read, which include its not-found error; an
        /// <see cref="OperationErrors.PartNotFound"/> error; the errors of the patch; an <see cref="OperationErrors.OwnerMismatch"/> error; or the
        /// errors of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException">An argument of a reference type is null.</exception>
        /// <exception cref="InvalidCastException">The service returns an object of another class than <typeparamref name="TThing"/>.</exception>
        protected static Task<ErrorOr<IReadOnlyList<IThing>>> PatchPartAsync<TService, TThing>(IBaseService<TService> service, IThingPatcher thingPatcher, Guid id,
            ThingPatch<TThing> patch, Func<TService, Guid> ownerId, Guid parentId, CancellationToken cancellationToken)
            where TService : class, IThing
            where TThing : class, TService
        {
            ArgumentNullException.ThrowIfNull(service);
            ArgumentNullException.ThrowIfNull(ownerId);

            return ApplyPatchAsync(service, thingPatcher, patch, token => ReadPartAsync(service, id, ownerId, parentId, token),
                patched => ownerId(patched) == parentId ? patched : OperationErrors.OwnerMismatch(patched.Id, ownerId(patched), parentId), cancellationToken);
        }

        /// <summary>
        /// Reads one object with no includes, as the parent of the parts a route names.
        /// </summary>
        /// <typeparam name="TThing">The DTO interface of the class of the object.</typeparam>
        /// <param name="service">The service of the class of the object.</param>
        /// <param name="id">The identifier of the object, from the route.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The object; or the errors of the read, which include its not-found error.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The service returns no object of the class with the requested identifier.</exception>
        protected static async Task<ErrorOr<TThing>> ReadAsync<TThing>(IBaseService<TThing> service, Guid id, CancellationToken cancellationToken)
            where TThing : class, IThing
        {
            ArgumentNullException.ThrowIfNull(service);

            var read = await service.ReadByIdAsync(id, CreateQueryParameter(false, false), cancellationToken);

            return read.IsError ? read.Errors : Requested<TThing>(read.Value, id);
        }

        /// <summary>
        /// Reads, with no includes, a part that a route names under a parent that is not itself a part, and checks that its owner reference names
        /// that parent.
        /// </summary>
        /// <typeparam name="TPart">The DTO interface of the class of the part.</typeparam>
        /// <param name="service">The service of the class of the part.</param>
        /// <param name="id">The identifier of the part, from the route.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The part; the errors of the read, which include its not-found error; or an <see cref="OperationErrors.PartNotFound"/> error when its owner
        /// reference names another object than the parent.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> or <paramref name="ownerId"/> is null.</exception>
        protected static async Task<ErrorOr<TPart>> ReadPartAsync<TPart>(IBaseService<TPart> service, Guid id, Func<TPart, Guid> ownerId, Guid parentId,
            CancellationToken cancellationToken)
            where TPart : class, IThing
        {
            ArgumentNullException.ThrowIfNull(ownerId);

            var part = await ReadAsync(service, id, cancellationToken);

            return part.IsError ? part.Errors : CheckOwner(part.Value, ownerId, parentId);
        }

        /// <summary>
        /// Reads, with no includes, a part that a route names under a parent that is itself a part: checks the path of the parent, then reads the part
        /// as <see cref="ReadPartAsync{TPart}"/> does.
        /// </summary>
        /// <typeparam name="TParent">The DTO interface of the class of the parent.</typeparam>
        /// <typeparam name="TPart">The DTO interface of the class of the part.</typeparam>
        /// <param name="readParent">The read of the parent, given the <see cref="CancellationToken"/>, with the check of its own path.</param>
        /// <param name="service">The service of the class of the part.</param>
        /// <param name="id">The identifier of the part, from the route.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The part, or the errors of the path of the parent or of the path of the part.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="readParent"/>, <paramref name="service"/> or <paramref name="ownerId"/> is null.</exception>
        protected static Task<ErrorOr<TPart>> ReadPartAsync<TParent, TPart>(Func<CancellationToken, Task<ErrorOr<TParent>>> readParent, IBaseService<TPart> service,
            Guid id, Func<TPart, Guid> ownerId, Guid parentId, CancellationToken cancellationToken)
            where TPart : class, IThing
        {
            ArgumentNullException.ThrowIfNull(readParent);
            ArgumentNullException.ThrowIfNull(service);
            ArgumentNullException.ThrowIfNull(ownerId);

            return readParent(cancellationToken).ThenAsync(_ => ReadPartAsync(service, id, ownerId, parentId, cancellationToken));
        }

        /// <summary>
        /// Reads the stored state of an object, applies a patch to it, checks the patched state, then updates the object with it. The read and the
        /// update are two operations of the service, so each runs in a transaction of its own.
        /// </summary>
        /// <typeparam name="TService">The DTO interface of the class of the service.</typeparam>
        /// <typeparam name="TThing">The data transfer object class of the object the patch updates.</typeparam>
        /// <param name="service">The service of the class of the object.</param>
        /// <param name="thingPatcher">The <see cref="IThingPatcher"/> that applies the patch.</param>
        /// <param name="patch">The patch the request body carries.</param>
        /// <param name="readStored">The read of the stored object, given the <see cref="CancellationToken"/>, with the check of its path.</param>
        /// <param name="checkPatched">Gives the patched object back, or the error that refuses it.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The updated object, as the service returns it; or the errors of the read, of the patch, of the check or of the update.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thingPatcher"/> or <paramref name="patch"/> is null.</exception>
        /// <exception cref="InvalidCastException">The stored object is not of the class <typeparamref name="TThing"/>.</exception>
        private static async Task<ErrorOr<IReadOnlyList<IThing>>> ApplyPatchAsync<TService, TThing>(IBaseService<TService> service, IThingPatcher thingPatcher,
            ThingPatch<TThing> patch, Func<CancellationToken, Task<ErrorOr<TService>>> readStored, Func<TThing, ErrorOr<TThing>> checkPatched,
            CancellationToken cancellationToken)
            where TService : class, IThing
            where TThing : class, TService
        {
            ArgumentNullException.ThrowIfNull(thingPatcher);
            ArgumentNullException.ThrowIfNull(patch);

            var stored = await readStored(cancellationToken);

            if (stored.IsError)
            {
                return stored.Errors;
            }

            var patched = thingPatcher.Apply((TThing)stored.Value, patch);

            if (patched.IsError)
            {
                return patched.Errors;
            }

            var checkedPatch = checkPatched(patched.Value);

            return checkedPatch.IsError ? checkedPatch.Errors : await service.UpdateAsync([checkedPatch.Value], cancellationToken);
        }

        /// <summary>
        /// Checks that the owner reference of a part names the parent a route names.
        /// </summary>
        /// <typeparam name="TPart">The DTO interface of the class of the part.</typeparam>
        /// <param name="part">The stored part.</param>
        /// <param name="ownerId">Gives the owner reference of a part.</param>
        /// <param name="parentId">The identifier of the parent, from the route.</param>
        /// <returns><paramref name="part"/>, or an <see cref="OperationErrors.PartNotFound"/> error when its owner reference names another object.</returns>
        private static ErrorOr<TPart> CheckOwner<TPart>(TPart part, Func<TPart, Guid> ownerId, Guid parentId) where TPart : class, IThing
        {
            return ownerId(part) == parentId ? part : OperationErrors.PartNotFound(part.Id, parentId);
        }

        /// <summary>
        /// Gives the object of a read result that has the requested identifier; the result also holds the objects the read includes.
        /// </summary>
        /// <typeparam name="TThing">The DTO interface of the class of the requested object.</typeparam>
        /// <param name="things">The objects the read returns.</param>
        /// <param name="id">The requested identifier.</param>
        /// <returns>The requested object.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="things"/> holds no object of the class with the requested identifier.</exception>
        private static TThing Requested<TThing>(IReadOnlyList<IThing> things, Guid id) where TThing : class, IThing
        {
            return things.OfType<TThing>().First(thing => thing.Id == id);
        }
    }
}
