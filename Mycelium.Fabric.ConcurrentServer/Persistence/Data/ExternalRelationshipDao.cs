// ------------------------------------------------------------------------------------------------
//  <copyright file="ExternalRelationshipDao.cs" company="Starion Group S.A.">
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
    /// Writes and reads the versions of <see cref="ExternalRelationship"/> records in the SysML v2 schema of <c>SysML2.NET.Dal</c>.
    /// </summary>
    public sealed class ExternalRelationshipDao : ApiDataDaoBase<ExternalRelationship>
    {
        /// <summary>
        /// Gets the <see cref="SysML2.NET.Core.ClassKind"/> of the <see cref="ExternalRelationship"/> record.
        /// </summary>
        public override ClassKind ClassKind => ClassKind.ExternalRelationship;

        /// <summary>
        /// Gets the query that reads the live versions with the given identifiers, one row each.
        /// </summary>
        protected override string ReadSql => """
            SELECT element_version.identity_id, record.element_end, record.external_data_end, record.language, record.specification
            FROM sysml2.element_version
            JOIN sysml2.external_relationship_version AS record USING (project_id, version_id)
            WHERE element_version.project_id = @project_id
                AND element_version.version_id = ANY(@version_ids)
                AND element_version.class_kind = @class_kind
                AND NOT element_version.tombstone;
            """;

        /// <summary>
        /// Gets the statement that writes versions with payload in <c>element_version</c> and <c>external_relationship_version</c>.
        /// </summary>
        /// <remarks>
        /// The ends are references, so <c>stored_json</c> keeps only the language and the specification.
        /// </remarks>
        protected override string WriteSql => """
            WITH input AS (
                SELECT *
                FROM unnest(@version_ids, @identity_ids, @commit_ids, @element_ends, @external_data_ends, @languages, @specifications)
                    AS version(version_id, identity_id, commit_id, element_end, external_data_end, language, specification)
            ), element_version_rows AS (
                INSERT INTO sysml2.element_version (project_id, version_id, identity_id, commit_id, class_kind, stored_json)
                SELECT @project_id, input.version_id, input.identity_id, input.commit_id, @class_kind,
                    jsonb_build_object('@id', input.identity_id, '@type', 'ExternalRelationship', 'language', input.language, 'specification', input.specification)
                FROM input
            )
            INSERT INTO sysml2.external_relationship_version (project_id, version_id, element_end, external_data_end, language, specification)
            SELECT @project_id, input.version_id, input.element_end, input.external_data_end, input.language, input.specification
            FROM input;
            """;

        /// <summary>
        /// Creates the parameters that carry the ends, the language and the specification of each record.
        /// </summary>
        /// <param name="payloads">The records that are written.</param>
        /// <returns>The <c>element_ends</c>, <c>external_data_ends</c>, <c>languages</c> and <c>specifications</c> parameters.</returns>
        protected override IEnumerable<NpgsqlParameter> CreatePayloadParameters(IReadOnlyList<ExternalRelationship> payloads) =>
        [
            CreateIdentifiersParameter("element_ends", payloads.Select(payload => payload.ElementEnd)),
            CreateIdentifiersParameter("external_data_ends", payloads.Select(payload => payload.ExternalDataEnd)),
            new NpgsqlParameter<string[]>("languages", [.. payloads.Select(payload => payload.Language)]),
            new NpgsqlParameter<string[]>("specifications", [.. payloads.Select(payload => payload.Specification)])
        ];

        /// <summary>
        /// Reads the <see cref="ExternalRelationship"/> of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="ExternalRelationship"/>.</returns>
        protected override ExternalRelationship ReadData(DbDataReader reader) =>
            new()
            {
                Id = reader.GetGuid("identity_id"),
                ElementEnd = reader.GetGuid("element_end"),
                ExternalDataEnd = reader.GetGuid("external_data_end"),
                Language = reader.GetNullableString("language"),
                Specification = reader.GetNullableString("specification")
            };
    }
}
