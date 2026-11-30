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
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using Npgsql;

    using NpgsqlTypes;

    /// <summary>
    /// Implements the <see cref="IDao{TDto}"/> operations once for the generated data access objects. Each generated data access object supplies the
    /// class kind and statements of its concrete class and binds their reference parameters; this base binds the <c>id</c>, <c>ids</c>,
    /// <c>class_kind</c>, <c>data</c> and <c>value</c> parameters, decides which bindings each command uses, implements the untyped reads of
    /// <see cref="IBaseDao"/> and writes no SQL. Its public operations recover the <see cref="NpgsqlTransaction"/> that the supplied
    /// <see cref="IDataStoreTransaction"/> carries; its protected members take that <see cref="NpgsqlTransaction"/>. Before a create or update it
    /// reads the acting user once from the <see cref="IManagedValueProvider"/> and passes it to the managed-value overrides of the generated data
    /// access object; it names no managed property and assigns no time.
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
        /// The provider of the acting user's identifier, assigned to the managed user references of a created or updated object.
        /// </summary>
        private readonly IManagedValueProvider managedValueProvider;

        /// <summary>
        /// Initializes a new instance of the <see cref="DaoBase{TDto}"/> class.
        /// </summary>
        /// <param name="serializer">The serializer that produces the JSON document stored in the <c>data</c> column.</param>
        /// <param name="deSerializer">The deserializer that turns a stored JSON document back into a DTO.</param>
        /// <param name="managedValueProvider">
        /// The provider of the acting user's identifier, assigned to the managed user references of a created or updated object.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="serializer"/>, <paramref name="deSerializer"/> or <paramref name="managedValueProvider"/> is null.
        /// </exception>
        protected DaoBase(ISerializer serializer, IDeSerializer deSerializer, IManagedValueProvider managedValueProvider)
        {
            this.serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            this.deSerializer = deSerializer ?? throw new ArgumentNullException(nameof(deSerializer));
            this.managedValueProvider = managedValueProvider ?? throw new ArgumentNullException(nameof(managedValueProvider));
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
        /// Reads every stored object of the exact concrete class, ordered by identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored objects, or an empty list when none exists.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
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
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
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
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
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
        /// Reads the stored objects of the exact concrete class whose «index» property named <paramref name="indexName"/> has the stored text
        /// <paramref name="value"/>, compared without conversion and ordered by identifier.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="indexName">The modeled name of the «index» property searched.</param>
        /// <param name="value">The stored text form of the searched value, bound as the <c>value</c> parameter.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The matching objects, or an empty list when none matches.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="indexName"/> or <paramref name="value"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="transaction"/> is not a transaction opened by the Functional Data database handler, or
        /// <see cref="QueryReadByIndexSql"/> gives no statement for <paramref name="indexName"/>.
        /// </exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<TDto>> ReadByIndexAsync(IDataStoreTransaction transaction, string indexName, string value, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);
            ArgumentNullException.ThrowIfNull(indexName);
            ArgumentNullException.ThrowIfNull(value);

            var commandText = this.QueryReadByIndexSql(indexName)
                ?? throw new ArgumentException($"The class {this.ClassKind} has no index named {indexName}.", nameof(indexName));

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
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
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
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<IReadOnlyList<IThing>> ReadThingsByIdsAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            return await this.ReadByIdsAsync(transaction, ids, cancellationToken);
        }

        /// <summary>
        /// Assigns the acting user to the managed user references of a new object, then stores it: its JSON document, one row per class of its
        /// inheritance chain and its link-table rows. The statements assign the creation and update times.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The object to store, identified by its application-supplied <see cref="IThing.Id"/>; it receives the acting user.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The stored object, read back in the same transaction with the values the database assigned.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="InvalidOperationException">No acting user is known for the current unit of work.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<TDto> CreateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);
            ArgumentNullException.ThrowIfNull(dto);

            this.AssignManagedValuesOnCreate(dto, this.managedValueProvider.QueryActingUserId());

            await using var data = new MemoryStream();

            await this.serializer.SerializeAsync(dto, data, new JsonWriterOptions(), cancellationToken);

            await using (var command = CreateCommand(npgsqlTransaction, this.CreateSql))
            {
                this.AddIdentityParameter(command, dto.Id);
                this.AddClassKindParameter(command);
                this.AddDataParameter(command, GetBytes(data));
                this.AddReferenceParameters(command, dto);

                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            return await this.ReadByIdAsync(transaction, dto.Id, cancellationToken);
        }

        /// <summary>
        /// Assigns the acting user to the managed user references of a stored object, then writes its JSON document and only the scalar reference
        /// columns and link-table rows that differ from <paramref name="dto"/>. The statements assign the update time and keep the creation-only
        /// values.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statements.</param>
        /// <param name="dto">The new state of the object, identified by its <see cref="IThing.Id"/>; it receives the acting user.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The stored object, read back in the same transaction with the values the database assigned; <see langword="null"/> when no object of the
        /// class has the identifier, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dto"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="InvalidOperationException">No acting user is known for the current unit of work.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails a statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<TDto> UpdateAsync(IDataStoreTransaction transaction, TDto dto, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);
            ArgumentNullException.ThrowIfNull(dto);

            this.AssignManagedValuesOnUpdate(dto, this.managedValueProvider.QueryActingUserId());

            await using var data = new MemoryStream();

            await this.serializer.SerializeAsync(dto, data, new JsonWriterOptions(), cancellationToken);

            await using (var command = CreateCommand(npgsqlTransaction, this.UpdateDataSql))
            {
                this.AddIdentityParameter(command, dto.Id);
                this.AddClassKindParameter(command);
                this.AddDataParameter(command, GetBytes(data));

                if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
                {
                    return null;
                }
            }

            await this.UpdateRelationsAsync(npgsqlTransaction, dto, cancellationToken);

            return await this.ReadByIdAsync(transaction, dto.Id, cancellationToken);
        }

        /// <summary>
        /// Deletes a stored object; the database removes its inheritance rows, link rows and contained objects.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the statement.</param>
        /// <param name="id">The identifier of the object to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see langword="true"/> when the object was deleted; <see langword="false"/> when no object of the class has <paramref name="id"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not a transaction opened by the Functional Data database handler.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the statement.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public async Task<bool> DeleteAsync(IDataStoreTransaction transaction, Guid id, CancellationToken cancellationToken)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);

            await using var command = CreateCommand(npgsqlTransaction, this.DeleteSql);

            this.AddIdentityParameter(command, id);
            this.AddClassKindParameter(command);

            return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        }

        /// <summary>
        /// Queries the statement that reads the stored objects of the concrete class whose «index» property named <paramref name="indexName"/> has
        /// the bound <c>value</c>; this base implementation gives none, for a class with no «index» property.
        /// </summary>
        /// <param name="indexName">The modeled name of the «index» property searched.</param>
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
        /// Assigns the acting user to the managed user references a new object receives on creation; this base implementation assigns nothing, for a
        /// class with no such reference.
        /// </summary>
        /// <param name="dto">The object to store.</param>
        /// <param name="actingUserId">The identifier of the acting user, read once from the <see cref="IManagedValueProvider"/>.</param>
        protected virtual void AssignManagedValuesOnCreate(TDto dto, Guid actingUserId)
        {
        }

        /// <summary>
        /// Assigns the acting user to the managed user references a stored object receives on update; this base implementation assigns nothing, for
        /// a class with no such reference.
        /// </summary>
        /// <param name="dto">The new state of the object.</param>
        /// <param name="actingUserId">The identifier of the acting user, read once from the <see cref="IManagedValueProvider"/>.</param>
        protected virtual void AssignManagedValuesOnUpdate(TDto dto, Guid actingUserId)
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
