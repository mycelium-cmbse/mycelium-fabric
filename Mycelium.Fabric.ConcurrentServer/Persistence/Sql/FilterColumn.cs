// ------------------------------------------------------------------------------------------------
//  <copyright file="FilterColumn.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Sql
{
    using NpgsqlTypes;

    /// <summary>
    /// Names the column a filtered property is stored in.
    /// </summary>
    /// <param name="Sql">The SQL of the column, qualified by the alias of its table.</param>
    /// <param name="Type">The <see cref="NpgsqlDbType"/> of the column: <see cref="NpgsqlDbType.Uuid"/> or <see cref="NpgsqlDbType.Text"/>.</param>
    public readonly record struct FilterColumn(string Sql, NpgsqlDbType Type);
}
