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
    /// Implements the Functional Data service operations once for the generated services. Each operation runs in one transaction from the
    /// <see cref="IDatabaseHandler"/>, dispatches every object to the service of its own class, and returns its outcome as <see cref="ErrorOr"/>.
    /// The generated service of each concrete class supplies only the ownership, reference and required-part content the model defines for it; this
    /// base names no model class or property, and declares the hooks run before and after each operation.
    /// </summary>
    /// <typeparam name="TThing">The DTO interface of the concrete model class the service is for.</typeparam>
    public abstract class ServiceBase<TThing> : IBaseService<TThing> where TThing : class, IThing
    {
        /// <summary>
        /// The PostgreSQL state of a foreign-key violation.
        /// </summary>
        private const string ForeignKeyViolationState = "23503";

        /// <summary>
        /// The PostgreSQL state of a uniqueness violation.
        /// </summary>
        private const string UniqueViolationState = "23505";

        /// <summary>
        /// The code of a validator failure.
        /// </summary>
        private const string InvalidCode = "thing.invalid";

        /// <summary>
        /// The code of an owner or part identifier that names neither an object of the request nor a stored object.
        /// </summary>
        private const string UnknownReferenceCode = "thing.reference.unknown";

        /// <summary>
        /// The code of a new object that requires an owner and that no object of the request lists as a part.
        /// </summary>
        private const string MissingOwnerCode = "thing.owner.missing";

        /// <summary>
        /// The code of an index name the class does not have.
        /// </summary>
        private const string UnknownIndexCode = "index.unknown";

        /// <summary>
        /// The code of identifiers with no stored object.
        /// </summary>
        private const string NotFoundCode = "thing.notFound";

        /// <summary>
        /// The code of a create of an identifier that is already stored.
        /// </summary>
        private const string ExistsCode = "thing.exists";

        /// <summary>
        /// The code of a delete that the database refuses because other objects reference the object.
        /// </summary>
        private const string DeleteRefusedCode = "thing.delete.refused";

        /// <summary>
        /// The code of a foreign key violated when the transaction commits.
        /// </summary>
        private const string ReferenceViolatedCode = "thing.reference.violated";

        /// <summary>
        /// The code of a violated uniqueness constraint.
        /// </summary>
        private const string UniqueViolatedCode = "thing.unique.violated";

        /// <summary>
        /// The code of a create or update without an acting user.
        /// </summary>
        private const string ActingUserMissingCode = "actingUser.missing";

        /// <summary>
        /// The log template of a completed operation.
        /// </summary>
        private const string CompletedTemplate = "Functional Data {Operation} on {ClassKind} completed with {Count} objects";

        /// <summary>
        /// The log template of an operation that failed with errors.
        /// </summary>
        private const string FailedTemplate = "Functional Data {Operation} on {ClassKind} failed with {ErrorCodes}: {ErrorDescriptions}";

        /// <summary>
        /// The log template of an operation that failed with an unexpected exception.
        /// </summary>
        private const string UnexpectedTemplate = "Functional Data {Operation} on {ClassKind} failed unexpectedly";

        /// <summary>
        /// The log template of a read by several identifiers that found no object for some of them.
        /// </summary>
        private const string MissingIdsTemplate = "Functional Data {Operation} on {ClassKind} found no object for the identifiers {MissingIds}";

        /// <summary>
        /// Initializes a new instance of the <see cref="ServiceBase{TThing}"/> class.
        /// </summary>
        /// <param name="dao">The data access object that stores the objects of the class.</param>
        /// <param name="validator">The validator of the objects of the class.</param>
        /// <param name="databaseHandler">The handler that opens the transaction of an operation, or joins the transaction already open.</param>
        /// <param name="thingRepository">The repository that reads objects of any class and their class kinds.</param>
        /// <param name="thingServiceProvider">The provider of the service of each concrete class, to which the objects of a request are dispatched.</param>
        /// <param name="managedValueProvider">The provider of the acting user's identifier.</param>
        /// <param name="logger">The logger of the operations.</param>
        /// <exception cref="ArgumentNullException">Any argument is null.</exception>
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
        /// Gets a value indicating whether the class must have a composite owner; this base implementation returns <see langword="false"/>.
        /// </summary>
        bool IThingService.RequiresOwner => this.RequiresOwner;

        /// <summary>
        /// Gets a value indicating whether an object of the class must have a composite owner; this base implementation returns
        /// <see langword="false"/>.
        /// </summary>
        protected virtual bool RequiresOwner => false;

        /// <summary>
        /// Gets the logger of the operations, through which the service of a concrete class and its hand-written partial log.
        /// </summary>
        protected ILogger Logger { get; }

        /// <summary>
        /// Gets the data access object that stores the objects of the class.
        /// </summary>
        private IDao<TThing> Dao { get; }

        /// <summary>
        /// Gets the validator of the objects of the class.
        /// </summary>
        private IValidator<TThing> Validator { get; }

        /// <summary>
        /// Gets the handler that opens the transaction of an operation, or joins the transaction already open.
        /// </summary>
        private IDatabaseHandler DatabaseHandler { get; }

        /// <summary>
        /// Gets the repository that reads objects of any class and their class kinds.
        /// </summary>
        private IThingRepository ThingRepository { get; }

        /// <summary>
        /// Gets the provider of the service of each concrete class.
        /// </summary>
        private IThingServiceProvider ThingServiceProvider { get; }

        /// <summary>
        /// Gets the provider of the acting user's identifier.
        /// </summary>
        private IManagedValueProvider ManagedValueProvider { get; }

        /// <summary>
        /// Gets the class kind of the service, the modeled name of its concrete class.
        /// </summary>
        private string ClassKind => typeof(TThing).Name[1..];

        /// <summary>
        /// Reads the stored object that has the specified identifier, whatever its class, with the objects <paramref name="queryParameter"/> includes.
        /// </summary>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The object and the included objects, or a not-found error naming <paramref name="id"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIdAsync(Guid id, QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(queryParameter);

            return this.ExecuteAsync(nameof(this.ReadByIdAsync), TransactionMode.ReadOnly,
                transaction => this.ReadThingAsync(id, queryParameter, transaction, cancellationToken), CountOf, cancellationToken);
        }

        /// <summary>
        /// Reads the stored objects that have the specified identifiers, whatever their classes, with the objects <paramref name="queryParameter"/>
        /// includes. This read serves internal business, not clients: an identifier with no object is skipped and logged as a warning, not an error.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects found and the included objects.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> or <paramref name="queryParameter"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIdsAsync(IReadOnlyList<Guid> ids, QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);
            ArgumentNullException.ThrowIfNull(queryParameter);

            return this.ExecuteAsync(nameof(this.ReadByIdsAsync), TransactionMode.ReadOnly,
                transaction => this.ReadThingsAsync(ids, queryParameter, transaction, cancellationToken), CountOf, cancellationToken);
        }

        /// <summary>
        /// Reads every stored object of the service's class, with the objects <paramref name="queryParameter"/> includes.
        /// </summary>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects and the included objects.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadAllAsync(QueryParameter queryParameter, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(queryParameter);

            return this.ExecuteAsync(nameof(this.ReadAllAsync), TransactionMode.ReadOnly,
                transaction => this.ReadAllThingsAsync(queryParameter, transaction, cancellationToken), CountOf, cancellationToken);
        }

        /// <summary>
        /// Reads the stored objects of the service's class whose «index» property named <paramref name="indexName"/> has the stored text
        /// <paramref name="value"/>, with the objects <paramref name="queryParameter"/> includes.
        /// </summary>
        /// <param name="indexName">The modeled name of the «index» property searched.</param>
        /// <param name="value">The stored text form of the searched value.</param>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The matching objects and the included objects, or a validation error naming an unknown index.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="indexName"/>, <paramref name="value"/> or <paramref name="queryParameter"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIndexAsync(string indexName, string value, QueryParameter queryParameter,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(indexName);
            ArgumentNullException.ThrowIfNull(value);
            ArgumentNullException.ThrowIfNull(queryParameter);

            return this.ExecuteAsync(nameof(this.ReadByIndexAsync), TransactionMode.ReadOnly,
                transaction => this.ReadIndexedThingsAsync(indexName, value, queryParameter, transaction, cancellationToken), CountOf, cancellationToken);
        }

        /// <summary>
        /// Creates the specified objects, of any classes, with the required parts they lack, all or nothing.
        /// </summary>
        /// <param name="things">The objects to create.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects, including the created parts; or an unauthorized, validation or conflict error, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="things"/> contains null, or an object of a class no service handles.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            CheckThings(things);

            return this.ExecuteAsync(nameof(this.CreateAsync), TransactionMode.ReadWrite,
                transaction => this.CreateThingsAsync(things, transaction, cancellationToken), CountOf, cancellationToken);
        }

        /// <summary>
        /// Updates the specified stored objects, of any classes, all or nothing.
        /// </summary>
        /// <param name="things">The new states of the objects.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects; or an unauthorized, validation, not-found or conflict error, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="things"/> contains null, or an object of a class no service handles.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            CheckThings(things);

            return this.ExecuteAsync(nameof(this.UpdateAsync), TransactionMode.ReadWrite,
                transaction => this.UpdateThingsAsync(things, transaction, cancellationToken), CountOf, cancellationToken);
        }

        /// <summary>
        /// Deletes the stored objects that have the specified identifiers, whatever their classes, all or nothing; the database removes their
        /// contained objects.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Deleted; or a not-found or conflict error, in which case nothing is deleted.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> is null.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public Task<ErrorOr<Deleted>> DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ids);

            return this.ExecuteAsync(nameof(this.DeleteAsync), TransactionMode.ReadWrite,
                transaction => this.DeleteThingsAsync(ids, transaction, cancellationToken), _ => ids.Count, cancellationToken);
        }

        /// <summary>
        /// Queries the composite owners that an object of the service's class references.
        /// </summary>
        /// <param name="thing">The object whose owner references are read.</param>
        /// <returns>The modeled name of each owner reference with the identifier it holds.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<(string PropertyName, Guid Id)> IThingService.QueryOwnerIds(IThing thing)
        {
            return this.QueryOwnerIds(Cast(thing));
        }

        /// <summary>
        /// Queries the parts that an object of the service's class holds through its composite properties.
        /// </summary>
        /// <param name="thing">The object whose parts are read.</param>
        /// <returns>The modeled name of each composite property with each identifier it holds.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<(string PropertyName, Guid Id)> IThingService.QueryPartIds(IThing thing)
        {
            return this.QueryPartIds(Cast(thing));
        }

        /// <summary>
        /// Queries the objects that an object of the service's class references other than by composition.
        /// </summary>
        /// <param name="thing">The object whose references are read.</param>
        /// <returns>The modeled name of each reference with each identifier it holds.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<(string PropertyName, Guid Id)> IThingService.QueryReferencedIds(IThing thing)
        {
            return this.QueryReferencedIds(Cast(thing));
        }

        /// <summary>
        /// Creates the required parts that a new object of the service's class lacks and assigns their identifiers to it.
        /// </summary>
        /// <param name="thing">The object being created.</param>
        /// <returns>The created parts; empty when the object already holds every required part.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        IReadOnlyList<IThing> IThingService.CreateRequiredParts(IThing thing)
        {
            return this.CreateRequiredParts(Cast(thing));
        }

        /// <summary>
        /// Runs the before-create hook of a new object of the service's class, then validates it.
        /// </summary>
        /// <param name="thing">The object being created.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        async Task<ErrorOr<Success>> IThingService.PrepareCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var typedThing = Cast(thing);

            var hook = await this.OnBeforeCreateAsync(typedThing, transaction, cancellationToken);

            return hook.IsError ? hook : await this.ValidateAsync(typedThing, cancellationToken);
        }

        /// <summary>
        /// Runs the before-update hook of the new state of an object of the service's class, then validates it.
        /// </summary>
        /// <param name="thing">The new state of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or the errors of the hook or of the validation.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        async Task<ErrorOr<Success>> IThingService.PrepareUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var typedThing = Cast(thing);

            var hook = await this.OnBeforeUpdateAsync(typedThing, transaction, cancellationToken);

            return hook.IsError ? hook : await this.ValidateAsync(typedThing, cancellationToken);
        }

        /// <summary>
        /// Stores a new object of the service's class through its data access object, then runs its after-create hook.
        /// </summary>
        /// <param name="thing">The prepared object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or the errors of the hook.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="DbException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        async Task<ErrorOr<IThing>> IThingService.StoreCreateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var stored = await this.Dao.CreateAsync(transaction, Cast(thing), cancellationToken);

            var hook = await this.OnAfterCreateAsync(stored, transaction, cancellationToken);

            if (hook.IsError)
            {
                return hook.Errors;
            }

            return ErrorOrFactory.From<IThing>(stored);
        }

        /// <summary>
        /// Stores the new state of an object of the service's class through its data access object, then runs its after-update hook.
        /// </summary>
        /// <param name="thing">The prepared new state of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, a not-found error when no object of the class has its identifier, or the errors of the hook.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="DbException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        async Task<ErrorOr<IThing>> IThingService.StoreUpdateAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var stored = await this.Dao.UpdateAsync(transaction, Cast(thing), cancellationToken);

            if (stored is null)
            {
                return Error.NotFound(NotFoundCode, $"No object of {this.ClassKind} has the identifier {thing.Id}.");
            }

            var hook = await this.OnAfterUpdateAsync(stored, transaction, cancellationToken);

            if (hook.IsError)
            {
                return hook.Errors;
            }

            return ErrorOrFactory.From<IThing>(stored);
        }

        /// <summary>
        /// Runs the before-delete hook of a stored object of the service's class, deletes it through the data access object, then runs its
        /// after-delete hook. An object already removed with its composite owner counts as deleted.
        /// </summary>
        /// <param name="id">The identifier of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Deleted, a conflict when the database refuses the delete, or the errors of a hook.</returns>
        /// <exception cref="DbException">The database fails the statement for a reason other than a refused delete.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        async Task<ErrorOr<Deleted>> IThingService.DeleteThingAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var before = await this.OnBeforeDeleteAsync(id, transaction, cancellationToken);

            if (before.IsError)
            {
                return before.Errors;
            }

            try
            {
                await this.Dao.DeleteAsync(transaction, id, cancellationToken);
            }
            catch (DbException exception) when (exception.SqlState == ForeignKeyViolationState)
            {
                return Error.Conflict(DeleteRefusedCode, $"{this.ClassKind} {id} cannot be deleted: other objects reference it.");
            }

            var after = await this.OnAfterDeleteAsync(id, transaction, cancellationToken);

            if (after.IsError)
            {
                return after.Errors;
            }

            return Result.Deleted;
        }

        /// <summary>
        /// Runs the after-read hook of an object of the service's class that a read returns.
        /// </summary>
        /// <param name="thing">The object read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or the errors of the hook.</returns>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        Task<ErrorOr<Success>> IThingService.CheckReadAsync(IThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return this.OnAfterReadAsync(Cast(thing), transaction, cancellationToken);
        }

        /// <summary>
        /// Queries the composite owners that an object of the class references; this base implementation returns none.
        /// </summary>
        /// <param name="thing">The object whose owner references are read.</param>
        /// <returns>The modeled name of each owner reference with the identifier it holds.</returns>
        protected virtual IReadOnlyList<(string PropertyName, Guid Id)> QueryOwnerIds(TThing thing)
        {
            return [];
        }

        /// <summary>
        /// Queries the parts that an object of the class holds through its composite properties; this base implementation returns none.
        /// </summary>
        /// <param name="thing">The object whose parts are read.</param>
        /// <returns>The modeled name of each composite property with each identifier it holds.</returns>
        protected virtual IReadOnlyList<(string PropertyName, Guid Id)> QueryPartIds(TThing thing)
        {
            return [];
        }

        /// <summary>
        /// Queries the objects that an object of the class references other than by composition; this base implementation returns none.
        /// </summary>
        /// <param name="thing">The object whose references are read.</param>
        /// <returns>The modeled name of each reference with each identifier it holds.</returns>
        protected virtual IReadOnlyList<(string PropertyName, Guid Id)> QueryReferencedIds(TThing thing)
        {
            return [];
        }

        /// <summary>
        /// Creates the required parts that a new object of the class lacks and assigns their identifiers to it; this base implementation creates
        /// none.
        /// </summary>
        /// <param name="thing">The object being created.</param>
        /// <returns>The created parts.</returns>
        protected virtual IReadOnlyList<IThing> CreateRequiredParts(TThing thing)
        {
            return [];
        }

        /// <summary>
        /// Runs before a new object of the class is validated and stored; it may change the object. This base implementation succeeds.
        /// </summary>
        /// <param name="thing">The object being created.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the operation and roll its transaction back.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeCreateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Runs after a new object of the class is stored. This base implementation succeeds.
        /// </summary>
        /// <param name="thing">The stored object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the operation and roll its transaction back.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterCreateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Runs before the new state of an object of the class is validated and stored; it may change the object. This base implementation succeeds.
        /// </summary>
        /// <param name="thing">The new state of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the operation and roll its transaction back.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeUpdateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Runs after the new state of an object of the class is stored. This base implementation succeeds.
        /// </summary>
        /// <param name="thing">The stored object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the operation and roll its transaction back.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterUpdateAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Runs before a stored object of the class is deleted. This base implementation succeeds.
        /// </summary>
        /// <param name="id">The identifier of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the operation and roll its transaction back.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeDeleteAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Runs after a stored object of the class is deleted. This base implementation succeeds.
        /// </summary>
        /// <param name="id">The identifier of the object.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the operation and roll its transaction back.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterDeleteAsync(Guid id, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Runs once before a read of this service. This base implementation succeeds.
        /// </summary>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the read.</returns>
        protected virtual Task<ErrorOr<Success>> OnBeforeReadAsync(IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Runs on every object of the class that a read returns. This base implementation succeeds.
        /// </summary>
        /// <param name="thing">The object read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or errors that end the read.</returns>
        protected virtual Task<ErrorOr<Success>> OnAfterReadAsync(TThing thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            return SucceedAsync();
        }

        /// <summary>
        /// Gives a completed hook result that succeeds.
        /// </summary>
        /// <returns>A task holding success.</returns>
        private static Task<ErrorOr<Success>> SucceedAsync()
        {
            return Task.FromResult<ErrorOr<Success>>(Result.Success);
        }

        /// <summary>
        /// Counts the objects of a read, create or update result.
        /// </summary>
        /// <param name="things">The objects of the result.</param>
        /// <returns>The number of objects.</returns>
        private static int CountOf(IReadOnlyList<IThing> things)
        {
            return things.Count;
        }

        /// <summary>
        /// Gives the class kind of an object, the name of its DTO class, which is its modeled class name.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <returns>The class kind.</returns>
        private static string ClassKindOf(IThing thing)
        {
            return thing.GetType().Name;
        }

        /// <summary>
        /// Checks the objects of a create or update request.
        /// </summary>
        /// <param name="things">The objects of the request.</param>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="things"/> contains null.</exception>
        private static void CheckThings(IReadOnlyList<IThing> things)
        {
            ArgumentNullException.ThrowIfNull(things);

            if (things.Contains(null))
            {
                throw new ArgumentException("The request contains a null object.", nameof(things));
            }
        }

        /// <summary>
        /// Casts an object dispatched to this service to the service's class.
        /// </summary>
        /// <param name="thing">The dispatched object.</param>
        /// <returns>The object, typed as <typeparamref name="TThing"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="thing"/> is not an object of the service's class.</exception>
        private static TThing Cast(IThing thing)
        {
            ArgumentNullException.ThrowIfNull(thing);

            return thing as TThing
                ?? throw new ArgumentException($"{ClassKindOf(thing)} {thing.Id} is not an object of {typeof(TThing).Name[1..]}.", nameof(thing));
        }

        /// <summary>
        /// Runs an operation in one transaction: it commits when the operation succeeds and rolls back on any error, maps the foreign-key and
        /// uniqueness violations of the database to conflicts, and logs the outcome when it owns the transaction.
        /// </summary>
        /// <typeparam name="TResult">The type of the operation's result.</typeparam>
        /// <param name="operation">The name of the operation, for the log.</param>
        /// <param name="mode">The access the operation needs.</param>
        /// <param name="body">The operation, run with the transaction.</param>
        /// <param name="countOf">Counts the objects of a successful result, for the log.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The result of the operation, or its errors.</returns>
        private async Task<ErrorOr<TResult>> ExecuteAsync<TResult>(string operation, TransactionMode mode,
            Func<IDataStoreTransaction, Task<ErrorOr<TResult>>> body, Func<TResult, int> countOf, CancellationToken cancellationToken)
        {
            ErrorOr<TResult> result;
            bool isOwner;

            await using (var scope = await this.DatabaseHandler.BeginTransactionAsync(mode, cancellationToken))
            {
                isOwner = scope.IsOwner;

                try
                {
                    result = await body(scope.Transaction);

                    if (result.IsError)
                    {
                        await scope.RollbackAsync(cancellationToken);
                    }
                    else
                    {
                        await scope.CommitAsync(cancellationToken);
                    }
                }
                catch (DbException exception) when (exception.SqlState is ForeignKeyViolationState or UniqueViolationState)
                {
                    await RollbackJoinedAsync(scope, cancellationToken);

                    result = exception.SqlState == UniqueViolationState
                        ? Error.Conflict(UniqueViolatedCode, $"The {operation} request on {this.ClassKind} breaks a uniqueness rule of the database.")
                        : Error.Conflict(ReferenceViolatedCode, $"The {operation} request on {this.ClassKind} references an object that does not exist.");
                }
                catch (Exception exception)
                {
                    await RollbackJoinedAsync(scope, cancellationToken);

                    if (isOwner && this.Logger.IsEnabled(LogLevel.Error))
                    {
                        this.Logger.LogError(exception, UnexpectedTemplate, operation, this.ClassKind);
                    }

                    throw;
                }
            }

            if (isOwner)
            {
                this.LogOutcome(operation, result, countOf);
            }

            return result;
        }

        /// <summary>
        /// Makes the owning scope roll back when an exception ends an operation that joined its transaction; an owning scope rolls back when it is
        /// disposed.
        /// </summary>
        /// <param name="scope">The scope of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the owning scope is marked.</returns>
        private static async Task RollbackJoinedAsync(ITransactionScope scope, CancellationToken cancellationToken)
        {
            if (!scope.IsOwner)
            {
                await scope.RollbackAsync(cancellationToken);
            }
        }

        /// <summary>
        /// Logs the outcome of an operation that owned its transaction: its object count when it succeeded, its error codes and descriptions when it
        /// failed.
        /// </summary>
        /// <typeparam name="TResult">The type of the operation's result.</typeparam>
        /// <param name="operation">The name of the operation.</param>
        /// <param name="result">The result of the operation.</param>
        /// <param name="countOf">Counts the objects of a successful result.</param>
        private void LogOutcome<TResult>(string operation, ErrorOr<TResult> result, Func<TResult, int> countOf)
        {
            if (result.IsError)
            {
                if (this.Logger.IsEnabled(LogLevel.Warning))
                {
                    this.Logger.LogWarning(FailedTemplate, operation, this.ClassKind, string.Join(", ", result.Errors.Select(error => error.Code)),
                        string.Join("; ", result.Errors.Select(error => error.Description)));
                }

                return;
            }

            if (this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation(CompletedTemplate, operation, this.ClassKind, countOf(result.Value));
            }
        }

        /// <summary>
        /// Validates an object of the service's class through its validator.
        /// </summary>
        /// <param name="thing">The object to validate.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Success, or one validation error per failure, naming the object and the property.</returns>
        private async Task<ErrorOr<Success>> ValidateAsync(TThing thing, CancellationToken cancellationToken)
        {
            var validation = await this.Validator.ValidateAsync(thing, cancellationToken);

            if (validation.IsValid)
            {
                return Result.Success;
            }

            return validation.Errors
                .Select(failure => Error.Validation(InvalidCode, $"{this.ClassKind} {thing.Id}: {failure.PropertyName}: {failure.ErrorMessage}"))
                .ToList();
        }

        /// <summary>
        /// Resolves the service of the class of an object.
        /// </summary>
        /// <param name="thing">The object.</param>
        /// <returns>The service of its class.</returns>
        /// <exception cref="ArgumentException">No service handles the class of <paramref name="thing"/>.</exception>
        private IThingService ResolveService(IThing thing)
        {
            return this.ThingServiceProvider.Resolve(ClassKindOf(thing));
        }

        /// <summary>
        /// Runs one per-object step on every object, through the service of its class, and collects the errors.
        /// </summary>
        /// <param name="things">The objects.</param>
        /// <param name="step">The step, given the service of the object's class and the object.</param>
        /// <returns>The errors of every object; empty when every step succeeds.</returns>
        private async Task<List<Error>> CollectErrorsAsync(IEnumerable<IThing> things, Func<IThingService, IThing, Task<ErrorOr<Success>>> step)
        {
            List<Error> errors = [];

            foreach (var thing in things)
            {
                errors.AddRange((await step(this.ResolveService(thing), thing)).ErrorsOrEmptyList);
            }

            return errors;
        }

        /// <summary>
        /// Adds to the objects of a create request the required parts they lack, recursively.
        /// </summary>
        /// <param name="things">The objects of the request.</param>
        /// <returns>The objects of the request followed by the created parts.</returns>
        private List<IThing> ExpandRequiredParts(IReadOnlyList<IThing> things)
        {
            List<IThing> request = [];
            var pending = new Queue<IThing>(things);

            while (pending.TryDequeue(out var thing))
            {
                request.Add(thing);

                foreach (var part in this.ResolveService(thing).CreateRequiredParts(thing))
                {
                    pending.Enqueue(part);
                }
            }

            return request;
        }

        /// <summary>
        /// Checks that every owner and part identifier of the request names an object of the request or a stored object and, for a create, that
        /// every new object that requires an owner has one.
        /// </summary>
        /// <param name="request">The objects of the request.</param>
        /// <param name="checkRequiredOwner">Whether the objects are new, so that a required owner is checked.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The validation errors, naming the object and the property; empty when the containment holds.</returns>
        private async Task<List<Error>> CheckContainmentAsync(IReadOnlyList<IThing> request, bool checkRequiredOwner, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            var requestIds = request.Select(thing => thing.Id).ToHashSet();

            var entries = request
                .Select(thing => (Thing: thing, Service: this.ResolveService(thing)))
                .Select(entry => (entry.Thing, entry.Service, Owners: entry.Service.QueryOwnerIds(entry.Thing), Parts: entry.Service.QueryPartIds(entry.Thing)))
                .ToList();

            List<Guid> outsideIds = [.. entries.SelectMany(entry => entry.Owners.Concat(entry.Parts)).Select(reference => reference.Id)
                .Where(id => !requestIds.Contains(id)).Distinct()];

            var storedIds = (await this.ThingRepository.ReadClassKindsAsync(transaction, outsideIds, cancellationToken)).Select(row => row.Id).ToHashSet();

            List<Error> errors =
            [
                .. entries.SelectMany(entry => entry.Owners.Concat(entry.Parts)
                    .Where(reference => !requestIds.Contains(reference.Id) && !storedIds.Contains(reference.Id))
                    .Select(reference => Error.Validation(UnknownReferenceCode,
                        $"{ClassKindOf(entry.Thing)} {entry.Thing.Id}: {reference.PropertyName} names {reference.Id}, which is neither in the request nor stored.")))
            ];

            if (checkRequiredOwner)
            {
                var listedPartIds = entries.SelectMany(entry => entry.Parts).Select(reference => reference.Id).ToHashSet();

                errors.AddRange(entries
                    .Where(entry => entry.Service.RequiresOwner && entry.Owners.Count == 0 && !listedPartIds.Contains(entry.Thing.Id))
                    .Select(entry => Error.Validation(MissingOwnerCode,
                        $"{ClassKindOf(entry.Thing)} {entry.Thing.Id} requires an owner, but no object of the request lists it as a part.")));
            }

            return errors;
        }

        /// <summary>
        /// Creates the objects of a request inside the transaction, in the order the service contract defines.
        /// </summary>
        /// <param name="things">The objects to create.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored objects, including the created parts, or the errors that prevented the create.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> CreateThingsAsync(IReadOnlyList<IThing> things, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            var actingUser = this.CheckActingUser();

            if (actingUser.IsError)
            {
                return actingUser.Errors;
            }

            var request = this.ExpandRequiredParts(things);

            var errors = await this.CollectErrorsAsync(request, (service, thing) => service.PrepareCreateAsync(thing, transaction, cancellationToken));

            if (errors.Count > 0)
            {
                return errors;
            }

            errors = await this.CheckContainmentAsync(request, true, transaction, cancellationToken);

            if (errors.Count > 0)
            {
                return errors;
            }

            var existing = await this.ThingRepository.ReadClassKindsAsync(transaction, [.. request.Select(thing => thing.Id)], cancellationToken);

            if (existing.Count > 0)
            {
                return existing.Select(row => Error.Conflict(ExistsCode, $"An object with the identifier {row.Id} already exists as {row.ClassKind}.")).ToList();
            }

            await transaction.DeferConstraintsAsync(cancellationToken);

            return await this.StoreAsync(request, (service, thing) => service.StoreCreateAsync(thing, transaction, cancellationToken));
        }

        /// <summary>
        /// Updates the objects of a request inside the transaction, in the order the service contract defines.
        /// </summary>
        /// <param name="things">The new states of the objects.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored objects, or the errors that prevented the update.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> UpdateThingsAsync(IReadOnlyList<IThing> things, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            var actingUser = this.CheckActingUser();

            if (actingUser.IsError)
            {
                return actingUser.Errors;
            }

            var errors = await this.CollectErrorsAsync(things, (service, thing) => service.PrepareUpdateAsync(thing, transaction, cancellationToken));

            if (errors.Count > 0)
            {
                return errors;
            }

            errors = await this.CheckContainmentAsync(things, false, transaction, cancellationToken);

            if (errors.Count > 0)
            {
                return errors;
            }

            var stored = (await this.ThingRepository.ReadClassKindsAsync(transaction, [.. things.Select(thing => thing.Id)], cancellationToken)).ToHashSet();

            List<Guid> missingIds = [.. things.Where(thing => !stored.Contains((thing.Id, ClassKindOf(thing)))).Select(thing => thing.Id).Distinct()];

            if (missingIds.Count > 0)
            {
                return Error.NotFound(NotFoundCode, $"No object of the updated class has the identifier(s) {string.Join(", ", missingIds)}.");
            }

            return await this.StoreAsync(things, (service, thing) => service.StoreUpdateAsync(thing, transaction, cancellationToken));
        }

        /// <summary>
        /// Stores every object of a request through the service of its class, stopping at the first error.
        /// </summary>
        /// <param name="things">The prepared objects.</param>
        /// <param name="store">The store step, given the service of the object's class and the object.</param>
        /// <returns>The stored objects, or the errors of the first object that failed.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> StoreAsync(IReadOnlyList<IThing> things, Func<IThingService, IThing, Task<ErrorOr<IThing>>> store)
        {
            List<IThing> stored = [];

            foreach (var thing in things)
            {
                var result = await store(this.ResolveService(thing), thing);

                if (result.IsError)
                {
                    return result.Errors;
                }

                stored.Add(result.Value);
            }

            return ErrorOrFactory.From<IReadOnlyList<IThing>>(stored);
        }

        /// <summary>
        /// Checks that an acting user is recorded for the unit of work, before any hook or write of a create or update.
        /// </summary>
        /// <returns>Success, or an unauthorized error when no acting user is recorded.</returns>
        private ErrorOr<Success> CheckActingUser()
        {
            try
            {
                this.ManagedValueProvider.QueryActingUserId();

                return Result.Success;
            }
            catch (InvalidOperationException)
            {
                return Error.Unauthorized(ActingUserMissingCode, "A create or update requires an acting user, and none is recorded for the unit of work.");
            }
        }

        /// <summary>
        /// Reads the stored object that has the specified identifier, whatever its class, inside the transaction.
        /// </summary>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The object and the included objects, or a not-found error naming <paramref name="id"/>.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> ReadThingAsync(Guid id, QueryParameter queryParameter, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            var before = await this.OnBeforeReadAsync(transaction, cancellationToken);

            if (before.IsError)
            {
                return before.Errors;
            }

            var things = await this.ThingRepository.ReadByIdsAsync(transaction, [id], cancellationToken);

            if (things.Count == 0)
            {
                return Error.NotFound(NotFoundCode, $"No object has the identifier {id}.");
            }

            return await this.CompleteReadAsync(things, queryParameter, transaction, cancellationToken);
        }

        /// <summary>
        /// Reads the stored objects that have the specified identifiers, whatever their classes, inside the transaction. The identifiers with no
        /// object are skipped and logged in one warning.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects found and the included objects.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> ReadThingsAsync(IReadOnlyList<Guid> ids, QueryParameter queryParameter,
            IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var before = await this.OnBeforeReadAsync(transaction, cancellationToken);

            if (before.IsError)
            {
                return before.Errors;
            }

            var things = await this.ThingRepository.ReadByIdsAsync(transaction, ids, cancellationToken);

            var foundIds = things.Select(thing => thing.Id).ToHashSet();

            List<Guid> missingIds = [.. ids.Where(id => !foundIds.Contains(id)).Distinct()];

            if (missingIds.Count > 0 && this.Logger.IsEnabled(LogLevel.Warning))
            {
                this.Logger.LogWarning(MissingIdsTemplate, nameof(this.ReadByIdsAsync), this.ClassKind, string.Join(", ", missingIds));
            }

            return await this.CompleteReadAsync(things, queryParameter, transaction, cancellationToken);
        }

        /// <summary>
        /// Reads every stored object of the service's class inside the transaction.
        /// </summary>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects and the included objects.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> ReadAllThingsAsync(QueryParameter queryParameter, IDataStoreTransaction transaction,
            CancellationToken cancellationToken)
        {
            var before = await this.OnBeforeReadAsync(transaction, cancellationToken);

            if (before.IsError)
            {
                return before.Errors;
            }

            IReadOnlyList<IThing> things = [.. await this.Dao.ReadAllAsync(transaction, cancellationToken)];

            return await this.CompleteReadAsync(things, queryParameter, transaction, cancellationToken);
        }

        /// <summary>
        /// Reads the stored objects of the service's class by index inside the transaction.
        /// </summary>
        /// <param name="indexName">The modeled name of the «index» property searched.</param>
        /// <param name="value">The stored text form of the searched value.</param>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The matching objects and the included objects, or a validation error naming an unknown index.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> ReadIndexedThingsAsync(string indexName, string value, QueryParameter queryParameter,
            IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var before = await this.OnBeforeReadAsync(transaction, cancellationToken);

            if (before.IsError)
            {
                return before.Errors;
            }

            IReadOnlyList<IThing> things;

            try
            {
                things = [.. await this.Dao.ReadByIndexAsync(transaction, indexName, value, cancellationToken)];
            }
            catch (ArgumentException exception) when (exception.ParamName == nameof(indexName))
            {
                return Error.Validation(UnknownIndexCode, $"{this.ClassKind} has no index {indexName}.");
            }

            return await this.CompleteReadAsync(things, queryParameter, transaction, cancellationToken);
        }

        /// <summary>
        /// Adds the objects that the include options request to the objects of a read, then runs the after-read hook of every returned object.
        /// </summary>
        /// <param name="things">The objects read.</param>
        /// <param name="queryParameter">The include options of the read.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects, each once, with the included objects; or the errors of an after-read hook.</returns>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> CompleteReadAsync(IReadOnlyList<IThing> things, QueryParameter queryParameter,
            IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            HashSet<Guid> seenIds = [];
            List<IThing> result = [.. things.Where(thing => seenIds.Add(thing.Id))];

            if (queryParameter.IncludeComposed)
            {
                IReadOnlyList<IThing> owners = result;

                while (owners.Count > 0)
                {
                    List<Guid> partIds = [.. owners.SelectMany(owner => this.ResolveService(owner).QueryPartIds(owner)).Select(part => part.Id)
                        .Where(id => !seenIds.Contains(id)).Distinct()];

                    List<IThing> parts = partIds.Count == 0
                        ? []
                        : [.. (await this.ThingRepository.ReadByIdsAsync(transaction, partIds, cancellationToken)).Where(part => seenIds.Add(part.Id))];

                    result.AddRange(parts);
                    owners = parts;
                }
            }

            if (queryParameter.IncludeReferenced)
            {
                List<Guid> referencedIds = [.. result.SelectMany(thing => this.ResolveService(thing).QueryReferencedIds(thing)).Select(reference => reference.Id)
                    .Where(id => !seenIds.Contains(id)).Distinct()];

                if (referencedIds.Count > 0)
                {
                    var referenced = await this.ThingRepository.ReadByIdsAsync(transaction, referencedIds, cancellationToken);

                    result.AddRange(referenced.Where(thing => seenIds.Add(thing.Id)));
                }
            }

            var errors = await this.CollectErrorsAsync(result, (service, thing) => service.CheckReadAsync(thing, transaction, cancellationToken));

            if (errors.Count > 0)
            {
                return errors;
            }

            return ErrorOrFactory.From<IReadOnlyList<IThing>>(result);
        }

        /// <summary>
        /// Deletes the stored objects that have the specified identifiers inside the transaction, each through the service of its class.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="transaction">The transaction of the operation.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>Deleted, or the errors that prevented the delete.</returns>
        private async Task<ErrorOr<Deleted>> DeleteThingsAsync(IReadOnlyList<Guid> ids, IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var classKinds = await this.ThingRepository.ReadClassKindsAsync(transaction, ids, cancellationToken);

            var foundIds = classKinds.Select(row => row.Id).ToHashSet();

            List<Guid> missingIds = [.. ids.Where(id => !foundIds.Contains(id)).Distinct()];

            if (missingIds.Count > 0)
            {
                return Error.NotFound(NotFoundCode, $"No object has the identifier(s) {string.Join(", ", missingIds)}.");
            }

            foreach (var (id, classKind) in classKinds)
            {
                var deleted = await this.ThingServiceProvider.Resolve(classKind).DeleteThingAsync(id, transaction, cancellationToken);

                if (deleted.IsError)
                {
                    return deleted.Errors;
                }
            }

            return Result.Deleted;
        }
    }
}
