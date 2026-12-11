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
    /// includes, the after-read check, the delete dispatch and the operation log. It reaches a class only through the <see cref="IThingService"/>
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
        /// <param name="databaseHandler">The handler that opens or joins the transaction of each operation.</param>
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
        /// Gets the handler that opens or joins the transaction of each operation.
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
        /// <returns>The objects created, the created parts included, or the errors of the creation, in which case nothing is written.</returns>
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
        /// <returns>The objects updated, or the errors of the update, in which case nothing is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateAsync(string classKind, IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(things);

            return this.ExecuteAsync(classKind, UpdateOperation, TransactionMode.ReadWrite,
                transaction => this.UpdateThingsAsync(classKind, things, transaction, cancellationToken), updated => updated.Count, cancellationToken);
        }

        /// <summary>
        /// Deletes the objects that have the specified identifiers, whatever their classes, in one read-write transaction; the database removes the
        /// objects they contain.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, as logged and named in error descriptions.</param>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Deleted"/>, or the errors of the deletion, in which case nothing is deleted.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> is null.</exception>
        public Task<ErrorOr<Deleted>> DeleteAsync(string classKind, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);

            return this.ExecuteAsync(classKind, DeleteOperation, TransactionMode.ReadWrite, transaction => this.DeleteThingsAsync(ids, transaction, cancellationToken),
                _ => ids.Count, cancellationToken);
        }

        /// <summary>
        /// Gives the modeled class name of a DTO interface: its name without the leading <c>I</c>.
        /// </summary>
        /// <param name="dtoType">The DTO interface.</param>
        /// <returns>The class kind.</returns>
        private static string QueryClassKind(Type dtoType)
        {
            return dtoType.Name[1..];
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
                    Dictionary<Type, HashSet<Guid>> partIdsByType = [];

                    foreach (var thing in level)
                    {
                        this.ResolveService(thing).CollectPartIds(thing, partIdsByType);
                    }

                    level = await this.ReadUnknownAsync(partIdsByType, knownIds, transaction, cancellationToken);
                    things.AddRange(level);
                }
            }

            if (queryParameter.IncludeReferenced)
            {
                Dictionary<Type, HashSet<Guid>> referencedIdsByType = [];

                foreach (var thing in things)
                {
                    this.ResolveService(thing).CollectReferencedIds(thing, referencedIdsByType);
                }

                things.AddRange(await this.ReadUnknownAsync(referencedIdsByType, knownIds, transaction, cancellationToken));
            }

            return things;
        }

        /// <summary>
        /// Reads, in one batch per type, the collected objects that are not known yet, and records them as known.
        /// </summary>
        /// <param name="idsByType">The collected identifiers, by the DTO interface of their declared type.</param>
        /// <param name="knownIds">The identifiers of the objects already read; it receives those of the objects read here.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read here.</returns>
        private async Task<List<IThing>> ReadUnknownAsync(Dictionary<Type, HashSet<Guid>> idsByType, HashSet<Guid> knownIds, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            List<IThing> read = [];

            foreach (var (dtoType, unknownIds) in idsByType
                         .Select(typeIds => (typeIds.Key, UnknownIds: typeIds.Value.Where(id => !knownIds.Contains(id)).ToArray()))
                         .Where(typeIds => typeIds.UnknownIds.Length > 0))
            {
                var stored = await this.ThingRepository.ReadByTypeAsync(transaction, QueryClassKind(dtoType), unknownIds, cancellationToken);

                read.AddRange(stored.Where(thing => knownIds.Add(thing.Id)));
            }

            return read;
        }

        /// <summary>
        /// Creates objects inside the transaction of the operation, in the order the create is defined: required parts, managed values, before
        /// hooks and validation, containment, existing identifiers, deferred constraints, writes and after hooks.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="requested">The objects to create.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects created, the created parts included, or the errors of the creation.</returns>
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

            var containmentErrors = await this.CheckContainmentAsync(things, true, transaction, cancellationToken);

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

            return created;
        }

        /// <summary>
        /// Updates objects inside the transaction of the operation, in the order the update is defined: managed values, before hooks and
        /// validation, containment, stored identifiers, writes and after hooks.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="things">The new states of the objects.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects updated, or the errors of the update.</returns>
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

            var containmentErrors = await this.CheckContainmentAsync(things, false, transaction, cancellationToken);

            if (containmentErrors.Count > 0)
            {
                return containmentErrors;
            }

            var stored = await this.ThingRepository.ReadClassKindsAsync(transaction, [.. things.Select(thing => thing.Id)], cancellationToken);
            HashSet<(Guid Id, string ClassKind)> storedThings = [.. stored];

            string[] missing =
            [
                .. things.Where(thing => !storedThings.Contains((thing.Id, thing.GetType().Name))).Select(thing => $"{thing.GetType().Name} {thing.Id}")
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

            return updated;
        }

        /// <summary>
        /// Deletes objects inside the transaction of the operation: every identifier must name a stored object, and each object is deleted by the
        /// service of its class.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Deleted"/>, or the errors of the deletion, including the data-store error of a delete the database refuses.</returns>
        private async Task<ErrorOr<Deleted>> DeleteThingsAsync(IReadOnlyList<Guid> ids, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var stored = await this.ThingRepository.ReadClassKindsAsync(transaction, ids, cancellationToken);
            var classKindById = stored.ToDictionary(row => row.Id, row => row.ClassKind);
            Guid[] missing = [.. ids.Where(id => !classKindById.ContainsKey(id))];

            if (missing.Length > 0)
            {
                return Error.NotFound(NotFoundCode, $"No stored object has the identifiers {string.Join(", ", missing)}");
            }

            foreach (var (id, classKind) in classKindById)
            {
                var deleted = await this.ResolveService(classKind).DeleteThingAsync(id, transaction, cancellationToken);

                if (deleted.IsError)
                {
                    return deleted.Errors;
                }
            }

            return Result.Deleted;
        }

        /// <summary>
        /// Checks that every owner and part that the objects of a request name exists in the request or in the data store, and that a new object
        /// that requires an owner has one.
        /// </summary>
        /// <param name="things">The objects of the request.</param>
        /// <param name="isCreate"><see langword="true"/> when the objects are new, so that the owner requirement applies.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>One error per unknown identifier and per object without its required owner; an empty list when containment holds.</returns>
        private async Task<List<Error>> CheckContainmentAsync(IReadOnlyList<IThing> things, bool isCreate, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            Dictionary<Type, HashSet<Guid>> idsByType = [];

            foreach (var thing in things)
            {
                this.ResolveService(thing).CollectPartIds(thing, idsByType);
            }

            HashSet<Guid> partIds = [.. idsByType.Values.SelectMany(ids => ids)];

            foreach (var thing in things)
            {
                this.ResolveService(thing).CollectOwnerIds(thing, idsByType);
            }

            List<Error> errors = [];

            if (isCreate)
            {
                errors.AddRange(things.Where(thing => !partIds.Contains(thing.Id) && this.LacksRequiredOwner(thing))
                    .Select(thing => Error.Validation("thing.owner.missing",
                        $"The new {thing.GetType().Name} {thing.Id} requires an owner, names none and is listed as a part by no object of the request")));
            }

            var requestedById = things.ToLookup(thing => thing.Id);

            foreach (var (dtoType, remainingIds) in idsByType
                         .Select(typeIds => (typeIds.Key, RemainingIds: typeIds.Value.Where(id => !requestedById[id].Any(typeIds.Key.IsInstanceOfType)).ToArray()))
                         .Where(typeIds => typeIds.RemainingIds.Length > 0))
            {
                var typeClassKind = QueryClassKind(dtoType);
                var stored = await this.ThingRepository.ReadByTypeAsync(transaction, typeClassKind, remainingIds, cancellationToken);
                HashSet<Guid> storedIds = [.. stored.Select(thing => thing.Id)];

                errors.AddRange(remainingIds.Where(id => !storedIds.Contains(id))
                    .Select(id => Error.Validation("thing.reference.unknown", $"No {typeClassKind} with identifier {id} exists in the request or in the data store")));
            }

            return errors;
        }

        /// <summary>
        /// Queries whether an object is of a class that requires an owner and references none.
        /// </summary>
        /// <param name="thing">The object of the request.</param>
        /// <returns><see langword="true"/> when the class requires an owner and the object names none.</returns>
        private bool LacksRequiredOwner(IThing thing)
        {
            var service = this.ResolveService(thing);

            if (!service.RequiresOwner)
            {
                return false;
            }

            Dictionary<Type, HashSet<Guid>> ownerIdsByType = [];

            service.CollectOwnerIds(thing, ownerIdsByType);

            return ownerIdsByType.Count == 0;
        }

        /// <summary>
        /// Resolves the service that handles an object: the service of its own class, named by its DTO class.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <returns>The <see cref="IThingService"/> of the class of <paramref name="thing"/>.</returns>
        private IThingService ResolveService(IThing thing)
        {
            return this.ResolveService(thing.GetType().Name);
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
        /// Runs an operation in one transaction and logs its outcome when the operation owns that transaction.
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
            var (result, isOwner) = await this.RunInTransactionAsync(classKind, operation, mode, action, cancellationToken);

            if (!isOwner)
            {
                return result;
            }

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
        /// Opens or joins the transaction of an operation, runs its work, and commits on success or rolls back on any error. An error that the commit
        /// returns is the result of the operation.
        /// </summary>
        /// <typeparam name="TResult">The type of the result of the operation.</typeparam>
        /// <param name="classKind">The class kind of the service whose operation was called.</param>
        /// <param name="operation">The name of the operation.</param>
        /// <param name="mode">The <see cref="TransactionMode"/> of the operation.</param>
        /// <param name="action">The work of the operation, inside the transaction.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The result of the operation or its errors, and whether the operation owned its transaction.</returns>
        private async Task<(ErrorOr<TResult> Result, bool IsOwner)> RunInTransactionAsync<TResult>(string classKind, string operation, TransactionMode mode,
            Func<IDataStoreTransaction, Task<ErrorOr<TResult>>> action, CancellationToken cancellationToken)
        {
            await using var scope = await this.DatabaseHandler.BeginTransactionAsync(mode, cancellationToken);

            try
            {
                var result = await action(scope.Transaction);

                if (result.IsError)
                {
                    await scope.RollbackAsync(cancellationToken);

                    return (result, scope.IsOwner);
                }

                var committed = await scope.CommitAsync(cancellationToken);

                if (committed.IsError)
                {
                    return (committed.Errors, scope.IsOwner);
                }

                return (result, scope.IsOwner);
            }
            catch (Exception exception)
            {
                await scope.RollbackAsync(cancellationToken);

                if (scope.IsOwner && exception is not OperationCanceledException && this.Logger.IsEnabled(LogLevel.Error))
                {
                    this.Logger.LogError(exception, "{Operation} of {ClassKind} failed unexpectedly", operation, classKind);
                }

                throw;
            }
        }
    }
}
