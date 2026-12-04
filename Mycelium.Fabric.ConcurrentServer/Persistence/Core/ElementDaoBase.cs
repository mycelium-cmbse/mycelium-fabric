// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementDaoBase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Core
{
    using System;
    using System.Collections.Generic;
    using System.Data.Common;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.Serializer.Json;

    /// <summary>
    /// Implements, once for every metaclass, the <see cref="IElementDao{TElement}"/> whose SQL a generated subclass supplies.
    /// </summary>
    /// <typeparam name="TElement">The exact data transfer object type of the metaclass.</typeparam>
    /// <remarks>
    /// The generated SQL takes the parameters <c>project_id</c>, <c>class_kind</c> and <c>version_ids</c>, and to write <c>identity_ids</c>,
    /// <c>commit_ids</c> and <c>payloads</c>, the JSON array of the payloads in the order of <c>version_ids</c>. References are kept out of
    /// <c>stored_json</c> and read back from their columns and link tables; a property the metaclass derives through a redefinition is not stored.
    /// </remarks>
    public abstract class ElementDaoBase<TElement> : DataDaoBase<TElement>, IElementDao<TElement> where TElement : class, IElement
    {
        /// <summary>
        /// The options of the writer that serializes the payloads.
        /// </summary>
        private static readonly JsonWriterOptions PayloadWriterOptions = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="ElementDaoBase{TElement}"/> class.
        /// </summary>
        /// <param name="serializer">The <see cref="ISerializer"/> that writes the stored JSON of an element.</param>
        /// <param name="deSerializer">The <see cref="IDeSerializer"/> that reads an element back from its stored JSON and references.</param>
        /// <exception cref="ArgumentNullException"><paramref name="serializer"/> or <paramref name="deSerializer"/> is <c>null</c>.</exception>
        protected ElementDaoBase(ISerializer serializer, IDeSerializer deSerializer)
        {
            this.Serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            this.DeSerializer = deSerializer ?? throw new ArgumentNullException(nameof(deSerializer));
        }

        /// <summary>
        /// Gets the query that reads the live versions with the given identifiers as one JSON array.
        /// </summary>
        protected abstract string ReadSql { get; }

        /// <summary>
        /// Gets the statement that writes versions with payload in every table of the metaclass.
        /// </summary>
        protected abstract string WriteSql { get; }

        /// <summary>
        /// Gets the <see cref="IDeSerializer"/> that reads an element back from its stored JSON and references.
        /// </summary>
        private IDeSerializer DeSerializer { get; }

        /// <summary>
        /// Gets the <see cref="ISerializer"/> that writes the stored JSON of an element.
        /// </summary>
        private ISerializer Serializer { get; }

        /// <summary>
        /// Reads, in batches of <see cref="PayloadBatching.MaxVersionCount"/>, the live versions of elements of the metaclass with any of the given identifiers.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versionIds">The identifiers of the versions that are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The elements, none for an identifier that names a deletion, another metaclass or no version, or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versionIds"/> is <c>null</c>.</exception>
        public override async Task<ErrorOr<IReadOnlyList<TElement>>> ReadAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<Guid> versionIds,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transaction);
            ArgumentNullException.ThrowIfNull(versionIds);

            List<TElement> elements = [];

            foreach (var batch in versionIds.Chunk(PayloadBatching.MaxVersionCount))
            {
                List<NpgsqlParameter> parameters = [.. this.CreateKindParameters(projectId), CreateIdentifiersParameter("version_ids", batch)];

                var documents = await transaction.ExecuteReaderAsync(this.ReadSql, parameters, ReadDocument, cancellationToken);

                if (documents.IsError)
                {
                    return documents.Errors;
                }

                elements.AddRange(documents.Value.SelectMany(this.DeSerialize));
            }

            return elements;
        }

        /// <summary>
        /// Reads, in one query, the live versions of elements of the metaclass with any of the given identifiers, as <see cref="IElement"/>s.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versionIds">The identifiers of the versions that are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The elements, none for an identifier that names a deletion, another metaclass or no version, or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versionIds"/> is <c>null</c>.</exception>
        async Task<ErrorOr<IReadOnlyList<IElement>>> IElementDao.ReadAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<Guid> versionIds,
            CancellationToken cancellationToken)
        {
            var read = await this.ReadAsync(transaction, projectId, versionIds, cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            IElement[] elements = [.. read.Value];

            return elements;
        }

        /// <summary>
        /// Writes versions of elements of the metaclass that carry a payload, in the batches <see cref="PayloadBatching"/> bounds.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versions">The versions that are written, none of them a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The outcome of the operation, or the errors the store raised.</returns>
        protected override async Task<ErrorOr<Success>> WritePayloadsAsync(ISqlTransaction transaction, Guid projectId, IReadOnlyCollection<DataVersion> versions,
            CancellationToken cancellationToken)
        {
            List<DataVersion> orderedVersions = [.. versions];
            List<byte[]> payloads = [];

            foreach (var version in orderedVersions)
            {
                await using var payload = new MemoryStream();
                await this.Serializer.SerializeAsync(version.Payload, SerializationModeKind.JSON, false, payload, PayloadWriterOptions, cancellationToken);
                payloads.Add(payload.ToArray());
            }

            foreach (var batch in PayloadBatching.Split([.. payloads.Select(payload => payload.Length)], PayloadBatching.MaxVersionCount, PayloadBatching.MaxPayloadBytes))
            {
                var (offset, length) = batch.GetOffsetAndLength(orderedVersions.Count);

                await using var array = new MemoryStream();
                array.WriteByte((byte)'[');

                for (var position = offset; position < offset + length; position++)
                {
                    if (position > offset)
                    {
                        array.WriteByte((byte)',');
                    }

                    await array.WriteAsync(payloads[position], cancellationToken);
                }

                array.WriteByte((byte)']');

                var parameters = this.CreateVersionParameters(projectId, orderedVersions.GetRange(offset, length));
                parameters.Add(CreateParameter("payloads", NpgsqlDbType.Jsonb, new ReadOnlyMemory<byte>(array.GetBuffer(), 0, (int)array.Length)));

                var written = await transaction.ExecuteNonQueryAsync(this.WriteSql, parameters, cancellationToken);

                if (written.IsError)
                {
                    return written.Errors;
                }
            }

            return Result.Success;
        }

        /// <summary>
        /// Reads the JSON array of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The UTF-8 bytes of the array.</returns>
        private static byte[] ReadDocument(DbDataReader reader) => reader.GetFieldValue<byte[]>(0);

        /// <summary>
        /// Reads the elements of one JSON array.
        /// </summary>
        /// <param name="document">The UTF-8 bytes of the array.</param>
        /// <returns>The elements of the array, in its order.</returns>
        private IEnumerable<TElement> DeSerialize(byte[] document)
        {
            using var stream = new MemoryStream(document);

            return [.. this.DeSerializer.DeSerialize(stream, SerializationModeKind.JSON, SerializationTargetKind.CORE, false).Cast<TElement>()];
        }
    }
}
