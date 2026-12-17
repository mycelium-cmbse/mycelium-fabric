// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingChangeProcessor.cs" company="Starion Group S.A.">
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

    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    /// <summary>
    /// Implements once, for the services of every class, the parts of an operation that cross classes: its transaction, the dispatch of each object
    /// to the <see cref="IThingService"/> of its class, the acting user, the managed values, the required parts, the containment check, the
    /// collections stored through their opposite that a write returns, the includes, the after-read check, the delete dispatch and the operation
    /// log. It reaches a class only through the <see cref="IThingService"/>
    /// that <see cref="IThingServiceProvider"/> resolves, and names no model class or property.
    /// </summary>
    public sealed class ThingChangeProcessor : IThingChangeProcessor
    {
        /// <summary>
        /// The name of the create, as logged and as named in error descriptions.
        /// </summary>
        private const string CreateOperation = "Create";

        /// <summary>
        /// The name of the update, as logged and as named in error descriptions.
        /// </summary>
        private const string UpdateOperation = "Update";

        /// <summary>
        /// The name of the delete, as logged and as named in error descriptions.
        /// </summary>
        private const string DeleteOperation = "Delete";

        /// <summary>
        /// The code of the not-found error.
        /// </summary>
        private const string NotFoundCode = "thing.notFound";

        /// <summary>
        /// The template of the log line of an operation that returns errors.
        /// </summary>
        private const string FailedTemplate = "{Operation} of {ClassKind} failed: {Errors}";

        /// <summary>
        /// Initializes a new instance of the <see cref="ThingChangeProcessor"/> class.
        /// </summary>
        /// <param name="thingRepository">The repository that reads objects and class kinds without naming their class.</param>
        /// <param name="thingServiceProvider">The provider of the service of each class kind.</param>
        /// <param name="databaseHandler">The handler that opens the transaction of each operation.</param>
        /// <param name="managedValueProvider">The source of the acting user.</param>
        /// <param name="logger">The logger of the operations.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public ThingChangeProcessor(IThingRepository thingRepository, IThingServiceProvider thingServiceProvider, IDatabaseHandler databaseHandler,
            IManagedValueProvider managedValueProvider, ILogger<ThingChangeProcessor> logger)
        {
            this.ThingRepository = thingRepository ?? throw new ArgumentNullException(nameof(thingRepository));
            this.ThingServiceProvider = thingServiceProvider ?? throw new ArgumentNullException(nameof(thingServiceProvider));
            this.DatabaseHandler = databaseHandler ?? throw new ArgumentNullException(nameof(databaseHandler));
            this.ManagedValueProvider = managedValueProvider ?? throw new ArgumentNullException(nameof(managedValueProvider));
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the repository that reads objects and class kinds without naming their class.
        /// </summary>
        private IThingRepository ThingRepository { get; }

        /// <summary>
        /// Gets the provider of the service of each class kind.
        /// </summary>
        private IThingServiceProvider ThingServiceProvider { get; }

        /// <summary>
        /// Gets the handler that opens the transaction of each operation.
        /// </summary>
        private IDatabaseHandler DatabaseHandler { get; }

        /// <summary>
        /// Gets the source of the acting user.
        /// </summary>
        private IManagedValueProvider ManagedValueProvider { get; }

        /// <summary>
        /// Gets the logger of the operations.
        /// </summary>
        private ILogger<ThingChangeProcessor> Logger { get; }

        /// <summary>
        /// Runs a read in a read-only transaction: the read of the requested objects, then the includes that <paramref name="queryParameter"/>
        /// requests, then the after-read check of every returned object by the service of its class.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, as logged and named in error descriptions.</param>
        /// <param name="operation">The name of the read, as logged.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="read">The read of the requested objects by the service, inside the transaction.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read followed by the included objects, each object once, or the errors of the read or of a check.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> or <paramref name="read"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadAsync(string classKind, string operation, QueryParameter queryParameter,
            Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>> read, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(queryParameter);
            ArgumentNullException.ThrowIfNull(read);

            return this.ExecuteAsync(classKind, operation, TransactionMode.ReadOnly, async transaction =>
            {
                var requested = await read(transaction);

                if (requested.IsError)
                {
                    return requested;
                }

                var things = await this.IncludeAsync(requested.Value, queryParameter, transaction, cancellationToken);

                foreach (var thing in things)
                {
                    var check = await this.ResolveService(thing).CheckReadAsync(thing, transaction, cancellationToken);

                    if (check.IsError)
                    {
                        return check.Errors;
                    }
                }

                return ErrorOrFactory.From(things);
            }, things => things.Count, cancellationToken);
        }

        /// <summary>
        /// Creates the specified objects, which can be of different classes, with the required parts the services create for them, in one
        /// read-write transaction.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, as logged and named in error descriptions.</param>
        /// <param name="things">The objects to create.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects created, the created parts included, which list in their collections stored through their opposite what the data store
        /// holds; or the errors of the creation, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateAsync(string classKind, IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(things);

            return this.ExecuteAsync(classKind, CreateOperation, TransactionMode.ReadWrite,
                transaction => this.CreateThingsAsync(classKind, things, transaction, cancellationToken), created => created.Count, cancellationToken);
        }

        /// <summary>
        /// Updates the specified objects, which can be of different classes, in one read-write transaction.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, as logged and named in error descriptions.</param>
        /// <param name="things">The new states of the objects, each identified by its <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects updated, which list in their collections stored through their opposite what the data store holds; or the errors of the
        /// update, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateAsync(string classKind, IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(things);

            return this.ExecuteAsync(classKind, UpdateOperation, TransactionMode.ReadWrite,
                transaction => this.UpdateThingsAsync(classKind, things, transaction, cancellationToken), updated => updated.Count, cancellationToken);
        }

        /// <summary>
        /// Deletes the objects of the class of the service whose operation was called that have the specified identifiers, in one read-write
        /// transaction, each through that service; the database removes the objects they contain, of whatever class.
        /// </summary>
        /// <param name="classKind">
        /// The class kind of the service whose operation was called, to which the delete is limited, as logged and named in error descriptions.
        /// </param>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error naming every identifier that names no stored object of <paramref name="classKind"/>, in which case
        /// nothing is deleted; or the errors of the deletion, in which case nothing is deleted.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> is null.</exception>
        public Task<ErrorOr<Deleted>> DeleteAsync(string classKind, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);

            return this.ExecuteAsync(classKind, DeleteOperation, TransactionMode.ReadWrite,
                transaction => this.DeleteThingsAsync(classKind, ids, transaction, cancellationToken), _ => ids.Count, cancellationToken);
        }

        /// <summary>
        /// Creates an empty dictionary of identifiers by class kind, whose keys are compared ordinally.
        /// </summary>
        /// <returns>The empty dictionary.</returns>
        private static Dictionary<string, HashSet<Guid>> CreateIdsByClassKind()
        {
            return new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);
        }

        /// <summary>
        /// Gives the error of a create or update without an acting user.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="operation">The name of the operation.</param>
        /// <returns>The unauthorized error.</returns>
        private static Error ActingUserMissing(string classKind, string operation)
        {
            return Error.Unauthorized("actingUser.missing", $"The {operation} of {classKind} objects requires an acting user and none is recorded");
        }

        /// <summary>
        /// Checks that every object of the request whose class requires an owner references one, on create and on update. Ownership is stored on
        /// the part's side, so being listed as a part by another object of the request does not exempt an object.
        /// </summary>
        /// <param name="entries">The containment entries of the objects of the request, in request order.</param>
        /// <returns>One <c>thing.owner.missing</c> error per object of the request that requires an owner and references none, in request order.</returns>
        private static IEnumerable<Error> CheckRequiredOwners(IEnumerable<ContainmentEntry> entries)
        {
            return entries.Where(entry => entry.OwnerIds.Count == 0 && entry.Service.RequiresOwner)
                .Select(entry => Error.Validation("thing.owner.missing",
                    $"The {entry.Service.ClassKind} {entry.Thing.Id} requires an owner and references none"));
        }

        /// <summary>
        /// Checks that each part an object lists references that object as its owner, when it references an owner: ownership is stored on the
        /// part's side, so the part's own reference decides its owner.
        /// </summary>
        /// <param name="listing">The containment entry of the object of the request that lists the parts.</param>
        /// <param name="parts">The containment entries of the parts <paramref name="listing"/> lists, of the request or stored.</param>
        /// <returns>
        /// One <c>thing.owner.mismatch</c> error per part whose owner reference names another object than <paramref name="listing"/>, in the order of
        /// <paramref name="parts"/>.
        /// </returns>
        private static IEnumerable<Error> CheckPartOwners(ContainmentEntry listing, IEnumerable<ContainmentEntry> parts)
        {
            return parts.Where(part => part.OwnerIds.Count > 0 && !part.OwnerIds.Contains(listing.Thing.Id))
                .Select(part => Error.Validation("thing.owner.mismatch",
                    $"The {part.Service.ClassKind} {part.Thing.Id} references the owner {string.Join(", ", part.OwnerIds)} but is listed as a part by "
                    + $"the {listing.Service.ClassKind} {listing.Thing.Id}"));
        }

        /// <summary>
        /// Adds to the objects read the parts and the referenced objects that the query parameter requests, each object once.
        /// </summary>
        /// <param name="requested">The objects the read returned.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read, followed by the included objects.</returns>
        private async Task<IReadOnlyList<IThing>> IncludeAsync(IReadOnlyList<IThing> requested, QueryParameter queryParameter, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            HashSet<Guid> knownIds = [];
            List<IThing> things = [.. requested.Where(thing => knownIds.Add(thing.Id))];

            if (queryParameter.IncludeComposed)
            {
                List<IThing> level = [.. things];

                while (level.Count > 0)
                {
                    var partIdsByClassKind = CreateIdsByClassKind();

                    foreach (var thing in level)
                    {
                        this.ResolveService(thing).CollectPartIds(thing, partIdsByClassKind);
                    }

                    level = await this.ReadUnknownAsync(partIdsByClassKind, knownIds, transaction, cancellationToken);
                    things.AddRange(level);
                }
            }

            if (queryParameter.IncludeReferenced)
            {
                var referencedIdsByClassKind = CreateIdsByClassKind();

                foreach (var thing in things)
                {
                    this.ResolveService(thing).CollectReferencedIds(thing, referencedIdsByClassKind);
                }

                things.AddRange(await this.ReadUnknownAsync(referencedIdsByClassKind, knownIds, transaction, cancellationToken));
            }

            return things;
        }

        /// <summary>
        /// Reads, in one batch per class kind, the collected objects that are not known yet, and records them as known.
        /// </summary>
        /// <param name="idsByClassKind">The collected identifiers, by the class kind of their declared type.</param>
        /// <param name="knownIds">The identifiers of the objects already read; it receives those of the objects read here.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read here.</returns>
        private async Task<List<IThing>> ReadUnknownAsync(Dictionary<string, HashSet<Guid>> idsByClassKind, HashSet<Guid> knownIds,
            IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            List<IThing> read = [];

            foreach (var (classKind, unknownIds) in idsByClassKind
                         .Select(classKindIds => (classKindIds.Key, UnknownIds: classKindIds.Value.Where(id => !knownIds.Contains(id)).ToArray()))
                         .Where(classKindIds => classKindIds.UnknownIds.Length > 0))
            {
                var stored = await this.ThingRepository.ReadByTypeAsync(transaction, classKind, unknownIds, cancellationToken);

                read.AddRange(stored.Where(thing => knownIds.Add(thing.Id)));
            }

            return read;
        }

        /// <summary>
        /// Creates objects inside the transaction of the operation, in the order the create is defined: required parts, managed values, before
        /// hooks and validation, containment, existing identifiers, deferred constraints, writes and after hooks, then the collections stored
        /// through their opposite.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="requested">The objects to create.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects created, the created parts included, listing in their collections stored through their opposite what the data store holds,
        /// or the errors of the creation.
        /// </returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> CreateThingsAsync(string classKind, IReadOnlyList<IThing> requested, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            if (!this.TryQueryActingUserId(out var actingUserId))
            {
                return ActingUserMissing(classKind, CreateOperation);
            }

            List<IThing> things = [.. requested];

            // The list grows while it is walked, so that the required parts of a created part are created as well.
            for (var thingIndex = 0; thingIndex < things.Count; thingIndex++)
            {
                things.AddRange(this.ResolveService(things[thingIndex]).CreateRequiredParts(things[thingIndex]));
            }

            foreach (var thing in things)
            {
                this.ResolveService(thing).AssignManagedValuesOnCreate(thing, actingUserId);
            }

            foreach (var thing in things)
            {
                var prepared = await this.ResolveService(thing).PrepareCreateAsync(thing, transaction, cancellationToken);

                if (prepared.IsError)
                {
                    return prepared.Errors;
                }
            }

            var containmentErrors = await this.CheckContainmentAsync(things, transaction, cancellationToken);

            if (containmentErrors.Count > 0)
            {
                return containmentErrors;
            }

            var stored = await this.ThingRepository.ReadClassKindsAsync(transaction, [.. things.Select(thing => thing.Id)], cancellationToken);

            if (stored.Count > 0)
            {
                return Error.Conflict("thing.exists", $"The data store already holds {string.Join(", ", stored.Select(row => $"{row.ClassKind} {row.Id}"))}");
            }

            await transaction.DeferConstraintsAsync(cancellationToken);

            List<IThing> created = [];

            foreach (var thing in things)
            {
                var result = await this.ResolveService(thing).StoreCreateAsync(thing, transaction, cancellationToken);

                if (result.IsError)
                {
                    return result.Errors;
                }

                created.Add(result.Value);
            }

            await this.ApplyOppositeCollectionsAsync(created, transaction, cancellationToken);

            return created;
        }

        /// <summary>
        /// Updates objects inside the transaction of the operation, in the order the update is defined: managed values, before hooks and
        /// validation, containment, stored identifiers, writes and after hooks, then the collections stored through their opposite.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="things">The new states of the objects.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects updated, listing in their collections stored through their opposite what the data store holds, or the errors of the update.
        /// </returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> UpdateThingsAsync(string classKind, IReadOnlyList<IThing> things, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            if (!this.TryQueryActingUserId(out var actingUserId))
            {
                return ActingUserMissing(classKind, UpdateOperation);
            }

            foreach (var thing in things)
            {
                this.ResolveService(thing).AssignManagedValuesOnUpdate(thing, actingUserId);
            }

            foreach (var thing in things)
            {
                var prepared = await this.ResolveService(thing).PrepareUpdateAsync(thing, transaction, cancellationToken);

                if (prepared.IsError)
                {
                    return prepared.Errors;
                }
            }

            var containmentErrors = await this.CheckContainmentAsync(things, transaction, cancellationToken);

            if (containmentErrors.Count > 0)
            {
                return containmentErrors;
            }

            var stored = await this.ThingRepository.ReadClassKindsAsync(transaction, [.. things.Select(thing => thing.Id)], cancellationToken);
            HashSet<(Guid Id, string ClassKind)> storedThings = [.. stored];

            string[] missing =
            [
                .. things.Select(thing => (thing.Id, this.ResolveService(thing).ClassKind))
                    .Where(identity => !storedThings.Contains(identity))
                    .Select(identity => $"{identity.ClassKind} {identity.Id}")
            ];

            if (missing.Length > 0)
            {
                return Error.NotFound(NotFoundCode, $"The data store holds no {string.Join(", ", missing)}");
            }

            List<IThing> updated = [];

            foreach (var thing in things)
            {
                var result = await this.ResolveService(thing).StoreUpdateAsync(thing, transaction, cancellationToken);

                if (result.IsError)
                {
                    return result.Errors;
                }

                updated.Add(result.Value);
            }

            await this.ApplyOppositeCollectionsAsync(updated, transaction, cancellationToken);

            return updated;
        }

        /// <summary>
        /// Replaces, in the objects that a create or an update wrote, every collection stored through its opposite reference with the list the data
        /// store holds, through the service of each class among them, called once per class with the objects of that class in request order. Such
        /// a collection is never written from its own side, so the list an object of the request carries can omit a stored object or name one whose
        /// opposite reference names another object or none. It runs after every write of the operation, because those lists depend on the objects
        /// the same request writes: an object written later in the request can be the one whose opposite reference fills the list.
        /// </summary>
        /// <param name="written">The objects the operation wrote, in request order.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when every written object holds the stored collections.</returns>
        private async Task ApplyOppositeCollectionsAsync(IReadOnlyList<IThing> written, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            foreach (var classThings in written.GroupBy(this.ResolveService))
            {
                await classThings.Key.ApplyOppositeCollectionsAsync([.. classThings], transaction, cancellationToken);
            }
        }

        /// <summary>
        /// Deletes objects inside the transaction of the operation: every identifier must name a stored object of the class kind of the service
        /// whose operation was called, and each object is deleted by that service.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, to which the delete is limited.</param>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error naming every identifier that names no stored object of <paramref name="classKind"/>; or the errors
        /// of the deletion, including the data-store error of a delete the database refuses.
        /// </returns>
        private async Task<ErrorOr<Deleted>> DeleteThingsAsync(string classKind, IReadOnlyList<Guid> ids, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            var stored = await this.ThingRepository.ReadClassKindsAsync(transaction, ids, cancellationToken);

            HashSet<Guid> deletableIds =
            [
                .. stored.Where(row => string.Equals(row.ClassKind, classKind, StringComparison.Ordinal)).Select(row => row.Id)
            ];

            Guid[] missing = [.. ids.Where(id => !deletableIds.Contains(id)).Distinct()];

            if (missing.Length > 0)
            {
                return Error.NotFound(NotFoundCode, $"The data store holds no {classKind} with the identifiers {string.Join(", ", missing)}");
            }

            var service = this.ResolveService(classKind);

            foreach (var id in deletableIds)
            {
                var deleted = await service.DeleteThingAsync(id, transaction, cancellationToken);

                if (deleted.IsError)
                {
                    return deleted.Errors;
                }
            }

            return Result.Deleted;
        }

        /// <summary>
        /// Checks the containment of the objects of a request: every owner and part they name exists in the request, as an object of the declared
        /// class or of one of its subclasses, or in the data store; an object of the request that requires an owner references one; and a part an
        /// object of the request lists, of the request or only stored, references that object as its owner, when it references an owner.
        /// </summary>
        /// <param name="things">The objects of the request, created or updated.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// One error per object of the request without its required owner, then per part of the request whose owner reference names another object
        /// than the object that lists it, then, for each declared class kind read from the data store, per unknown identifier and per stored part
        /// whose owner reference names another object than the object that lists it; an empty list when containment holds.
        /// </returns>
        private async Task<List<Error>> CheckContainmentAsync(IReadOnlyList<IThing> things, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var idsByClassKind = CreateIdsByClassKind();
            List<ContainmentEntry> entries = [.. things.Select(thing => this.CollectContainment(thing, idsByClassKind))];
            var entriesById = entries.ToLookup(entry => entry.Thing.Id);
            Dictionary<string, IReadOnlyCollection<string>> concreteClassKindsByDeclaredClassKind = new(StringComparer.Ordinal);
            List<Error> errors = [.. CheckRequiredOwners(entries)];

            errors.AddRange(this.CheckOwnerReferences(entries, entriesById, concreteClassKindsByDeclaredClassKind));

            foreach (var (classKind, remainingIds) in idsByClassKind
                         .Select(classKindIds => (classKindIds.Key, RemainingIds: classKindIds.Value
                             .Where(id => !entriesById[id].Any(entry => this.IsOfClassKind(entry, classKindIds.Key, concreteClassKindsByDeclaredClassKind)))
                             .ToArray()))
                         .Where(classKindIds => classKindIds.RemainingIds.Length > 0))
            {
                var stored = await this.ThingRepository.ReadByTypeAsync(transaction, classKind, remainingIds, cancellationToken);
                HashSet<Guid> storedIds = [.. stored.Select(thing => thing.Id)];

                errors.AddRange(remainingIds.Where(id => !storedIds.Contains(id))
                    .Select(id => Error.Validation("thing.reference.unknown", $"No {classKind} with identifier {id} exists in the request or in the data store")));

                errors.AddRange(this.CheckStoredOwnerReferences(entries, classKind, stored));
            }

            return errors;
        }

        /// <summary>
        /// Collects, through the service of its class, the owners and the parts an object names, calling each collecting member of the service
        /// once, and adds them to the identifiers of the request.
        /// </summary>
        /// <param name="thing">The object of the request.</param>
        /// <param name="idsByClassKind">The identifiers of the request, by the class kind of their declared type; it receives those of the object.</param>
        /// <returns>The <see cref="ContainmentEntry"/> of <paramref name="thing"/>.</returns>
        private ContainmentEntry CollectContainment(IThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
            var service = this.ResolveService(thing);
            var ownerIdsByClassKind = CreateIdsByClassKind();
            var partIdsByClassKind = CreateIdsByClassKind();

            service.CollectOwnerIds(thing, ownerIdsByClassKind);
            service.CollectPartIds(thing, partIdsByClassKind);

            foreach (var (classKind, collectedId) in ownerIdsByClassKind.Concat(partIdsByClassKind)
                         .SelectMany(classKindIds => classKindIds.Value.Select(id => (classKindIds.Key, id))))
            {
                idsByClassKind.AddId(classKind, collectedId);
            }

            return new ContainmentEntry(thing, service, [.. ownerIdsByClassKind.Values.SelectMany(ids => ids)], partIdsByClassKind);
        }

        /// <summary>
        /// Collects, through the service of its class, the owners that a stored part references, so that they are compared with the object that
        /// lists it. Its own parts are not collected.
        /// </summary>
        /// <param name="storedPart">The stored object listed as a part by an object of the request.</param>
        /// <returns>The <see cref="ContainmentEntry"/> of <paramref name="storedPart"/>, with no part identifiers.</returns>
        private ContainmentEntry CollectStoredPart(IThing storedPart)
        {
            var service = this.ResolveService(storedPart);
            var ownerIdsByClassKind = CreateIdsByClassKind();

            service.CollectOwnerIds(storedPart, ownerIdsByClassKind);

            return new ContainmentEntry(storedPart, service, [.. ownerIdsByClassKind.Values.SelectMany(ids => ids)], CreateIdsByClassKind());
        }

        /// <summary>
        /// Checks that an object of the request listed as a part by another object of the request references that object as its owner, when it
        /// references an owner. A part counts only when it is an object of the declared class of the listing property or of one of its subclasses.
        /// </summary>
        /// <param name="entries">The containment entries of the objects of the request, in request order.</param>
        /// <param name="entriesById">The containment entries of the objects of the request, by identifier.</param>
        /// <param name="concreteClassKindsByDeclaredClassKind">
        /// The concrete class kinds of each declared class kind queried so far in the operation; it receives those queried here.
        /// </param>
        /// <returns>
        /// One <c>thing.owner.mismatch</c> error per part whose owner reference names another object than the object that lists it, ordered by the
        /// listing object, then by the collected part identifiers.
        /// </returns>
        private IEnumerable<Error> CheckOwnerReferences(IReadOnlyList<ContainmentEntry> entries, ILookup<Guid, ContainmentEntry> entriesById,
            Dictionary<string, IReadOnlyCollection<string>> concreteClassKindsByDeclaredClassKind)
        {
            return entries.SelectMany(listing => CheckPartOwners(listing, listing.PartIdsByClassKind
                .SelectMany(classKindIds => classKindIds.Value.SelectMany(partId => entriesById[partId])
                    .Where(part => this.IsOfClassKind(part, classKindIds.Key, concreteClassKindsByDeclaredClassKind)))));
        }

        /// <summary>
        /// Checks that a stored object, which an object of the request lists as a part under a declared class kind and which is not an object of
        /// the request, references that object as its owner, when it references an owner. The stored objects are those already read for the
        /// declared class kind, so nothing more is read.
        /// </summary>
        /// <param name="entries">The containment entries of the objects of the request, in request order.</param>
        /// <param name="declaredClassKind">The declared class kind under which the stored objects were read.</param>
        /// <param name="stored">The stored objects read for <paramref name="declaredClassKind"/>.</param>
        /// <returns>
        /// One <c>thing.owner.mismatch</c> error per stored part whose owner reference names another object than the object that lists it, ordered by
        /// the listing object, then by the collected part identifiers.
        /// </returns>
        private IEnumerable<Error> CheckStoredOwnerReferences(IReadOnlyList<ContainmentEntry> entries, string declaredClassKind, IReadOnlyList<IThing> stored)
        {
            List<(ContainmentEntry Listing, HashSet<Guid> PartIds)> listings =
            [
                .. entries.Select(listing => (Listing: listing, PartIds: listing.PartIdsByClassKind.GetValueOrDefault(declaredClassKind)))
                    .Where(listingParts => listingParts.PartIds != null)
            ];

            var storedPartsById = stored.Where(thing => listings.Exists(listingParts => listingParts.PartIds.Contains(thing.Id)))
                .Select(this.CollectStoredPart)
                .ToLookup(part => part.Thing.Id);

            return listings.SelectMany(listingParts => CheckPartOwners(listingParts.Listing, listingParts.PartIds.SelectMany(partId => storedPartsById[partId])));
        }

        /// <summary>
        /// Tells whether an object of the request is an object of a declared class or of one of its subclasses. The concrete class kinds of a
        /// declared class kind are queried from <see cref="IThingRepository"/> once per operation.
        /// </summary>
        /// <param name="entry">The containment entry of the object of the request.</param>
        /// <param name="declaredClassKind">The class kind of the declared type.</param>
        /// <param name="concreteClassKindsByDeclaredClassKind">
        /// The concrete class kinds of each declared class kind queried so far in the operation; it receives those of
        /// <paramref name="declaredClassKind"/> when they are queried here.
        /// </param>
        /// <returns><see langword="true"/> when the class kind of the object is one of the concrete class kinds of <paramref name="declaredClassKind"/>.</returns>
        private bool IsOfClassKind(ContainmentEntry entry, string declaredClassKind,
            Dictionary<string, IReadOnlyCollection<string>> concreteClassKindsByDeclaredClassKind)
        {
            if (!concreteClassKindsByDeclaredClassKind.TryGetValue(declaredClassKind, out var concreteClassKinds))
            {
                concreteClassKinds = this.ThingRepository.QueryConcreteClassKinds(declaredClassKind);
                concreteClassKindsByDeclaredClassKind[declaredClassKind] = concreteClassKinds;
            }

            return concreteClassKinds.Contains(entry.Service.ClassKind, StringComparer.Ordinal);
        }

        /// <summary>
        /// Resolves, through <see cref="IThingServiceProvider"/>, the service that handles an object: the service of its own class, from the exact
        /// runtime type of the object.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <returns>The <see cref="IThingService"/> of the class of <paramref name="thing"/>.</returns>
        private IThingService ResolveService(IThing thing)
        {
            return this.ThingServiceProvider.Resolve(thing);
        }

        /// <summary>
        /// Resolves, through <see cref="IThingServiceProvider"/>, the service that handles the objects of a class kind.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a concrete class.</param>
        /// <returns>The <see cref="IThingService"/> of the class kind.</returns>
        private IThingService ResolveService(string classKind)
        {
            return this.ThingServiceProvider.Resolve(classKind);
        }

        /// <summary>
        /// Queries the acting user of the unit of work.
        /// </summary>
        /// <param name="actingUserId">The identifier of the acting user, or <see cref="Guid.Empty"/> when none is recorded.</param>
        /// <returns><see langword="true"/> when an acting user is recorded.</returns>
        private bool TryQueryActingUserId(out Guid actingUserId)
        {
            try
            {
                actingUserId = this.ManagedValueProvider.QueryActingUserId();

                return true;
            }
            catch (InvalidOperationException)
            {
                actingUserId = Guid.Empty;

                return false;
            }
        }

        /// <summary>
        /// Runs an operation in one transaction and logs its outcome once it is settled.
        /// </summary>
        /// <typeparam name="TResult">The type of the result of the operation.</typeparam>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="operation">The name of the operation.</param>
        /// <param name="mode">The <see cref="TransactionMode"/> of the operation.</param>
        /// <param name="action">The work of the operation, inside the transaction.</param>
        /// <param name="countThings">Gives the count of objects of a successful result, for the log.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The result of the operation, or its errors.</returns>
        private async Task<ErrorOr<TResult>> ExecuteAsync<TResult>(string classKind, string operation, TransactionMode mode,
            Func<IDataStoreTransaction, Task<ErrorOr<TResult>>> action, Func<TResult, int> countThings, CancellationToken cancellationToken)
        {
            var result = await this.RunInTransactionAsync(classKind, operation, mode, action, cancellationToken);

            if (result.IsError)
            {
                this.LogFailure(classKind, operation, result.Errors);
            }
            else if (this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation("{Operation} of {ClassKind} completed with {ThingCount} objects", operation, classKind, countThings(result.Value));
            }

            return result;
        }

        /// <summary>
        /// Logs the errors of a failed operation once: at <see cref="LogLevel.Error"/> when one of them is <see cref="ErrorType.Unexpected"/>, and at
        /// <see cref="LogLevel.Warning"/> otherwise.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="operation">The name of the operation.</param>
        /// <param name="errors">The errors of the operation.</param>
        private void LogFailure(string classKind, string operation, List<Error> errors)
        {
            var level = errors.Exists(error => error.Type == ErrorType.Unexpected) ? LogLevel.Error : LogLevel.Warning;

            if (!this.Logger.IsEnabled(level))
            {
                return;
            }

            var description = string.Join("; ", errors.Select(error => $"{error.Code}: {error.Description}"));

            if (level == LogLevel.Error)
            {
                this.Logger.LogError(FailedTemplate, operation, classKind, description);
            }
            else
            {
                this.Logger.LogWarning(FailedTemplate, operation, classKind, description);
            }
        }

        /// <summary>
        /// Opens the transaction of an operation, runs its work, and commits on success or rolls back on any error. An error that the commit
        /// returns is the result of the operation. After an exception the transaction is rolled back with <see cref="CancellationToken.None"/>, so
        /// that the cancellation that stopped the operation does not stop its rollback; when that rollback throws, its failure is logged at
        /// <see cref="LogLevel.Error"/>, and the original exception is still logged, unless it is an <see cref="OperationCanceledException"/>, and
        /// rethrown, never replaced.
        /// </summary>
        /// <typeparam name="TResult">The type of the result of the operation.</typeparam>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="operation">The name of the operation.</param>
        /// <param name="mode">The <see cref="TransactionMode"/> of the operation.</param>
        /// <param name="action">The work of the operation, inside the transaction.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The result of the operation, or its errors.</returns>
        /// <exception cref="InvalidOperationException">A transaction is already open in the scope: operations do not nest.</exception>
        private async Task<ErrorOr<TResult>> RunInTransactionAsync<TResult>(string classKind, string operation, TransactionMode mode,
            Func<IDataStoreTransaction, Task<ErrorOr<TResult>>> action, CancellationToken cancellationToken)
        {
            await using var scope = await this.DatabaseHandler.BeginTransactionAsync(mode, cancellationToken);

            try
            {
                var result = await action(scope.Transaction);

                if (result.IsError)
                {
                    await scope.RollbackAsync(cancellationToken);

                    return result;
                }

                var committed = await scope.CommitAsync(cancellationToken);

                if (committed.IsError)
                {
                    return committed.Errors;
                }

                return result;
            }
            catch (Exception exception)
            {
                try
                {
                    await scope.RollbackAsync(CancellationToken.None);
                }
                catch (Exception rollbackException)
                {
                    if (this.Logger.IsEnabled(LogLevel.Error))
                    {
                        this.Logger.LogError(rollbackException, "{Operation} of {ClassKind} failed to roll back after an exception", operation, classKind);
                    }
                }

                if (exception is not OperationCanceledException && this.Logger.IsEnabled(LogLevel.Error))
                {
                    this.Logger.LogError(exception, "{Operation} of {ClassKind} failed unexpectedly", operation, classKind);
                }

                throw;
            }
        }

        /// <summary>
        /// The containment of one object of a request, or of a stored part one lists, as the service of its class collects it.
        /// </summary>
        /// <param name="Thing">The object of the request, or the stored part.</param>
        /// <param name="Service">The <see cref="IThingService"/> of the class of <paramref name="Thing"/>.</param>
        /// <param name="OwnerIds">The identifiers of the owners <paramref name="Thing"/> references, of whatever class kind.</param>
        /// <param name="PartIdsByClassKind">
        /// The identifiers of the parts <paramref name="Thing"/> lists, by the class kind of their declared type; empty for a stored part.
        /// </param>
        private readonly record struct ContainmentEntry(IThing Thing, IThingService Service, HashSet<Guid> OwnerIds,
            Dictionary<string, HashSet<Guid>> PartIdsByClassKind);
    }
}
