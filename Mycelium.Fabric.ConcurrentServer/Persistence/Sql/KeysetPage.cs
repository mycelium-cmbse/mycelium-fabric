// ------------------------------------------------------------------------------------------------
//  <copyright file="KeysetPage.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Sql
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using ErrorOr;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.PSM;

    /// <summary>
    /// Translates the §8.1.3 paging parameters into a keyset over a creation timestamp and an identifier, and the rows read back into a page.
    /// </summary>
    /// <remarks>
    /// The cursor of a row is its creation timestamp in microseconds since the Unix epoch, the resolution of <c>timestamptz</c>, and its
    /// identifier, so a cursor names one row exactly and the next page starts right after it whatever was written since.
    /// </remarks>
    public sealed class KeysetPage
    {
        /// <summary>
        /// The SQL of the creation timestamp of the records that have none, which therefore page by identifier alone.
        /// </summary>
        public const string NoTimestamp = "'epoch'::timestamptz";

        /// <summary>
        /// The largest number of microseconds since the Unix epoch that a <see cref="DateTime"/> holds.
        /// </summary>
        private static readonly long MaximumEpoch = (DateTime.MaxValue.Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerMicrosecond;

        /// <summary>
        /// Initializes a new instance of the <see cref="KeysetPage"/> class.
        /// </summary>
        /// <param name="size">The number of records of the page, zero for every record.</param>
        /// <param name="after">The cursor of the row the page starts after, if any.</param>
        /// <param name="before">The cursor of the row the page ends before, if any.</param>
        private KeysetPage(int size, (DateTime Created, Guid Id)? after, (DateTime Created, Guid Id)? before)
        {
            this.Size = size;
            this.After = after;
            this.Before = before;
        }

        /// <summary>
        /// Gets the number of records of the page, zero when the page holds every record.
        /// </summary>
        public int Size { get; }

        /// <summary>
        /// Gets the cursor of the row the page starts after, if any.
        /// </summary>
        private (DateTime Created, Guid Id)? After { get; }

        /// <summary>
        /// Gets the cursor of the row the page ends before, if any.
        /// </summary>
        private (DateTime Created, Guid Id)? Before { get; }

        /// <summary>
        /// Gets a value indicating whether the page is read backwards, from the row it ends before.
        /// </summary>
        private bool IsBackward => this.Before.HasValue && !this.After.HasValue;

        /// <summary>
        /// Gets a value indicating whether the page holds a limited number of records.
        /// </summary>
        private bool IsLimited => this.Size > 0;

        /// <summary>
        /// Creates the page that paging parameters request.
        /// </summary>
        /// <param name="queryParameters">The paging parameters; a size of zero or less requests every record.</param>
        /// <returns>The <see cref="KeysetPage"/>, or <see cref="ErrorType.Validation"/> when a cursor was not issued by this store.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameters"/> is <c>null</c>.</exception>
        public static ErrorOr<KeysetPage> From(QueryParameters queryParameters)
        {
            ArgumentNullException.ThrowIfNull(queryParameters);

            var after = Decode(queryParameters.PageAfter);
            var before = Decode(queryParameters.PageBefore);

            if (after.IsError || before.IsError)
            {
                return Error.Validation("page.cursor.invalid", "A page cursor names a row of this store.");
            }

            return new KeysetPage(Math.Max(queryParameters.PageSize, 0), after.Value, before.Value);
        }

        /// <summary>
        /// Writes the condition that keeps the rows of the page, adding the parameters it refers to.
        /// </summary>
        /// <param name="createdColumn">The SQL of the creation timestamp of a row.</param>
        /// <param name="idColumn">The SQL of the identifier of a row.</param>
        /// <param name="parameters">The parameters of the query, which the cursors are added to.</param>
        /// <returns>The SQL condition.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <c>null</c>.</exception>
        public string Condition(string createdColumn, string idColumn, ICollection<NpgsqlParameter> parameters)
        {
            ArgumentNullException.ThrowIfNull(parameters);

            List<string> bounds = [];

            if (this.After is var (afterCreated, afterId))
            {
                parameters.Add(new NpgsqlParameter("page_after_created", NpgsqlDbType.TimestampTz) { Value = afterCreated });
                parameters.Add(new NpgsqlParameter("page_after_id", NpgsqlDbType.Uuid) { Value = afterId });
                bounds.Add($"({createdColumn}, {idColumn}) > (@page_after_created, @page_after_id)");
            }

            if (this.Before is var (beforeCreated, beforeId))
            {
                parameters.Add(new NpgsqlParameter("page_before_created", NpgsqlDbType.TimestampTz) { Value = beforeCreated });
                parameters.Add(new NpgsqlParameter("page_before_id", NpgsqlDbType.Uuid) { Value = beforeId });
                bounds.Add($"({createdColumn}, {idColumn}) < (@page_before_created, @page_before_id)");
            }

            return bounds.Count == 0 ? "TRUE" : string.Join(" AND ", bounds);
        }

        /// <summary>
        /// Writes the ordering and, for a limited page, the limit that reads one row beyond it to tell whether more follow.
        /// </summary>
        /// <param name="createdColumn">The SQL of the creation timestamp of a row.</param>
        /// <param name="idColumn">The SQL of the identifier of a row.</param>
        /// <returns>The SQL <c>ORDER BY</c> clause, followed by the <c>LIMIT</c> clause of a limited page.</returns>
        public string OrderAndLimit(string createdColumn, string idColumn)
        {
            var direction = this.IsBackward ? " DESC" : string.Empty;
            var orderBy = $"ORDER BY {createdColumn}{direction}, {idColumn}{direction}";

            return this.IsLimited ? $"{orderBy} LIMIT {this.Size + 1L}" : orderBy;
        }

        /// <summary>
        /// Selects the page among identities held in memory, bounded, ordered and limited as <see cref="Condition"/> and <see cref="OrderAndLimit"/> do in SQL.
        /// </summary>
        /// <param name="keys">The identities, without creation timestamp.</param>
        /// <returns>The <see cref="PagedResult{T}"/> of the identities, in ascending order.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="keys"/> is <c>null</c>.</exception>
        public PagedResult<Guid> Select(IEnumerable<Guid> keys)
        {
            ArgumentNullException.ThrowIfNull(keys);

            var bounded = keys.Distinct().Where(this.IsWithinBounds);
            var ordered = this.IsBackward ? bounded.OrderDescending() : bounded.Order();

            return this.ToResult([.. this.IsLimited ? ordered.Take(this.Size + 1) : ordered], key => (DateTime.UnixEpoch, key));
        }

        /// <summary>
        /// Turns the rows read with <see cref="OrderAndLimit"/> into the page, with the cursors of the pages around it.
        /// </summary>
        /// <typeparam name="T">The type of the records.</typeparam>
        /// <param name="rows">The rows, in the order they were read.</param>
        /// <param name="cursorOf">Selects the creation timestamp and the identifier of a row.</param>
        /// <returns>The <see cref="PagedResult{T}"/>, its records in ascending order.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="rows"/> or <paramref name="cursorOf"/> is <c>null</c>.</exception>
        public PagedResult<T> ToResult<T>(IReadOnlyList<T> rows, Func<T, (DateTime Created, Guid Id)> cursorOf)
        {
            ArgumentNullException.ThrowIfNull(rows);
            ArgumentNullException.ThrowIfNull(cursorOf);

            var hasMore = this.IsLimited && rows.Count > this.Size;
            List<T> records = [.. this.IsLimited ? rows.Take(this.Size) : rows];

            if (this.IsBackward)
            {
                records.Reverse();
            }

            var hasPrevious = this.IsBackward ? hasMore : this.After.HasValue;
            var hasNext = this.IsBackward ? this.Before.HasValue : hasMore;

            return new PagedResult<T>
            {
                Records = records,
                Previous = hasPrevious && records.Count > 0 ? Encode(cursorOf(records[0])) : null,
                Next = hasNext && records.Count > 0 ? Encode(cursorOf(records[^1])) : null
            };
        }

        /// <summary>
        /// Decodes a page cursor.
        /// </summary>
        /// <param name="page">The <see cref="Page"/>, if any.</param>
        /// <returns>The creation timestamp and the identifier the cursor names, <c>null</c> without cursor, or an error when it is malformed.</returns>
        private static ErrorOr<(DateTime Created, Guid Id)?> Decode(Page? page)
        {
            (DateTime Created, Guid Id)? cursor = null;

            if (!page.HasValue)
            {
                return cursor;
            }

            if (!page.Value.TryDecode(out var epoch, out var identifier) || epoch > MaximumEpoch)
            {
                return Error.Validation();
            }

            cursor = (new DateTime(DateTime.UnixEpoch.Ticks + epoch * TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc), identifier);

            return cursor;
        }

        /// <summary>
        /// Encodes the cursor of a row.
        /// </summary>
        /// <param name="cursor">The creation timestamp and the identifier of the row.</param>
        /// <returns>The <see cref="Page"/>.</returns>
        private static Page Encode((DateTime Created, Guid Id) cursor) =>
            Page.FromCursor((cursor.Created.ToUniversalTime().Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerMicrosecond, cursor.Id);

        /// <summary>
        /// Tells whether an identity without creation timestamp lies strictly between the cursors of the page.
        /// </summary>
        /// <param name="key">The identity.</param>
        /// <returns><c>true</c> when the identity is after the <see cref="After"/> cursor and before the <see cref="Before"/> cursor that are set.</returns>
        private bool IsWithinBounds(Guid key) =>
            (this.After is not { } after || (DateTime.UnixEpoch, key).CompareTo(after) > 0) && (this.Before is not { } before || (DateTime.UnixEpoch, key).CompareTo(before) < 0);
    }
}
