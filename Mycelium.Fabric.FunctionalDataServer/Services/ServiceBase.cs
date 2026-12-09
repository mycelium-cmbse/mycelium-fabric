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
    using System.Data.Common;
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
    /// Implements the service operations once for the generated services. Every operation runs in one transaction; each object is handled by
    /// the service of its own class, which the generated services describe through the members they override: the owner requirement, the
    /// owner, part and reference identifiers, the required parts and the managed values. This base names no model class or property.
    /// </summary>
    /// <typeparam name="TThing">The DTO interface of the model class the service is for.</typeparam>
    public abstract class ServiceBase<TThing> : IBaseService<TThing> where TThing : class, IThing
    {
        /// <summary>
        /// The name of the read by identifier, as logged and as named in error descriptions.
        /// </summary>
        private const string ReadByIdOperation = "ReadById";

        /// <summary>
        /// The name of the read by several identifiers, as logged and as named in error descriptions.
        /// </summary>
        private const string ReadByIdsOperation = "ReadByIds";

        /// <summary>
        /// The name of the read of every object, as logged and as named in error descriptions.
        /// </summary>
        private const string ReadAllOperation = "ReadAll";

        /// <summary>
        /// The name of the read by index, as logged and as named in error descriptions.
        /// </summary>
        private const string ReadByIndexOperation = "ReadByIndex";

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
        /// The SQLSTATE of a foreign-key violation.
        /// </summary>
        private const string ForeignKeyViolationSqlState = "23503";

        /// <summary>
        /// The SQLSTATE of a uniqueness violation.
        /// </summary>
        private const string UniqueViolationSqlState = "23505";

        /// <summary>
        /// The code of the not-found error.
        /// </summary>
        private const string NotFoundCode = "thing.notFound";

        /// <summary>
        /// Initializes a new instance of the <see cref="ServiceBase{TThing}"/> class.
        /// </summary>
        /// <param name="dao">The data access object of the class.</param>
        /// <param name="validator">The validator of the class.</param>
        /// <param name="databaseHandler">The handler that opens or joins the transaction of each operation.</param>
        /// <param name="thingRepository">The repository that reads objects without naming their class.</param>
        /// <param name="thingServiceProvider">The provider of the service of each class kind.</param>
        /// <param name="managedValueProvider">The source of the acting user.</param>
        /// <param name="logger">The logger of the service.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        protected ServiceBase(IDao<TThing> dao, IValidator<TThing> validator, IDatabaseHandler databaseHandler, IThingRepository thingRepository,
            IThingServiceProvider thingServiceProvider, IManagedValueProvider managedValueProvider, ILogger logger)
        {
            this.Dao = dao ?? throw new ArgumentNullException(nameof(dao));
            this.Validator = validator ?? throw new ArgumentNullException(nameof(validator));
            this.DatabaseHandler = databaseHandler ?? throw new ArgumentNullException(nameof(databaseHandler));
            this.ThingRepository = thingRepository ?? throw new ArgumentNullException(nameof(thingRepository));
            this.ThingServiceProvider = thingServiceProvider ?? throw new ArgumentNullException(nameof(thingServiceProvider));
            this.ManagedValueProvider = managedValueProvider ?? throw new ArgumentNullException(nameof(managedValueProvider));
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the logger of the service, through which a handwritten partial of a generated service logs as well.
        /// </summary>
        protected ILogger Logger { get; }

        /// <summary>
        /// Gets a value indicating whether a new object of the class must have an owner; <see langword="false"/> in this base.
        /// </summary>
        protected virtual bool RequiresOwner => false;

        /// <summary>
        /// Gets the class kind of the service: the modeled class name, the DTO interface name without its leading <c>I</c>.
        /// </summary>
        private static string ClassKind => QueryClassKind(typeof(TThing));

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
        /// Gets the handler that opens or joins the transaction of each operation.
        /// </summary>
        private IDatabaseHandler DatabaseHandler { get; }

        /// <summary>
        /// Gets the repository that reads objects without naming their class.
        /// </summary>
        private IThingRepository ThingRepository { get; }

        /// <summary>
        /// Gets the provider of the service of each class kind.
        /// </summary>
        private IThingServiceProvider ThingServiceProvider { get; }

        /// <summary>
        /// Gets the source of the acting user.
        /// </summary>
        private IManagedValueProvider ManagedValueProvider { get; }

        /// <summary>
        /// Gets a value indicating whether a new object of the class must have an owner.
        /// </summary>
        bool IThingService.RequiresOwner => this.RequiresOwner;

        /// <summary>
        /// Reads the object that has the specified identifier, whatever its class, with the objects that <paramref name="queryParameter"/> requests.
        /// </summary>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read, a not-found error when no object has <paramref name="id"/>, or the errors of a hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIdAsync(Guid id, QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            return this.ReadAsync(ReadByIdOperation, queryParameter, async transaction =>
            {
                var thing = await this.ThingRepository.ReadByIdAsync(transaction, id, cancellationToken);

                return thing == null
                    ? Error.NotFound(NotFoundCode, $"No stored object has the identifier {id}")
                    : ErrorOrFactory.From<IReadOnlyList<IThing>>([thing]);
            }, cancellationToken);
        }

        /// <summary>
        /// Reads the objects that have the specified identifiers, whatever their classes, with the objects that <paramref name="queryParameter"/>
        /// requests. It serves the server's internal business: a missing identifier is logged as a warning and the objects found are returned.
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
                var things = await this.ThingRepository.ReadByIdsAsync(transaction, ids, cancellationToken);

                this.LogMissingIdentifiers(ids, things);

                return ErrorOrFactory.From(things);
            }, cancellationToken);
        }

        /// <summary>
        /// Reads every object of the class, with the objects that <paramref name="queryParameter"/> requests.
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
        /// Reads every object of the class whose index has the specified value, with the objects that <paramref name="queryParameter"/> requests.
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
                try
                {
                    var things = await this.Dao.ReadByIndexAsync(transaction, indexName, value, cancellationToken);

                    return ErrorOrFactory.From<IReadOnlyList<IThing>>(things);
                }
                catch (ArgumentException exception) when (exception.ParamName == nameof(indexName))
                {
                    return Error.Validation("index.unknown", $"The class {ClassKind} has no index named '{indexName}'");
                }
            }, cancellationToken);
        }

        /// <summary>
        /// Creates the specified objects, which can be of different classes, with the required parts the server creates for them.
        /// </summary>
        /// <param name="things">The objects to create.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects created, the created parts included, or the errors of the creation, in which case nothing is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(things);

            return this.ExecuteAsync(CreateOperation, TransactionMode.ReadWrite, transaction => this.CreateThingsAsync(things, transaction, cancellationToken),
                created => created.Count, cancellationToken);
        }

        /// <summary>
        /// Updates the specified objects, which can be of different classes.
        /// </summary>
        /// <param name="things">The new states of the objects, each identified by its <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects updated, or the errors of the update, in which case nothing is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(things);

            return this.ExecuteAsync(UpdateOperation, TransactionMode.ReadWrite, transaction => this.UpdateThingsAsync(things, transaction, cancellationToken),
                updated => updated.Count, cancellationToken);
        }

        /// <summary>
        /// Deletes the objects that have the specified identifiers, whatever their classes; the database removes the objects they contain.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Deleted"/>, or the errors of the deletion, in which case nothing is deleted.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> is null.</exception>
        public Task<ErrorOr<Deleted>> DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);

            return this.ExecuteAsync(DeleteOperation, TransactionMode.ReadWrite, transaction => this.DeleteThingsAsync(ids, transaction, cancellationToken),
                _ => ids.Count, cancellationToken);
        }

        /// <summary>
        /// Collects the identifiers of the composite owners that an object references.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByType">The identifiers collected so far, by the DTO interface of their declared type; it receives the owners.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.CollectOwnerIds(IThing thing, Dictionary<Type, HashSet<Guid>> idsByType)
        {
            this.CollectOwnerIds(Cast(thing), idsByType);
        }

        /// <summary>
        /// Collects the identifiers of the parts that an object contains.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByType">The identifiers collected so far, by the DTO interface of their declared type; it receives the parts.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.CollectPartIds(IThing thing, Dictionary<Type, HashSet<Guid>> idsByType)
        {
            this.CollectPartIds(Cast(thing), idsByType);
        }

        /// <summary>
        /// Collects the identifiers of the objects that an object references without owning or being owned by them.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="idsByType">The identifiers collected so far, by the DTO interface of their declared type; it receives the references.</param>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        void IThingService.CollectReferencedIds(IThing thing, Dictionary<Type, HashSet<Guid>> idsByType)
        {
            this.CollectReferencedIds(Cast(thing), idsByType);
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
            return this.CreateRequiredParts(Cast(thing));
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
            this.AssignManagedValuesOnCreate(Cast(thing), actingUserId);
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
            this.AssignManagedValuesOnUpdate(Cast(thing), actingUserId);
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
            var typedThing = Cast(thing);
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
            var typedThing = Cast(thing);
            var hook = await this.OnBeforeUpdateAsync(typedThing, transaction, cancellationToken);

            return hook.IsError ? hook : await this.ValidateAsync(typedThing, cancellationToken);
        }

        /// <summary>
        /// Stores a new object through the data access object of the class, then runs the after-create hook.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or the errors of the hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        async Task<ErrorOr<IThing>> IThingService.StoreCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var created = await this.Dao.CreateAsync(transaction, Cast(thing), cancellationToken);
            var hook = await this.OnAfterCreateAsync(created, transaction, cancellationToken);

            return hook.IsError ? hook.Errors : ErrorOrFactory.From<IThing>(created);
        }

        /// <summary>
        /// Stores the new state of an object through the data access object of the class, then runs the after-update hook.
        /// </summary>
        /// <param name="thing">The object, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, a not-found error when no object of the class has its identifier, or the errors of the hook.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not of the class of this service.</exception>
        async Task<ErrorOr<IThing>> IThingService.StoreUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var updated = await this.Dao.UpdateAsync(transaction, Cast(thing), cancellationToken);

            if (updated == null)
            {
                return Error.NotFound(NotFoundCode, $"The data store holds no {ClassKind} {thing.Id}");
            }

            var hook = await this.OnAfterUpdateAsync(updated, transaction, cancellationToken);

            return hook.IsError ? hook.Errors : ErrorOrFactory.From<IThing>(updated);
        }

        /// <summary>
        /// Runs the before-delete hook, deletes the object through the data access object of the class, then runs the after-delete hook.
        /// </summary>
        /// <param name="id">The identifier of the object to delete, of the class of this service.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns><see cref="Deleted"/>, or the errors of a hook.</returns>
        async Task<ErrorOr<Deleted>> IThingService.DeleteThingAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var before = await this.OnBeforeDeleteAsync(id, transaction, cancellationToken);

            if (before.IsError)
            {
                return before.Errors;
            }

            // An object that the delete of its owner already removed in this transaction is deleted as well, so the result is not consulted.
            await this.Dao.DeleteAsync(transaction, id, cancellationToken);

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
            return this.OnAfterReadAsync(Cast(thing), transaction, cancellationToken);
        }

        /// <summary>
        /// Collects the identifiers of the composite owners that an object references; this base implementation adds nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="idsByType">The identifiers collected so far, by the DTO interface of their declared type; it receives the owners.</param>
        protected virtual void CollectOwnerIds(TThing thing, Dictionary<Type, HashSet<Guid>> idsByType)
        {
        }

        /// <summary>
        /// Collects the identifiers of the parts that an object contains; this base implementation adds nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="idsByType">The identifiers collected so far, by the DTO interface of their declared type; it receives the parts.</param>
        protected virtual void CollectPartIds(TThing thing, Dictionary<Type, HashSet<Guid>> idsByType)
        {
        }

        /// <summary>
        /// Collects the identifiers of the objects that an object references without owning or being owned by them; this base implementation adds
        /// nothing.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <param name="idsByType">The identifiers collected so far, by the DTO interface of their declared type; it receives the references.</param>
        protected virtual void CollectReferencedIds(TThing thing, Dictionary<Type, HashSet<Guid>> idsByType)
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
        private static TThing Cast(IThing thing)
        {
            ArgumentNullException.ThrowIfNull(thing);

            return thing as TThing ?? throw new ArgumentException($"The {thing.GetType().Name} {thing.Id} is not a {ClassKind}.", nameof(thing));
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
        /// Maps a database failure that a constraint raised to the conflict it means.
        /// </summary>
        /// <param name="exception">The database failure.</param>
        /// <param name="operation">The name of the operation that failed.</param>
        /// <returns>The conflict, or <see langword="null"/> when the failure is not a recognized constraint violation.</returns>
        private static Error? QueryConstraintError(DbException exception, string operation)
        {
            return exception.SqlState switch
            {
                ForeignKeyViolationSqlState => Error.Conflict("thing.reference.violated",
                    $"The {operation} of {ClassKind} objects leaves a reference to an object that the data store does not hold"),
                UniqueViolationSqlState => Error.Conflict("thing.unique.violated",
                    $"The {operation} of {ClassKind} objects stores a value that the data store requires to be unique and already holds"),
                _ => null
            };
        }

        /// <summary>
        /// Gives the error of a create or update without an acting user.
        /// </summary>
        /// <param name="operation">The name of the operation.</param>
        /// <returns>The unauthorized error.</returns>
        private static Error ActingUserMissing(string operation)
        {
            return Error.Unauthorized("actingUser.missing", $"The {operation} of {ClassKind} objects requires an acting user and none is recorded");
        }

        /// <summary>
        /// Runs a read: the before-read hook, the read itself, the includes and the after-read hook of every returned object.
        /// </summary>
        /// <param name="operation">The name of the read.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="read">The read of the requested objects, inside the transaction.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read, or the errors of the read.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> is null.</exception>
        private Task<ErrorOr<IReadOnlyList<IThing>>> ReadAsync(string operation, QueryParameter queryParameter,
            Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>> read, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(queryParameter);

            return this.ExecuteAsync(operation, TransactionMode.ReadOnly, async transaction =>
            {
                var before = await this.OnBeforeReadAsync(transaction, cancellationToken);

                if (before.IsError)
                {
                    return before.Errors;
                }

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
                IReadOnlyList<IThing> level = [.. things];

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
        /// <param name="requested">The objects to create.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects created, the created parts included, or the errors of the creation.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> CreateThingsAsync(IReadOnlyList<IThing> requested, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            if (!this.TryQueryActingUserId(out var actingUserId))
            {
                return ActingUserMissing(CreateOperation);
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
        /// <param name="things">The new states of the objects.</param>
        /// <param name="transaction">The open transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects updated, or the errors of the update.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> UpdateThingsAsync(IReadOnlyList<IThing> things, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            if (!this.TryQueryActingUserId(out var actingUserId))
            {
                return ActingUserMissing(UpdateOperation);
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
        /// <returns><see cref="Deleted"/>, or the errors of the deletion.</returns>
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
                try
                {
                    var deleted = await this.ResolveService(classKind).DeleteThingAsync(id, transaction, cancellationToken);

                    if (deleted.IsError)
                    {
                        return deleted.Errors;
                    }
                }
                catch (DbException exception) when (exception.SqlState == ForeignKeyViolationSqlState)
                {
                    return Error.Conflict("thing.delete.refused", $"The data store refuses to delete {classKind} {id}, which another object still references");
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
                var classKind = QueryClassKind(dtoType);
                var stored = await this.ThingRepository.ReadByTypeAsync(transaction, classKind, remainingIds, cancellationToken);
                HashSet<Guid> storedIds = [.. stored.Select(thing => thing.Id)];

                errors.AddRange(remainingIds.Where(id => !storedIds.Contains(id))
                    .Select(id => Error.Validation("thing.reference.unknown", $"No {classKind} with identifier {id} exists in the request or in the data store")));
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
                    $"The {ClassKind} {thing.Id} is invalid: {failure.PropertyName}: {failure.ErrorMessage}"));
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
        /// Resolves the service that handles the objects of a class kind: this service for its own class, and otherwise the one that the provider
        /// resolves.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a concrete class.</param>
        /// <returns>The <see cref="IThingService"/> of the class kind.</returns>
        private IThingService ResolveService(string classKind)
        {
            return string.Equals(classKind, ClassKind, StringComparison.Ordinal) ? this : this.ThingServiceProvider.Resolve(classKind);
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
        /// <param name="operation">The name of the operation.</param>
        /// <param name="mode">The <see cref="TransactionMode"/> of the operation.</param>
        /// <param name="action">The work of the operation, inside the transaction.</param>
        /// <param name="countThings">Gives the count of objects of a successful result, for the log.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The result of the operation, or its errors.</returns>
        private async Task<ErrorOr<TResult>> ExecuteAsync<TResult>(string operation, TransactionMode mode, Func<IDataStoreTransaction, Task<ErrorOr<TResult>>> action,
            Func<TResult, int> countThings, CancellationToken cancellationToken)
        {
            var (result, isOwner) = await this.RunInTransactionAsync(operation, mode, action, cancellationToken);

            if (!isOwner)
            {
                return result;
            }

            if (result.IsError)
            {
                if (this.Logger.IsEnabled(LogLevel.Warning))
                {
                    this.Logger.LogWarning("{Operation} of {ClassKind} failed: {Errors}", operation, ClassKind,
                        string.Join("; ", result.Errors.Select(error => $"{error.Code}: {error.Description}")));
                }
            }
            else if (this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation("{Operation} of {ClassKind} completed with {ThingCount} objects", operation, ClassKind, countThings(result.Value));
            }

            return result;
        }

        /// <summary>
        /// Opens or joins the transaction of an operation, runs its work, and commits on success or rolls back on any error.
        /// </summary>
        /// <typeparam name="TResult">The type of the result of the operation.</typeparam>
        /// <param name="operation">The name of the operation.</param>
        /// <param name="mode">The <see cref="TransactionMode"/> of the operation.</param>
        /// <param name="action">The work of the operation, inside the transaction.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The result of the operation or its errors, and whether the operation owned its transaction.</returns>
        private async Task<(ErrorOr<TResult> Result, bool IsOwner)> RunInTransactionAsync<TResult>(string operation, TransactionMode mode,
            Func<IDataStoreTransaction, Task<ErrorOr<TResult>>> action, CancellationToken cancellationToken)
        {
            await using var scope = await this.DatabaseHandler.BeginTransactionAsync(mode, cancellationToken);

            try
            {
                var result = await action(scope.Transaction);

                if (result.IsError)
                {
                    await scope.RollbackAsync(cancellationToken);
                }
                else
                {
                    await scope.CommitAsync(cancellationToken);
                }

                return (result, scope.IsOwner);
            }
            catch (DbException exception) when (QueryConstraintError(exception, operation) is { } constraintError)
            {
                await scope.RollbackAsync(cancellationToken);

                return (constraintError, scope.IsOwner);
            }
            catch (Exception exception)
            {
                await scope.RollbackAsync(cancellationToken);

                if (scope.IsOwner && exception is not OperationCanceledException && this.Logger.IsEnabled(LogLevel.Error))
                {
                    this.Logger.LogError(exception, "{Operation} of {ClassKind} failed unexpectedly", operation, ClassKind);
                }

                throw;
            }
        }

        /// <summary>
        /// Logs, once per call, the identifiers of a read by several identifiers that name no stored object.
        /// </summary>
        /// <param name="ids">The requested identifiers.</param>
        /// <param name="things">The objects found.</param>
        private void LogMissingIdentifiers(IReadOnlyList<Guid> ids, IReadOnlyList<IThing> things)
        {
            HashSet<Guid> foundIds = [.. things.Select(thing => thing.Id)];
            Guid[] missingIds = [.. ids.Where(id => !foundIds.Contains(id))];

            if (missingIds.Length > 0 && this.Logger.IsEnabled(LogLevel.Warning))
            {
                this.Logger.LogWarning("{Operation} of {ClassKind} found no stored object for the identifiers {MissingIds}", ReadByIdsOperation, ClassKind,
                    string.Join(", ", missingIds));
            }
        }
    }
}
