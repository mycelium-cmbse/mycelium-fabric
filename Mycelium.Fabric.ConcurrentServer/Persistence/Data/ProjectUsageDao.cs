// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectUsageDao.cs" company="Starion Group S.A.">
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
    /// Writes and reads the versions of <see cref="ProjectUsage"/> records in the SysML v2 schema of <c>SysML2.NET.Dal</c>.
    /// </summary>
    public sealed class ProjectUsageDao : ApiDataDaoBase<ProjectUsage>
    {
        /// <summary>
        /// Gets the <see cref="SysML2.NET.Core.ClassKind"/> of the <see cref="ProjectUsage"/> record.
        /// </summary>
        public override ClassKind ClassKind => ClassKind.ProjectUsage;

        /// <summary>
        /// Gets the query that reads the live versions with the given identifiers, one row each.
        /// </summary>
        protected override string ReadSql => """
            SELECT element_version.identity_id, record.used_project, record.used_project_commit
            FROM sysml2.element_version
            JOIN sysml2.project_usage_version AS record USING (project_id, version_id)
            WHERE element_version.project_id = @project_id
                AND element_version.version_id = ANY(@version_ids)
                AND element_version.class_kind = @class_kind
                AND NOT element_version.tombstone;
            """;

        /// <summary>
        /// Gets the statement that writes versions with payload in <c>element_version</c> and <c>project_usage_version</c>.
        /// </summary>
        /// <remarks>
        /// Both properties are references, so <c>stored_json</c> keeps only the identifier and the type.
        /// </remarks>
        protected override string WriteSql => """
            WITH input AS (
                SELECT *
                FROM unnest(@version_ids, @identity_ids, @commit_ids, @used_projects, @used_project_commits)
                    AS version(version_id, identity_id, commit_id, used_project, used_project_commit)
            ), element_version_rows AS (
                INSERT INTO sysml2.element_version (project_id, version_id, identity_id, commit_id, class_kind, stored_json)
                SELECT @project_id, input.version_id, input.identity_id, input.commit_id, @class_kind,
                    jsonb_build_object('@id', input.identity_id, '@type', 'ProjectUsage')
                FROM input
            )
            INSERT INTO sysml2.project_usage_version (project_id, version_id, used_project, used_project_commit)
            SELECT @project_id, input.version_id, input.used_project, input.used_project_commit
            FROM input;
            """;

        /// <summary>
        /// Creates the parameters that carry the used project and the used commit of each record.
        /// </summary>
        /// <param name="payloads">The records that are written.</param>
        /// <returns>The <c>used_projects</c> and <c>used_project_commits</c> parameters.</returns>
        protected override IEnumerable<NpgsqlParameter> CreatePayloadParameters(IReadOnlyList<ProjectUsage> payloads) =>
        [
            CreateIdentifiersParameter("used_projects", payloads.Select(payload => payload.UsedProject)),
            CreateIdentifiersParameter("used_project_commits", payloads.Select(payload => payload.UsedProjectCommit))
        ];

        /// <summary>
        /// Reads the <see cref="ProjectUsage"/> of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="ProjectUsage"/>.</returns>
        protected override ProjectUsage ReadData(DbDataReader reader) =>
            new() { Id = reader.GetGuid("identity_id"), UsedProject = reader.GetGuid("used_project"), UsedProjectCommit = reader.GetGuid("used_project_commit") };
    }
}
