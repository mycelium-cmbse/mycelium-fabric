// ------------------------------------------------------------------------------------------------
//  <copyright file="DiffMergeApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Http;
    using Mycelium.Fabric.ConcurrentServer.Serialization;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    using SysML2.NET.PIM;
    using SysML2.NET.PSM;
    using SysML2.NET.PSM.DTO;

    /// <summary>
    /// Handlers of the diff and merge routes.
    /// </summary>
    /// <remarks>
    /// Binds <c>ProjectDataVersioningService</c> <c>diffCommits</c> and <c>mergeIntoBranch</c> (Systems Modeling API and Services 1.0 §7.2.3) to their §8.1.3 endpoints.
    /// </remarks>
    public partial class DiffMergeApi : ApiBase
    {
        /// <summary>
        /// The comma-separated query parameter naming the commits to merge.
        /// </summary>
        private const string SourceCommitIdParameter = "sourceCommitId";

        /// <summary>
        /// The query parameter carrying the description of the merged commit.
        /// </summary>
        private const string DescriptionParameter = "description";

        /// <summary>
        /// The query parameter naming the base commit of a difference.
        /// </summary>
        private const string BaseCommitIdParameter = "baseCommitId";

        /// <summary>
        /// The query parameter filtering the reported changes by <c>ChangeType</c>.
        /// </summary>
        private const string ChangeTypesParameter = "changeTypes";

        /// <summary>
        /// Handles <c>POST /projects/{projectId}/branches/{targetBranchId}/merge</c>: <c>ProjectDataVersioningService::mergeIntoBranch</c> (Systems Modeling API and Services 1.0 §7.2.3).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="projectId">The project identifier.</param>
        /// <param name="targetBranchId">The identifier of the branch merged into.</param>
        /// <param name="resolution">The optional conflict resolution Data from the request body.</param>
        /// <param name="versioningService">The <see cref="IProjectDataVersioningService"/>.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <remarks>
        /// Commits to merge come from the required <c>sourceCommitId</c> query parameter; the target branch and those commits must belong to the project, since
        /// <c>mergeIntoBranch</c> takes no project. A merge answers <c>201</c> with its commit, read back as a whole record, or <c>409</c> with the conflicts.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(SysML2.NET.PSM.DTO.Error), StatusCodes.Status500InternalServerError)]
        private static async Task Merge(HttpContext context, Guid projectId, Guid targetBranchId, DataBody resolution,
            [FromServices] IProjectDataVersioningService versioningService, ILogger<DiffMergeApi> logger)
        {
            const string operationId = "merge";

            ArgumentNullException.ThrowIfNull(context);

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("{OperationId} invoked for project {ProjectId} and target branch {TargetBranchId}", operationId, projectId, targetBranchId);
            }

            try
            {
                var commitsToMerge = context.Request.ReadIds(SourceCommitIdParameter);

                if (commitsToMerge.IsError)
                {
                    await Failed(context, operationId, commitsToMerge.Errors);

                    return;
                }

                if (commitsToMerge.Value.Count == 0)
                {
                    await Invalid(context, operationId, $"{SourceCommitIdParameter}.missing", $"The '{SourceCommitIdParameter}' query parameter is required.");

                    return;
                }

                if (resolution.Content.IsError)
                {
                    await Failed(context, operationId, resolution.Content.Errors);

                    return;
                }

                var scope = await InProjectAsync(versioningService, projectId, targetBranchId, commitsToMerge.Value, context.RequestAborted);

                if (scope.IsError)
                {
                    await Failed(context, operationId, scope.Errors);

                    return;
                }

                var outcome = await versioningService.MergeIntoBranchAsync(targetBranchId, commitsToMerge.Value, resolution.Content.Value,
                    context.Request.Query[DescriptionParameter], context.RequestAborted);

                if (outcome.IsError)
                {
                    await Failed(context, operationId, outcome.Errors);

                    return;
                }

                var mergeCommit = await ReadMergeCommitAsync(versioningService, projectId, outcome.Value, context.RequestAborted);

                if (mergeCommit.IsError)
                {
                    await Failed(context, operationId, mergeCommit.Errors);

                    return;
                }

                // The store keeps no alias, name or description of a data identity, so its record carries its identifier only.
                var conflicts = outcome.Value.Conflict.Select(identityId => new SysML2.NET.PIM.DTO.DataIdentity { Id = identityId });

                await MergeResultMapper.ToPsm(outcome.Value, mergeCommit.Value, conflicts).Match(commit => Negotiated(context, commit, StatusCodes.Status201Created),
                    conflict => Negotiated(context, conflict, StatusCodes.Status409Conflict));
            }
            catch (Exception exception)
            {
                await Failure(context, operationId, exception, logger);
            }
        }

        /// <summary>
        /// Handles <c>GET /projects/{projectId}/commits/{compareCommitId}/diff</c>: <c>ProjectDataVersioningService::diffCommits</c> (Systems Modeling API and Services 1.0 §7.2.3).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="projectId">The project identifier.</param>
        /// <param name="compareCommitId">The identifier of the commit compared against the base commit.</param>
        /// <param name="versioningService">The <see cref="IProjectDataVersioningService"/>.</param>
        /// <param name="elementGraphService">The <see cref="IElementGraphService"/> that computes the derived properties a client prefers.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <remarks>
        /// The base commit comes from the required <c>baseCommitId</c> query parameter; both commits must belong to the project, since <c>diffCommits</c> takes
        /// no project. The <c>changeTypes</c> query parameter is an extension of the OpenAPI document carrying the §7.2.3 <c>changeTypes</c> argument. Each difference
        /// embeds the versions it references, read once per page.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(SysML2.NET.PSM.DTO.Error), StatusCodes.Status500InternalServerError)]
        private static async Task Diff(HttpContext context, Guid projectId, Guid compareCommitId, [FromServices] IProjectDataVersioningService versioningService,
            [FromServices] IElementGraphService elementGraphService, ILogger<DiffMergeApi> logger)
        {
            const string operationId = "diff";

            ArgumentNullException.ThrowIfNull(context);

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("{OperationId} invoked for project {ProjectId} and compare commit {CompareCommitId}", operationId, projectId, compareCommitId);
            }

            try
            {
                var baseCommitId = context.Request.ReadRequiredId(BaseCommitIdParameter);

                if (baseCommitId.IsError)
                {
                    await Failed(context, operationId, baseCommitId.Errors);

                    return;
                }

                var changeTypes = context.Request.ReadChangeTypes(ChangeTypesParameter);

                if (changeTypes.IsError)
                {
                    await Failed(context, operationId, changeTypes.Errors);

                    return;
                }

                var scope = await InProjectAsync(versioningService, projectId, null, [baseCommitId.Value, compareCommitId], context.RequestAborted);

                if (scope.IsError)
                {
                    await Failed(context, operationId, scope.Errors);

                    return;
                }

                await PagedAsync(context, operationId, queryParameters => DiffAsync(context, versioningService, elementGraphService, projectId, baseCommitId.Value,
                    compareCommitId, changeTypes.Value, queryParameters));
            }
            catch (Exception exception)
            {
                await Failure(context, operationId, exception, logger);
            }
        }

        /// <summary>
        /// Reads one page of differences with the versions they reference, mapped onto the response models that embed them.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="versioningService">The <see cref="IProjectDataVersioningService"/>.</param>
        /// <param name="elementGraphService">The <see cref="IElementGraphService"/> that computes the derived properties a client prefers.</param>
        /// <param name="projectId">The project identifier.</param>
        /// <param name="baseCommitId">The identifier of the commit compared against.</param>
        /// <param name="compareCommitId">The identifier of the commit that is compared.</param>
        /// <param name="changeTypes">The kinds of difference to keep.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <returns>The page of response models, or the errors of the first read that failed.</returns>
        /// <remarks>
        /// The derived properties of a base version are computed at the base commit, those of a compare version at the compare commit.
        /// </remarks>
        private static async Task<ErrorOr<PagedResult<DataDifference>>> DiffAsync(HttpContext context, IProjectDataVersioningService versioningService,
            IElementGraphService elementGraphService, Guid projectId, Guid baseCommitId, Guid compareCommitId, IReadOnlyList<ChangeType> changeTypes,
            QueryParameters queryParameters)
        {
            VaryByPreference(context);

            var cancellationToken = context.RequestAborted;
            var differences = await versioningService.DiffCommitsAsync(baseCommitId, compareCommitId, changeTypes, queryParameters, cancellationToken);

            if (differences.IsError)
            {
                return differences.Errors;
            }

            var records = differences.Value.Records;
            List<Guid?> referenced = [.. records.Select(difference => difference.BaseData), .. records.Select(difference => difference.CompareData)];
            HashSet<Guid> versionIds = [.. referenced.Where(versionId => versionId.HasValue).Select(versionId => versionId.Value)];

            if (versionIds.Count == 0)
            {
                return ToPsm(differences.Value, []);
            }

            HashSet<Guid> baseVersionIds = [.. records.Where(difference => difference.BaseData.HasValue).Select(difference => difference.BaseData.Value)];
            var versions = await versioningService.GetDataVersionsByIdsAsync(projectId, versionIds, cancellationToken);

            versions = await WithDerivedPropertiesAsync(context, elementGraphService, projectId, baseCommitId, versions,
                (graph, versionsRead, token) => WithDerivedProperties(graph, versionsRead, baseVersionIds.Contains, token));

            versions = await WithDerivedPropertiesAsync(context, elementGraphService, projectId, compareCommitId, versions,
                (graph, versionsRead, token) => WithDerivedProperties(graph, versionsRead, versionId => !baseVersionIds.Contains(versionId), token));

            return versions.IsError ? versions.Errors : ToPsm(differences.Value, versions.Value);
        }

        /// <summary>
        /// Checks that a branch and commits belong to a project, through the project-scoped reads of the versioning service.
        /// </summary>
        /// <param name="versioningService">The <see cref="IProjectDataVersioningService"/>.</param>
        /// <param name="projectId">The project identifier.</param>
        /// <param name="branchId">The branch identifier, or <c>null</c> when no branch is involved.</param>
        /// <param name="commitIds">The commit identifiers.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> of the request.</param>
        /// <returns>Success, or the errors of the first read that failed.</returns>
        private static async Task<ErrorOr<Success>> InProjectAsync(IProjectDataVersioningService versioningService, Guid projectId, Guid? branchId,
            IEnumerable<Guid> commitIds, CancellationToken cancellationToken)
        {
            if (branchId.HasValue)
            {
                var branch = await versioningService.GetBranchByIdAsync(projectId, branchId.Value, cancellationToken);

                if (branch.IsError)
                {
                    return branch.Errors;
                }
            }

            foreach (var commitId in commitIds)
            {
                var commit = await versioningService.GetCommitByIdAsync(projectId, commitId, cancellationToken);

                if (commit.IsError)
                {
                    return commit.Errors;
                }
            }

            return Result.Success;
        }

        /// <summary>
        /// Reads the commit a merge produced, none when it reported conflicts.
        /// </summary>
        /// <param name="versioningService">The <see cref="IProjectDataVersioningService"/>.</param>
        /// <param name="projectId">The project identifier.</param>
        /// <param name="result">The outcome of the merge.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> of the request.</param>
        /// <returns>The merge commit as a whole record, or the errors that prevented reading it.</returns>
        private static async Task<ErrorOr<IReadOnlyList<SysML2.NET.PIM.DTO.Commit>>> ReadMergeCommitAsync(IProjectDataVersioningService versioningService, Guid projectId,
            SysML2.NET.PIM.DTO.MergeResult result, CancellationToken cancellationToken)
        {
            if (result.Conflict.Count > 0 || result.MergeCommit is null)
            {
                return Array.Empty<SysML2.NET.PIM.DTO.Commit>();
            }

            var commit = await versioningService.GetCommitByIdAsync(projectId, result.MergeCommit.Value, cancellationToken);

            if (commit.IsError)
            {
                return commit.Errors;
            }

            SysML2.NET.PIM.DTO.Commit[] commits = [commit.Value];

            return commits;
        }

        /// <summary>
        /// Maps a page of differences onto the response models, embedding the versions they reference.
        /// </summary>
        /// <param name="page">The page of differences.</param>
        /// <param name="versions">The versions the differences reference.</param>
        /// <returns>The page of response models.</returns>
        private static PagedResult<DataDifference> ToPsm(PagedResult<SysML2.NET.PIM.DTO.DataDifference> page, IEnumerable<SysML2.NET.PIM.DTO.DataVersion> versions)
        {
            List<SysML2.NET.PIM.DTO.DataVersion> referenced = [.. versions];

            return new PagedResult<DataDifference>
            {
                Records = [.. page.Records.Select(record => ToPsm(record, referenced))],
                Next = page.Next,
                Previous = page.Previous
            };
        }

        /// <summary>
        /// Maps a difference onto its response model, embedding the versions it references.
        /// </summary>
        /// <param name="record">The difference.</param>
        /// <param name="versions">The versions among which the referenced ones are resolved.</param>
        /// <returns>The response model.</returns>
        private static DataDifference ToPsm(SysML2.NET.PIM.DTO.DataDifference record, IEnumerable<SysML2.NET.PIM.DTO.DataVersion> versions)
        {
            var difference = new DataDifference();
            difference.FromPim(record, versions);

            return difference;
        }

        /// <summary>
        /// Replaces the element payloads of the selected versions by those carrying their derived properties.
        /// </summary>
        /// <param name="graph">The <see cref="ElementGraph"/> of the commit the selected versions are compared at.</param>
        /// <param name="versions">The versions the differences reference.</param>
        /// <param name="isSelected">Whether a version, by identifier, is compared at the commit of <paramref name="graph"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> of the request.</param>
        /// <returns>The <paramref name="versions"/>.</returns>
        private static IReadOnlyList<SysML2.NET.PIM.DTO.DataVersion> WithDerivedProperties(ElementGraph graph, IReadOnlyList<SysML2.NET.PIM.DTO.DataVersion> versions,
            Func<Guid, bool> isSelected, CancellationToken cancellationToken)
        {
            DerivePayloads(graph, [.. versions.Where(version => isSelected(version.Id))], cancellationToken);

            return versions;
        }
    }
}
