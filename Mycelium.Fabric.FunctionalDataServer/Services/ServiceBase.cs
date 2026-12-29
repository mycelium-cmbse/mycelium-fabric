// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceBase.cs" company="Starion Group S.A.">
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

    using FluentValidation;

    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    /// <summary>
    /// Implements the per-class steps of the generated services: the reads of the objects of its class through its data access object, the
    /// validation, the writes and the hooks, and the <see cref="IThingService"/> members through which the objects of its class are handled. The
    /// generated services describe their class through the members they override: the class kind, the owner requirement, the owner, part and
    /// reference identifiers, the owner step, the required parts and the managed values. Every operation is run by the
    /// <see cref="IThingChangeProcessor"/>, which owns its transaction and everything that crosses classes, except the owner step: the generated
    /// overrides of <see cref="ValidateOwnersAsync"/>, and not this base, are the one place where a service reaches the service of another class,
    /// that of the owner. This base names no model class or property.
    /// </summary>
    /// <typeparam name="TThing">The DTO interface of the model class the service is for.</typeparam>
    public abstract class ServiceBase<TThing> : IBaseService<TThing>, IThingService<TThing> where TThing : class, IThing
    {
        /// <summary>
        /// The name of the read by identifier, as logged.
        /// </summary>
        private const string ReadByIdOperation = "ReadById";

        /// <summary>
        /// The name of the read by several identifiers, as logged.
        /// </summary>
        private const string ReadByIdsOperation = "ReadByIds";

        /// <summary>
        /// The name of the read of every object, as logged.
        /// </summary>
        private const string ReadAllOperation = "ReadAll";

        /// <summary>
        /// The name of the read by index, as logged.
        /// </summary>
        private const string ReadByIndexOperation = "ReadByIndex";

        /// <summary>
        /// Initializes a new instance of the <see cref="ServiceBase{TThing}"/> class.
        /// </summary>
        /// <param name="dao">The data access object of the class.</param>
        /// <param name="validator">The validator of the class.</param>
        /// <param name="thingChangeProcessor">The processor that runs every operation and everything of it that crosses classes.</param>
        /// <param name="logger">The logger of the service.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        protected ServiceBase(IDao<TThing> dao, IValidator<TThing> validator, IThingChangeProcessor thingChangeProcessor, ILogger logger)
        {
            this.Dao = dao ?? throw new ArgumentNullException(nameof(dao));
            this.Validator = validator ?? throw new ArgumentNullException(nameof(validator));
            this.ThingChangeProcessor = thingChangeProcessor ?? throw new ArgumentNullException(nameof(thingChangeProcessor));
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the logger of the service, through which a handwritten partial of a generated service logs as well.
        /// </summary>
        protected ILogger Logger { get; }

        /// <summary>
        /// Gets the class kind of the service: the modeled name of the concrete class it is for, which every generated concrete service supplies.
        /// </summary>
        protected abstract string ClassKind { get; }

        /// <summary>
        /// Gets a value indicating whether an object of the class must have an owner, on create and on update; <see langword="false"/> in this base.
        /// </summary>
        protected virtual bool RequiresOwner => false;

        /// <summary>
        /// Gets the completed result of a hook that succeeds.
        /// </summary>
        private static Task<ErrorOr<Success>> SucceededHook => Task.FromResult<ErrorOr<Success>>(Result.Success);

        /// <summary>
        /// Gets the data access object of the class.
        /// </summary>
        private IDao<TThing> Dao { get; }

        /// <summary>
        /// Gets the validator of the class.
        /// </summary>
        private IValidator<TThing> Validator { get; }

        /// <summary>
        /// Gets the processor that runs every operation and everything of it that crosses classes.
        /// </summary>
        private IThingChangeProcessor ThingChangeProcessor { get; }

        /// <summary>
        /// Gets the class kind of the objects the service handles: the modeled name of the concrete class it is for.
        /// </summary>
        string IThingService.ClassKind => this.ClassKind;

        /// <summary>
        /// Gets a value indicating whether an object of the class must have an owner, on create and on update.
        /// </summary>
        bool IThingService.RequiresOwner => this.RequiresOwner;

        /// <summary>
        /// Reads the object of the class of this service that has the specified identifier, with the objects that <paramref name="queryParameter"/>
        /// requests; an object of another class is not read.
        /// </summary>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects read, a not-found error naming the class kind and <paramref name="id"/> when no object of the class has it, or the errors of
        /// a hook.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIdAsync(Guid id, QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            return this.ReadAsync(ReadByIdOperation, queryParameter, async transaction =>
            {
                var stored = await this.ReadStoredAsync(id, transaction, cancellationToken);

                return stored.IsError ? stored.Errors : ErrorOrFactory.From<IReadOnlyList<IThing>>([stored.Value]);
            }, cancellationToken);
        }

        /// <summary>
        /// Reads the objects of the class of this service that have the specified identifiers, with the objects that <paramref name="queryParameter"/>
        /// requests. It serves the server's internal business: an identifier with no object of the class, including that of an object of another
        /// class, is logged as a warning once per call and the objects found are returned.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read, or the errors of a hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> or <paramref name="queryParameter"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIdsAsync(IReadOnlyList<Guid> ids, QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);

            return this.ReadAsync(ReadByIdsOperation, queryParameter, async transaction =>
            {
                var things = await this.Dao.ReadByIdsAsync(transaction, ids, cancellationToken);

                this.LogMissingIdentifiers(ids, things);

                return ErrorOrFactory.From<IReadOnlyList<IThing>>(things);
            }, cancellationToken);
        }

        /// <summary>
        /// Reads every object of the class of this service, with the objects that <paramref name="queryParameter"/> requests.
        /// </summary>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read, or the errors of a hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadAllAsync(QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            return this.ReadAsync(ReadAllOperation, queryParameter, async transaction =>
            {
                var things = await this.Dao.ReadAllAsync(transaction, cancellationToken);

                return ErrorOrFactory.From<IReadOnlyList<IThing>>(things);
            }, cancellationToken);
        }

        /// <summary>
        /// Reads every object of the class of this service whose index has the specified value, with the objects that
        /// <paramref name="queryParameter"/> requests.
        /// </summary>
        /// <param name="indexName">The modeled name of the index property.</param>
        /// <param name="value">The searched value.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read, a validation error when the class has no index of that name, or the errors of a hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="indexName"/>, <paramref name="value"/> or <paramref name="queryParameter"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIndexAsync(string indexName, string value, QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(indexName);
            ArgumentNullException.ThrowIfNull(value);

            return this.ReadAsync(ReadByIndexOperation, queryParameter, async transaction =>
            {
                if (!this.Dao.HasIndex(indexName))
                {
                    return Error.Validation("index.unknown", $"The class {this.ClassKind} has no index named '{indexName}'");
                }

                var things = await this.Dao.ReadByIndexAsync(transaction, indexName, value, cancellationToken);

                return ErrorOrFactory.From<IReadOnlyList<IThing>>(things);
            }, cancellationToken);
        }

        /// <summary>
        /// Creates the specified objects, which can be of different classes, with the required parts the server creates for them.
        /// </summary>
        /// <param name="things">The objects to create.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects created, the created parts included, which list in their collections stored through their opposite what the data store
        /// holds; or the errors of the creation, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            return this.ThingChangeProcessor.CreateAsync(this.ClassKind, things, cancellationToken);
        }

        /// <summary>
        /// Updates the specified objects, which can be of different classes.
        /// </summary>
        /// <param name="things">The new states of the objects, each identified by its <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects updated, which list in their collections stored through their opposite what the data store holds; or the errors of the
        /// update, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            return this.ThingChangeProcessor.UpdateAsync(this.ClassKind, things, cancellationToken);
        }

        /// <summary>
        /// Deletes the objects of the class of this service that have the specified identifiers; the database removes the objects they contain,
        /// of whatever class.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error naming every identifier that names no stored object of the class of this service, including that
        /// of an object of another class, in which case nothing is deleted; or the errors of the deletion, in which case nothing is deleted.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> is null.</exception>
        public Task<ErrorOr<Deleted>> DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            return this.ThingChangeProcessor.DeleteAsync(this.ClassKind, ids, cancellationToken);
        }

        /// <summary>
        /// Collects the identifiers of the composite owners that an object references.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the owners.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.CollectOwnerIds(IThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
            this.CollectOwnerIds(this.Cast(thing), idsByClassKind);
        }

        /// <summary>
        /// Collects the identifiers of the parts that an object contains.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the parts.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.CollectPartIds(IThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
            this.CollectPartIds(this.Cast(thing), idsByClassKind);
        }

        /// <summary>
        /// Collects the identifiers of the objects that an object references without owning or being owned by them.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the references.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.CollectReferencedIds(IThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
            this.CollectReferencedIds(this.Cast(thing), idsByClassKind);
        }

        /// <summary>
        /// Creates the required parts that an object lacks and that the server can create, and assigns their identifiers to the object.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <returns>The parts created, or an empty list.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        IReadOnlyList<IThing> IThingService.CreateRequiredParts(IThing thing)
        {
            return this.CreateRequiredParts(this.Cast(thing));
        }

        /// <summary>
        /// Assigns to a new object the managed values that the server sets on creation.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="actingUserId">The identifier of the acting user.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.AssignManagedValuesOnCreate(IThing thing, Guid actingUserId)
        {
            this.AssignManagedValuesOnCreate(this.Cast(thing), actingUserId);
        }

        /// <summary>
        /// Assigns to an updated object the managed values that the server sets on update.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="actingUserId">The identifier of the acting user.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.AssignManagedValuesOnUpdate(IThing thing, Guid actingUserId)
        {
            this.AssignManagedValuesOnUpdate(this.Cast(thing), actingUserId);
        }

        /// <summary>
        /// Runs the before-create hook on a new object, then validates it.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        async Task<ErrorOr<Success>> IThingService.PrepareCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var typedThing = this.Cast(thing);
            var hook = await this.OnBeforeCreateAsync(typedThing, transaction, cancellationToken);

            return hook.IsError ? hook : await this.ValidateAsync(typedThing, cancellationToken);
        }

        /// <summary>
        /// Runs the before-update hook on an updated object, then validates it.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        async Task<ErrorOr<Success>> IThingService.PrepareUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var typedThing = this.Cast(thing);
            var hook = await this.OnBeforeUpdateAsync(typedThing, transaction, cancellationToken);

            return hook.IsError ? hook : await this.ValidateAsync(typedThing, cancellationToken);
        }

        /// <summary>
        /// Stores a new object through the data access object of the class, then runs the after-create hook; a data-store error that the data access
        /// object returns ends the step before the hook.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or the data-store error of the write or the errors of the hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        async Task<ErrorOr<IThing>> IThingService.StoreCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var created = await this.Dao.CreateAsync(transaction, this.Cast(thing), cancellationToken);

            if (created.IsError)
            {
                return created.Errors;
            }

            var hook = await this.OnAfterCreateAsync(created.Value, transaction, cancellationToken);

            return hook.IsError ? hook.Errors : created.Value.ToErrorOr<IThing>();
        }

        /// <summary>
        /// Stores the new state of an object through the data access object of the class, then runs the after-update hook; a data-store error that
        /// the data access object returns ends the step before the hook.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored object; the data-store error of the write, which is a not-found error when no object of the class has its identifier; or the
        /// errors of the hook.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        async Task<ErrorOr<IThing>> IThingService.StoreUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var updated = await this.Dao.UpdateAsync(transaction, this.Cast(thing), cancellationToken);

            if (updated.IsError)
            {
                return updated.Errors;
            }

            var hook = await this.OnAfterUpdateAsync(updated.Value, transaction, cancellationToken);

            return hook.IsError ? hook.Errors : updated.Value.ToErrorOr<IThing>();
        }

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
        Task IThingService.ApplyOppositeCollectionsAsync(IReadOnlyList<IThing> things, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(things);

            TThing[] typedThings = [.. things.Select(this.Cast)];

            return this.Dao.ApplyOppositeCollectionsAsync(transaction, typedThings, cancellationToken);
        }

        /// <summary>
        /// Runs the before-delete hook, deletes the object through the data access object of the class, then runs the after-delete hook; a
        /// data-store error that the data access object returns ends the step before the after-delete hook.
        /// </summary>
        /// <param name="id">The identifier of the object to delete, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Deleted"/>, or the errors of a hook or the data-store error of the delete.</returns>
        async Task<ErrorOr<Deleted>> IThingService.DeleteThingAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var before = await this.OnBeforeDeleteAsync(id, transaction, cancellationToken);

            if (before.IsError)
            {
                return before.Errors;
            }

            // An object that the delete of its owner already removed in this transaction is deleted as well, so a false result is not consulted.
            var deleted = await this.Dao.DeleteAsync(transaction, id, cancellationToken);

            if (deleted.IsError)
            {
                return deleted.Errors;
            }

            var after = await this.OnAfterDeleteAsync(id, transaction, cancellationToken);

            return after.IsError ? after.Errors : Result.Deleted;
        }

        /// <summary>
        /// Runs the after-read hook on an object that a read returns.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors of the hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        Task<ErrorOr<Success>> IThingService.CheckReadAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return this.OnAfterReadAsync(this.Cast(thing), transaction, cancellationToken);
        }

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
        async Task<ErrorOr<IThing>> IThingService.ReadThingAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var stored = await this.ReadStoredAsync(id, transaction, cancellationToken);

            if (stored.IsError)
            {
                return stored.Errors;
            }

            var hook = await this.OnAfterReadAsync(stored.Value, transaction, cancellationToken);

            return hook.IsError ? hook.Errors : stored.Value.ToErrorOr<IThing>();
        }

        /// <summary>
        /// Validates that a chain of identifiers names the owners of a stored object, from its direct owner outwards.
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
        Task<ErrorOr<Success>> IThingService.ValidateOwnersAsync(IThing thing, ReadOnlyMemory<Guid> ownerIds, IThingServiceProvider thingServiceProvider,
            IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return this.ValidateOwnersAsync(this.Cast(thing), ownerIds, thingServiceProvider, transaction, cancellationToken);
        }

        /// <summary>
        /// Collects the identifiers of the composite owners that an object references; this base implementation adds nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the owners.</param>
        protected virtual void CollectOwnerIds(TThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
        }

        /// <summary>
        /// Collects the identifiers of the parts that an object contains; this base implementation adds nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the parts.</param>
        protected virtual void CollectPartIds(TThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
        }

        /// <summary>
        /// Collects the identifiers of the objects that an object references without owning or being owned by them; this base implementation adds
        /// nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type; it receives the references.</param>
        protected virtual void CollectReferencedIds(TThing thing, Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
        }

        /// <summary>
        /// Creates the required parts that an object lacks and that the server can create; this base implementation creates none.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <returns>The parts created; an empty list in this base.</returns>
        protected virtual IReadOnlyList<IThing> CreateRequiredParts(TThing thing)
        {
            return [];
        }

        /// <summary>
        /// Assigns to a new object the managed values that the server sets on creation; this base implementation assigns nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="actingUserId">The identifier of the acting user.</param>
        protected virtual void AssignManagedValuesOnCreate(TThing thing, Guid actingUserId)
        {
        }

        /// <summary>
        /// Assigns to an updated object the managed values that the server sets on update; this base implementation assigns nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="actingUserId">The identifier of the acting user.</param>
        protected virtual void AssignManagedValuesOnUpdate(TThing thing, Guid actingUserId)
        {
        }

        /// <summary>
        /// Validates that a chain of identifiers names the owners of a stored object, from its direct owner outwards; this base implementation reads
        /// no owner and accepts only an empty chain, because an object of a class without an owner reference has no owner that a chain could name.
        /// </summary>
        /// <param name="thing">The stored object.</param>
        /// <param name="ownerIds">The identifiers of the owners, the direct owner of <paramref name="thing"/> last.</param>
        /// <param name="thingServiceProvider">The provider of the service of each owner, which this base implementation does not use.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Success"/> for an empty chain; otherwise the error of <see cref="CreateContainerNotFoundError"/> for the direct owner the chain
        /// names.
        /// </returns>
        protected virtual Task<ErrorOr<Success>> ValidateOwnersAsync(TThing thing, ReadOnlyMemory<Guid> ownerIds, IThingServiceProvider thingServiceProvider,
            IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return Task.FromResult<ErrorOr<Success>>(ownerIds.IsEmpty ? Result.Success : this.CreateContainerNotFoundError(thing, ownerIds.Span[^1]));
        }

        /// <summary>
        /// Creates the error of an object whose owner is not the one a chain names.
        /// </summary>
        /// <param name="thing">The object whose owner is checked.</param>
        /// <param name="ownerId">The identifier the chain names as the owner of <paramref name="thing"/>.</param>
        /// <returns>
        /// The not-found error <see cref="IContainmentChainValidator.ContainerNotFoundCode"/>, naming the class kind and the identifier of
        /// <paramref name="thing"/>, and <paramref name="ownerId"/>.
        /// </returns>
        protected Error CreateContainerNotFoundError(TThing thing, Guid ownerId)
        {
            return Error.NotFound(IContainmentChainValidator.ContainerNotFoundCode, $"The data store holds no {this.ClassKind} {thing.Id} owned by {ownerId}");
        }

        /// <summary>
        /// Runs before a new object is validated and may change it; this base implementation succeeds.
        /// </summary>
        /// <param name="thing">The object to create.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeCreateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Runs after a new object is stored; this base implementation succeeds.
        /// </summary>
        /// <param name="thing">The stored object.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterCreateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Runs before an updated object is validated and may change it; this base implementation succeeds.
        /// </summary>
        /// <param name="thing">The new state of the object.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeUpdateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Runs after the new state of an object is stored; this base implementation succeeds.
        /// </summary>
        /// <param name="thing">The stored object.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterUpdateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Runs before an object is deleted; this base implementation succeeds.
        /// </summary>
        /// <param name="id">The identifier of the object to delete.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeDeleteAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Runs after an object is deleted; this base implementation succeeds.
        /// </summary>
        /// <param name="id">The identifier of the deleted object.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterDeleteAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Runs once before a read, on the service whose operation was called; this base implementation succeeds.
        /// </summary>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeReadAsync(IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Runs on every object that a read returns; this base implementation succeeds.
        /// </summary>
        /// <param name="thing">The object read.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or the errors that end the operation.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterReadAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceededHook;
        }

        /// <summary>
        /// Gives an object as the DTO interface of this service.
        /// </summary>
        /// <param name="thing">The object an <see cref="IThingService"/> member received.</param>
        /// <returns><paramref name="thing"/>, typed.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        private TThing Cast(IThing thing)
        {
            ArgumentNullException.ThrowIfNull(thing);

            return thing as TThing ?? throw new ArgumentException($"The {thing.GetType().Name} {thing.Id} is not a {this.ClassKind}.", nameof(thing));
        }

        /// <summary>
        /// Reads one object through the data access object of the class.
        /// </summary>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The object read, or a not-found error naming the class kind and <paramref name="id"/> when no object of the class has it.</returns>
        private async Task<ErrorOr<TThing>> ReadStoredAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var thing = await this.Dao.ReadByIdAsync(transaction, id, cancellationToken);

            return thing == null ? Error.NotFound("thing.notFound", $"The data store holds no {this.ClassKind} {id}") : thing.ToErrorOr();
        }

        /// <summary>
        /// Passes a read to the <see cref="IThingChangeProcessor"/>, which runs it inside the transaction after the before-read hook of this service
        /// and adds the includes and the after-read checks.
        /// </summary>
        /// <param name="operation">The name of the read.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="read">The read of the requested objects through the data access object, inside the transaction.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read, or the errors of the read.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> is null.</exception>
        private Task<ErrorOr<IReadOnlyList<IThing>>> ReadAsync(string operation, QueryParameter queryParameter,
            Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>> read, CancellationToken cancellationToken)
        {
            return this.ThingChangeProcessor.ReadAsync(this.ClassKind, operation, queryParameter, async transaction =>
            {
                var before = await this.OnBeforeReadAsync(transaction, cancellationToken);

                if (before.IsError)
                {
                    return before.Errors;
                }

                return await read(transaction);
            }, cancellationToken);
        }

        /// <summary>
        /// Validates an object through the validator of the class.
        /// </summary>
        /// <param name="thing">The object to validate.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Success"/>, or one validation error per failure, naming the object and the property.</returns>
        private async Task<ErrorOr<Success>> ValidateAsync(TThing thing, CancellationToken cancellationToken)
        {
            var validation = await this.Validator.ValidateAsync(thing, cancellationToken);

            return validation.IsValid
                ? Result.Success
                : validation.Errors.ConvertAll(failure => Error.Validation("thing.invalid",
                    $"The {this.ClassKind} {thing.Id} is invalid: {failure.PropertyName}: {failure.ErrorMessage}"));
        }

        /// <summary>
        /// Logs, once per call, the identifiers of a read by several identifiers that name no stored object of the class.
        /// </summary>
        /// <param name="ids">The requested identifiers.</param>
        /// <param name="things">The objects found.</param>
        private void LogMissingIdentifiers(IReadOnlyList<Guid> ids, IReadOnlyList<TThing> things)
        {
            HashSet<Guid> foundIds = [.. things.Select(thing => thing.Id)];
            Guid[] missingIds = [.. ids.Where(id => !foundIds.Contains(id))];

            if (missingIds.Length > 0 && this.Logger.IsEnabled(LogLevel.Warning))
            {
                this.Logger.LogWarning("{Operation} of {ClassKind} found no stored object for the identifiers {MissingIds}", ReadByIdsOperation, this.ClassKind,
                    string.Join(", ", missingIds));
            }
        }
    }
}
