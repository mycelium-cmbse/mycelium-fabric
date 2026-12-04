// ------------------------------------------------------------------------------------------------
//  <copyright file="DbDataReaderExtensions.cs" company="Starion Group S.A.">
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
    using System.Data.Common;

    /// <summary>
    /// Reads the columns of the current row of a <see cref="DbDataReader"/> by name.
    /// </summary>
    public static class DbDataReaderExtensions
    {
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        extension(DbDataReader reader)
        {
            /// <summary>
            /// Reads a <c>boolean</c> column that is never <c>NULL</c>.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The value.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public bool GetBoolean(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                return reader.GetBoolean(reader.GetOrdinal(column));
            }

            /// <summary>
            /// Reads a <c>timestamptz</c> column that is never <c>NULL</c>.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The value, in UTC.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public DateTime GetDateTime(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                return reader.GetFieldValue<DateTime>(reader.GetOrdinal(column));
            }

            /// <summary>
            /// Reads a <c>uuid</c> column that is never <c>NULL</c>.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The value.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public Guid GetGuid(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                return reader.GetGuid(reader.GetOrdinal(column));
            }

            /// <summary>
            /// Reads a <c>uuid[]</c> column, <c>NULL</c> being read as no identifier.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The identifiers, in the order of the array.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public List<Guid> GetGuidList(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                var ordinal = reader.GetOrdinal(column);

                return reader.IsDBNull(ordinal) ? [] : [.. reader.GetFieldValue<Guid[]>(ordinal)];
            }

            /// <summary>
            /// Reads a <c>smallint</c> column that is never <c>NULL</c>.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The value.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public short GetInt16(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                return reader.GetInt16(reader.GetOrdinal(column));
            }

            /// <summary>
            /// Reads a nullable <c>timestamptz</c> column.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The value, in UTC, or <c>null</c>.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public DateTime? GetNullableDateTime(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                var ordinal = reader.GetOrdinal(column);

                return reader.IsDBNull(ordinal) ? null : reader.GetFieldValue<DateTime>(ordinal);
            }

            /// <summary>
            /// Reads a nullable <c>uuid</c> column.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The value, or <c>null</c>.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public Guid? GetNullableGuid(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                var ordinal = reader.GetOrdinal(column);

                return reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);
            }

            /// <summary>
            /// Reads a nullable <c>text</c> column.
            /// </summary>
            /// <param name="column">The name of the column.</param>
            /// <returns>The value, or <c>null</c>.</returns>
            /// <exception cref="ArgumentNullException">The reader is <c>null</c>.</exception>
            public string GetNullableString(string column)
            {
                ArgumentNullException.ThrowIfNull(reader);

                var ordinal = reader.GetOrdinal(column);

                return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
            }
        }
    }
}
