// ------------------------------------------------------------------------------------------------
//  <copyright file="ClassKindReader.cs" company="Starion Group S.A.">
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
    using System.Threading;
    using System.Threading.Tasks;

    using Npgsql;

    /// <summary>
    /// Reads the class kinds of stored objects from the <c>fabric.thing</c> root table. It holds the class-kind query once, for
    /// <see cref="ThingRepository"/> and <see cref="TypeRepositoryBase"/>.
    /// </summary>
    [ExcludeFromCodeCoverage]
    internal static class ClassKindReader
    {
        /// <summary>
        /// The selection shared by both class-kind queries: the identifier and class kind of every stored object among the bound identifiers.
        /// </summary>
        private const string SelectClassKindsSql = """
            SELECT id, class_kind
            FROM fabric.thing
            WHERE id = ANY(@ids)
            """;

        /// <summary>
        /// The query that reads the identifier and class kind of every stored object among the bound identifiers.
        /// </summary>
        private const string ReadClassKindsSql = $"""
            {SelectClassKindsSql};
            """;

        /// <summary>
        /// The query that reads the identifier and class kind of every stored object among the bound identifiers whose class kind is among the
        /// bound class kinds.
        /// </summary>
        private const string ReadFilteredClassKindsSql = $"""
            {SelectClassKindsSql}
                AND class_kind = ANY(@class_kinds);
            """;

        /// <summary>
        /// Reads the identifier and class kind of every stored object among the specified identifiers, limited in the query to the specified
        /// class kinds when they are given.
        /// </summary>
        /// <param name="transaction">The caller's open transaction, whose connection executes the query.</param>
        /// <param name="ids">The identifiers of the objects.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <param name="classKinds">The class kinds the rows are limited to, or <see langword="null"/> for every class kind.</param>
        /// <returns>
        /// One row per stored object found, each object once and in no guaranteed order; identifiers with no object, or with an object of another
        /// class kind when <paramref name="classKinds"/> is given, are skipped, and an empty list of identifiers gives an empty list without a query.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="ids"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not the Npgsql transaction of the Functional Data server.</exception>
        /// <exception cref="NpgsqlException">The database rejects or fails the query.</exception>
        /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
        public static async Task<IReadOnlyList<(Guid Id, string ClassKind)>> ReadAsync(IDataStoreTransaction transaction, IReadOnlyList<Guid> ids,
            CancellationToken cancellationToken, IReadOnlyCollection<string> classKinds = null)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);

            ArgumentNullException.ThrowIfNull(ids);

            if (ids.Count == 0)
            {
                return [];
            }

            await using var command = new NpgsqlCommand(classKinds == null ? ReadClassKindsSql : ReadFilteredClassKindsSql,
                npgsqlTransaction.Connection, npgsqlTransaction);

            command.Parameters.Add(new NpgsqlParameter<Guid[]>("ids", ids as Guid[] ?? [.. ids]));

            if (classKinds != null)
            {
                command.Parameters.Add(new NpgsqlParameter<string[]>("class_kinds", classKinds as string[] ?? [.. classKinds]));
            }

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            List<(Guid Id, string ClassKind)> rows = [];

            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add((reader.GetGuid(0), reader.GetString(1)));
            }

            return rows;
        }
    }
}
