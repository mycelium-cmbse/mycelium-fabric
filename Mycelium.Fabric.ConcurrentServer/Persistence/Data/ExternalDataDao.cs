// ------------------------------------------------------------------------------------------------
//  <copyright file="ExternalDataDao.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Data
{
    using System.Collections.Generic;
    using System.Data.Common;
    using System.Linq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using Npgsql;

    using SysML2.NET.Core;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Writes and reads the versions of <see cref="ExternalData"/> records in the SysML v2 schema of <c>SysML2.NET.Dal</c>.
    /// </summary>
    public sealed class ExternalDataDao : ApiDataDaoBase<ExternalData>
    {
        /// <summary>
        /// Gets the <see cref="SysML2.NET.Core.ClassKind"/> of the <see cref="ExternalData"/> record.
        /// </summary>
        public override ClassKind ClassKind => ClassKind.ExternalData;

        /// <summary>
        /// Gets the query that reads the live versions with the given identifiers, one row each.
        /// </summary>
        protected override string ReadSql => """
            SELECT element_version.identity_id, record.resource_identifier
            FROM sysml2.element_version
            JOIN sysml2.external_data_version AS record USING (project_id, version_id)
            WHERE element_version.project_id = @project_id
                AND element_version.version_id = ANY(@version_ids)
                AND element_version.class_kind = @class_kind
                AND NOT element_version.tombstone;
            """;

        /// <summary>
        /// Gets the statement that writes versions with payload in <c>element_version</c> and <c>external_data_version</c>.
        /// </summary>
        protected override string WriteSql => """
            WITH input AS (
                SELECT *
                FROM unnest(@version_ids, @identity_ids, @commit_ids, @resource_identifiers)
                    AS version(version_id, identity_id, commit_id, resource_identifier)
            ), element_version_rows AS (
                INSERT INTO sysml2.element_version (project_id, version_id, identity_id, commit_id, class_kind, stored_json)
                SELECT @project_id, input.version_id, input.identity_id, input.commit_id, @class_kind,
                    jsonb_build_object('@id', input.identity_id, '@type', 'ExternalData', 'resourceIdentifier', input.resource_identifier)
                FROM input
            )
            INSERT INTO sysml2.external_data_version (project_id, version_id, resource_identifier)
            SELECT @project_id, input.version_id, input.resource_identifier
            FROM input;
            """;

        /// <summary>
        /// Creates the parameter that carries the resource identifier of each record.
        /// </summary>
        /// <param name="payloads">The records that are written.</param>
        /// <returns>The <c>resource_identifiers</c> parameter.</returns>
        protected override IEnumerable<NpgsqlParameter> CreatePayloadParameters(IReadOnlyList<ExternalData> payloads) =>
            [new NpgsqlParameter<string[]>("resource_identifiers", [.. payloads.Select(payload => payload.ResourceIdentifier)])];

        /// <summary>
        /// Reads the <see cref="ExternalData"/> of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="ExternalData"/>.</returns>
        protected override ExternalData ReadData(DbDataReader reader) =>
            new() { Id = reader.GetGuid("identity_id"), ResourceIdentifier = reader.GetNullableString("resource_identifier") };
    }
}
