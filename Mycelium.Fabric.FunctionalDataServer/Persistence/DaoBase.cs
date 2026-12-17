// ------------------------------------------------------------------------------------------------
//  <copyright file="DaoBase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;
    using System.Collections.Generic;
    using System.Data.Common;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using Npgsql;

    using NpgsqlTypes;

    /// <summary>
    /// Implements the <see cref="IDao{TDto}"/> operations once for the generated data access objects. Each generated data access object supplies the
    /// class kind and statements of its concrete class and binds their reference parameters; this base binds the <c>id</c>, <c>ids</c>,
    /// <c>class_kind</c> and <c>data</c> parameters, decides which bindings each command uses, implements the untyped reads and the
    /// class kind of <see cref="IBaseDao"/> and writes no SQL. Its public operations take <see cref="IDataStoreTransaction"/> and recover the Npgsql
    /// transaction it carries; its protected members keep <see cref="NpgsqlTransaction"/>. It assigns no managed reference: it stores the managed user references the DTO carries, which the
    /// service layer assigns. It names no managed property and assigns no time. After a create or update it passes the row that the statement
    /// returned to the stored-managed-value overrides, which apply the database-assigned times, and on update the kept creator, to the DTO passed
    /// in; nothing is read back. Its three writes
    /// return the <see cref="DataStoreErrors"/> error of a statement the database refuses and let any other database failure propagate.
    /// </summary>
    /// <typeparam name="TDto">The DTO interface of the concrete model class.</typeparam>
    [ExcludeFromCodeCoverage]
    public abstract class DaoBase<TDto> : IDao<TDto> where TDto : class, IThing
    {
        /// <summary>
        /// The serializer that produces the JSON document stored in the <c>data</c> column.
        /// </summary>
        private readonly ISerializer serializer;

        /// <summary>
        /// The deserializer that turns a stored JSON document back into a DTO.
        /// </summary>
        private readonly IDeSerializer deSerializer;

        /// <summary>
        /// Initializes a new instance of the <see cref="DaoBase{TDto}"/> class.
        /// </summary>
        /// <param name="serializer">The serializer that produces the JSON document stored in the <c>data</c> column.</param>
        /// <param name="deSerializer">The deserializer that turns a stored JSON document back into a DTO.</param>
        /// <exception cref="ArgumentNullException"><paramref name="serializer"/> or <paramref name="deSerializer"/> is null.</exception>
        protected DaoBase(ISerializer serializer, IDeSerializer deSerializer)
        {
            this.serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            this.deSerializer = deSerializer ?? throw new ArgumentNullException(nameof(deSerializer));
        }

        /// <summary>
        /// Gets the <c>class_kind</c> discriminator, the modeled name of the concrete class, that restricts the statements to its objects.
        /// </summary>
        protected abstract string ClassKind { get; }

        /// <summary>
        /// Gets the query that reads the JSON document of every stored object of the concrete class, ordered by identifier.
        /// </summary>
        protected abstract string ReadAllSql { get; }

        /// <summary>
        /// Gets the query that reads the JSON document of the stored object of the concrete class with the bound identifier.
        /// </summary>
        protected abstract string ReadByIdSql { get; }

        /// <summary>
        /// Gets the query that reads the JSON documents of the stored objects of the concrete class among the bound identifiers, in no guaranteed
        /// order.
        /// </summary>
        protected abstract string ReadByIdsSql { get; }

        /// <summary>
        /// Gets the batch that stores a new object: its root row, one row per class of its inheritance chain and its link-table rows.
        /// </summary>
        protected abstract string CreateSql { get; }

        /// <summary>
        /// Gets the statement that replaces the JSON document of the stored object of the concrete class with the bound identifier.
        /// </summary>
        protected abstract string UpdateDataSql { get; }

        /// <summary>
        /// Gets the statement that deletes the stored object of the concrete class with the bound identifier.
        /// </summary>
        protected abstract string DeleteSql { get; }

        /// <summary>
        /// Gets the query that reads, for the stored objects of the concrete class among the bound identifiers, each collection stored through its
        /// opposite reference and then the identifier of the object as the last column; this base implementation returns <see langword="null"/>,
        /// for a class without such a collection.
        /// </summary>
        protected virtual string ReadOppositeCollectionsSql => null;

        /// <summary>
        /// Gets the class kind of this data access object, for callers that hold it as an <see cref="IBaseDao"/>.
        /// </summary>
        string IBaseDao.ClassKind => this.ClassKind;

        /// <summary>
        /// Reads every stored object of the exact concrete class, ordered by identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored objects, or an empty list when none exists.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<TDto>> ReadAllAsync(IDataStoreTransaction transaction, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);

            await using var command = CreateCommand(npgsqlTransaction, this.ReadAllSql);

            this.AddClassKindParameter(command);

            return await this.ReadDtosAsync(command, cancellationToken);
        }

        /// <summary>
        /// Reads the stored object of the exact concrete class that has the specified identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or <see langword="null"/> when no object of the class has <paramref name="id"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<TDto> ReadByIdAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);

            await using var command = CreateCommand(npgsqlTransaction, this.ReadByIdSql);

            this.AddIdentityParameter(command, id);
            this.AddClassKindParameter(command);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            return await reader.ReadAsync(cancellationToken) ? this.DeSerialize(reader) : null;
        }

        /// <summary>
        /// Reads the stored objects of the exact concrete class among the specified identifiers.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, in no guaranteed order; identifiers with no object of the class are skipped, and an empty list of identifiers
        /// gives an empty list without a query.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<TDto>> ReadByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);
            ArgumentNullException.ThrowIfNull(ids);

            if (ids.Count == 0)
            {
                return [];
            }

            await using var command = CreateCommand(npgsqlTransaction, this.ReadByIdsSql);

            this.AddIdentitiesParameter(command, ids);
            this.AddClassKindParameter(command);

            return await this.ReadDtosAsync(command, cancellationToken);
        }

        /// <summary>
        /// Queries whether the exact concrete class has an index with the specified name, compared ordinally: whether
        /// <see cref="QueryReadByIndexSql"/> returns a statement for it. No statement is run.
        /// </summary>
        /// <param name="indexName">The modeled name of the index property.</param>
        /// <returns><see langword="true"/> when the class has an index named <paramref name="indexName"/>; otherwise <see langword="false"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="indexName"/> is null.</exception>
        public bool HasIndex(string indexName)
        {
            ArgumentNullException.ThrowIfNull(indexName);

            return this.QueryReadByIndexSql(indexName) is not null;
        }

        /// <summary>
        /// Reads the stored objects of the exact concrete class whose index has the specified stored text value, ordered by identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="indexName">The modeled name of the index property.</param>
        /// <param name="value">The searched value, compared with the stored text without conversion.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored objects found, or an empty list when none matches.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="indexName"/> or <paramref name="value"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The class has no index named <paramref name="indexName"/>, which a caller rules out through <see cref="HasIndex"/>, or
        /// <paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.
        /// </exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<TDto>> ReadByIndexAsync(IDataStoreTransaction transaction, string indexName, string value, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);

            ArgumentNullException.ThrowIfNull(indexName);
            ArgumentNullException.ThrowIfNull(value);

            var commandText = this.QueryReadByIndexSql(indexName)
                ?? throw new ArgumentException($"The class {this.ClassKind} has no index named '{indexName}'.", nameof(indexName));

            await using var command = CreateCommand(npgsqlTransaction, commandText);

            this.AddClassKindParameter(command);

            command.Parameters.Add(new NpgsqlParameter("value", NpgsqlDbType.Text)
            {
                Value = value
            });

            return await this.ReadDtosAsync(command, cancellationToken);
        }

        /// <summary>
        /// Reads the stored object of the exact concrete class that has the specified identifier, as an <see cref="IThing"/>.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, or <see langword="null"/> when no object of the class has <paramref name="id"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IThing> ReadThingByIdAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken)
        {
            return await this.ReadByIdAsync(transaction, id, cancellationToken);
        }

        /// <summary>
        /// Reads the stored objects of the exact concrete class among the specified identifiers, as <see cref="IThing"/>.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored objects found, in no guaranteed order; identifiers with no object of the class are skipped, and an empty list of identifiers
        /// gives an empty list without a query.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<IThing>> ReadThingsByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            return await this.ReadByIdsAsync(transaction, ids, cancellationToken);
        }

        /// <summary>
        /// Stores a new object: its JSON document, one row per class of its inheritance chain and its link-table rows. The statements assign the
        /// creation and update times; the managed user references are stored as the DTO carries them.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The object to store, identified by its application-supplied <see cref="IThing.Id"/>; it receives the assigned times.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <paramref name="dto"/>, with the stored managed values the root insert returned applied to it through
        /// <see cref="ApplyStoredManagedValuesOnCreate"/>, nothing being read back; or the <see cref="DataStoreErrors"/> error, naming the class kind and the
        /// identifier, of a statement the database refuses.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database fails a statement in a way that maps to no data-store error.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<ErrorOr<TDto>> CreateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);
            ArgumentNullException.ThrowIfNull(dto);

            await using var data = new MemoryStream();

            await this.serializer.SerializeAsync(dto, data, new JsonWriterOptions(), cancellationToken);

            try
            {
                await using var command = CreateCommand(npgsqlTransaction, this.CreateSql);

                this.AddIdentityParameter(command, dto.Id);
                this.AddClassKindParameter(command);
                this.AddDataParameter(command, GetBytes(data));
                this.AddReferenceParameters(command, dto);

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);

                if (await reader.ReadAsync(cancellationToken))
                {
                    this.ApplyStoredManagedValuesOnCreate(dto, reader);
                }

                while (await reader.NextResultAsync(cancellationToken))
                {
                    // Reads every result set of the batch, so that a failure of a later statement is raised here.
                }
            }
            catch (DbException exception) when (exception.TryToDataStoreError(this.ClassKind, dto.Id, out var error))
            {
                return error;
            }

            return dto.ToErrorOr();
        }

        /// <summary>
        /// Writes the JSON document of a stored object and only the scalar reference columns and link-table rows that differ from
        /// <paramref name="dto"/>. The statements assign the update time and keep the creation-only values; the managed user references are stored
        /// as the DTO carries them, except the creator, which is kept.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The new state of the object, identified by its <see cref="IThing.Id"/>; it receives the stored managed values.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <paramref name="dto"/>, with the managed values the update stored, its times and the kept creator, applied to it through
        /// <see cref="ApplyStoredManagedValuesOnUpdate"/>, nothing being read back; the <see cref="DataStoreErrors.NotFound"/> error when no object of the
        /// class has the identifier, in which case nothing is written; or the <see cref="DataStoreErrors"/> error, naming the class kind and the
        /// identifier, of a statement the database refuses.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database fails a statement in a way that maps to no data-store error.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<ErrorOr<TDto>> UpdateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);
            ArgumentNullException.ThrowIfNull(dto);

            await using var data = new MemoryStream();

            await this.serializer.SerializeAsync(dto, data, new JsonWriterOptions(), cancellationToken);

            try
            {
                await using (var command = CreateCommand(npgsqlTransaction, this.UpdateDataSql))
                {
                    this.AddIdentityParameter(command, dto.Id);
                    this.AddClassKindParameter(command);
                    this.AddDataParameter(command, GetBytes(data));

                    await using var reader = await command.ExecuteReaderAsync(cancellationToken);

                    if (await reader.ReadAsync(cancellationToken))
                    {
                        this.ApplyStoredManagedValuesOnUpdate(dto, reader);
                    }

                    await reader.CloseAsync();

                    if (reader.RecordsAffected == 0)
                    {
                        return DataStoreErrors.NotFound(this.ClassKind, dto.Id);
                    }
                }

                await this.UpdateRelationsAsync(npgsqlTransaction, dto, cancellationToken);
            }
            catch (DbException exception) when (exception.TryToDataStoreError(this.ClassKind, dto.Id, out var error))
            {
                return error;
            }

            return dto.ToErrorOr();
        }

        /// <summary>
        /// Deletes a stored object; the database removes its inheritance rows, link rows and contained objects.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statement.</param>
        /// <param name="id">The identifier of the object to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see langword="true"/> when the object was deleted; <see langword="false"/> when no object of the class has <paramref name="id"/>; or the
        /// <see cref="DataStoreErrors"/> error, naming the class kind and the identifier, of a delete the database refuses.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database fails the statement in a way that maps to no data-store error.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<ErrorOr<bool>> DeleteAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);

            try
            {
                await using var command = CreateCommand(npgsqlTransaction, this.DeleteSql);

                this.AddIdentityParameter(command, id);
                this.AddClassKindParameter(command);

                return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
            }
            catch (DbException exception) when (exception.TryToDataStoreError(this.ClassKind, id, out var error))
            {
                return error;
            }
        }

        /// <summary>
        /// Replaces, in each specified object, every collection stored through its opposite reference with the list the data store holds, read
        /// through <see cref="ReadOppositeCollectionsSql"/> in one query for all of them and applied through
        /// <see cref="ApplyOppositeCollections"/>.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="dtos">The objects that receive the stored collections, identified by their <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// A task that completes when every object holds the stored collections; no query runs for an empty list or when
        /// <see cref="ReadOppositeCollectionsSql"/> is <see langword="null"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dtos"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task ApplyOppositeCollectionsAsync(IDataStoreTransaction transaction, IReadOnlyList<TDto> dtos, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);
            ArgumentNullException.ThrowIfNull(dtos);

            if (dtos.Count == 0 || this.ReadOppositeCollectionsSql is null)
            {
                return;
            }

            Guid[] ids = [.. dtos.Select(dto => dto.Id)];

            await using var command = CreateCommand(npgsqlTransaction, this.ReadOppositeCollectionsSql);

            this.AddIdentitiesParameter(command, ids);
            this.AddClassKindParameter(command);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetFieldValue<Guid>(reader.FieldCount - 1);

                foreach (var dto in dtos.Where(dto => dto.Id == id))
                {
                    this.ApplyOppositeCollections(dto, reader);
                }
            }
        }

        /// <summary>
        /// Queries the statement that reads the stored objects of the concrete class whose index has the bound <c>value</c>, ordered by identifier;
        /// this base implementation returns <see langword="null"/>, for a class with no index.
        /// </summary>
        /// <param name="indexName">The modeled name of the index property.</param>
        /// <returns>The statement, or <see langword="null"/> when the class has no index named <paramref name="indexName"/>.</returns>
        protected virtual string QueryReadByIndexSql(string indexName)
        {
            return null;
        }

        /// <summary>
        /// Adds the <c>id</c> parameter, bound as <see cref="NpgsqlDbType.Uuid"/>, that selects one stored object.
        /// </summary>
        /// <param name="command">The command that receives the parameter.</param>
        /// <param name="id">The identifier of the object.</param>
        protected virtual void AddIdentityParameter(NpgsqlCommand command, Guid id)
        {
            command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid)
            {
                Value = id
            });
        }

        /// <summary>
        /// Adds the <c>ids</c> parameter, bound as an array of <see cref="NpgsqlDbType.Uuid"/>, that selects several stored objects.
        /// </summary>
        /// <param name="command">The command that receives the parameter.</param>
        /// <param name="ids">The identifiers of the objects.</param>
        protected virtual void AddIdentitiesParameter(NpgsqlCommand command, IReadOnlyList<Guid> ids)
        {
            command.Parameters.Add(new NpgsqlParameter<Guid[]>("ids", ids as Guid[] ?? [.. ids]));
        }

        /// <summary>
        /// Adds the <c>class_kind</c> parameter, bound as <see cref="NpgsqlDbType.Text"/> with the value of <see cref="ClassKind"/>, that restricts
        /// the statements to objects of the exact concrete class.
        /// </summary>
        /// <param name="command">The command that receives the parameter.</param>
        protected virtual void AddClassKindParameter(NpgsqlCommand command)
        {
            command.Parameters.Add(new NpgsqlParameter("class_kind", NpgsqlDbType.Text)
            {
                Value = this.ClassKind
            });
        }

        /// <summary>
        /// Adds the <c>data</c> parameter, bound as <see cref="NpgsqlDbType.Jsonb"/>, holding the serialized JSON document.
        /// </summary>
        /// <param name="command">The command that receives the parameter.</param>
        /// <param name="data">The UTF-8 bytes of the serialized JSON document.</param>
        protected virtual void AddDataParameter(NpgsqlCommand command, ReadOnlyMemory<byte> data)
        {
            command.Parameters.Add(new NpgsqlParameter("data", NpgsqlDbType.Jsonb)
            {
                Value = data
            });
        }

        /// <summary>
        /// Adds one parameter per scalar reference column and per link-table collection of the concrete class and its ancestors.
        /// </summary>
        /// <param name="command">The command that receives the parameters.</param>
        /// <param name="dto">The object whose references are stored.</param>
        protected abstract void AddReferenceParameters(NpgsqlCommand command, TDto dto);

        /// <summary>
        /// Writes the scalar reference columns and link-table rows of a stored object that differ from <paramref name="dto"/>; this base
        /// implementation writes nothing, for a class that stores no relational state.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The new state of the object, identified by its <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when every statement has been executed.</returns>
        protected virtual Task UpdateRelationsAsync(NpgsqlTransaction transaction, TDto dto, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// Executes a relation-update batch bound to the identifier and the references of <paramref name="dto"/>.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the batch.</param>
        /// <param name="commandText">The relation-update batch to execute.</param>
        /// <param name="dto">The new state of the object, identified by its <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>A task that completes when the batch has been executed.</returns>
        protected async Task ExecuteRelationStatementsAsync(NpgsqlTransaction transaction, string commandText, TDto dto, CancellationToken cancellationToken)
        {
            await using var command = CreateCommand(transaction, commandText);

            this.AddIdentityParameter(command, dto.Id);
            this.AddReferenceParameters(command, dto);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>
        /// Applies to a created object the stored managed values that the root insert of <see cref="CreateSql"/> returned; this base
        /// implementation applies nothing, for a class with no such value.
        /// </summary>
        /// <param name="dto">The object passed in for creation, which receives the returned values.</param>
        /// <param name="reader">The reader positioned on the row that the root insert returned.</param>
        protected virtual void ApplyStoredManagedValuesOnCreate(TDto dto, NpgsqlDataReader reader)
        {
        }

        /// <summary>
        /// Applies to an updated object the stored managed values that <see cref="UpdateDataSql"/> returned, the times and the references assigned
        /// on creation only; this base implementation applies nothing, for a class with no such value.
        /// </summary>
        /// <param name="dto">The object passed in for update, which receives the returned values.</param>
        /// <param name="reader">The reader positioned on the row that the update statement returned.</param>
        protected virtual void ApplyStoredManagedValuesOnUpdate(TDto dto, NpgsqlDataReader reader)
        {
        }

        /// <summary>
        /// Applies to an object each collection stored through its opposite reference, read by position from the columns that precede the
        /// identifier in the row that <see cref="ReadOppositeCollectionsSql"/> returned; this base implementation applies nothing, for a class
        /// without such a collection.
        /// </summary>
        /// <param name="dto">The object that receives the stored collections.</param>
        /// <param name="reader">The reader positioned on the row of <paramref name="dto"/>, whose last column is its identifier.</param>
        protected virtual void ApplyOppositeCollections(TDto dto, NpgsqlDataReader reader)
        {
        }

        /// <summary>
        /// Creates a command that runs on the connection of the caller's transaction.
        /// </summary>
        /// <param name="transaction">The caller's open transaction.</param>
        /// <param name="commandText">The parameterized SQL to execute.</param>
        /// <returns>The command, enlisted in <paramref name="transaction"/>.</returns>
        private static NpgsqlCommand CreateCommand(NpgsqlTransaction transaction, string commandText)
        {
            return new NpgsqlCommand(commandText, transaction.Connection, transaction);
        }

        /// <summary>
        /// Gets the written bytes of a serialized JSON document without copying them.
        /// </summary>
        /// <param name="data">The stream holding the serialized JSON document.</param>
        /// <returns>The written bytes of <paramref name="data"/>.</returns>
        private static ReadOnlyMemory<byte> GetBytes(MemoryStream data)
        {
            return new ReadOnlyMemory<byte>(data.GetBuffer(), 0, (int)data.Length);
        }

        /// <summary>
        /// Executes a read query and deserializes the JSON document of every row it returns.
        /// </summary>
        /// <param name="command">The read query, with its parameters bound.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The DTOs the returned documents describe, in the order of the rows.</returns>
        private async Task<IReadOnlyList<TDto>> ReadDtosAsync(NpgsqlCommand command, CancellationToken cancellationToken)
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            List<TDto> dtos = [];

            while (await reader.ReadAsync(cancellationToken))
            {
                dtos.Add(this.DeSerialize(reader));
            }

            return dtos;
        }

        /// <summary>
        /// Deserializes the JSON document in the first column of the current row.
        /// </summary>
        /// <param name="reader">The reader positioned on a row.</param>
        /// <returns>The DTO the document describes.</returns>
        private TDto DeSerialize(NpgsqlDataReader reader)
        {
            using var stream = new MemoryStream(reader.GetFieldValue<byte[]>(0));

            return (TDto)this.deSerializer.DeSerialize(stream).Single();
        }
    }
}
