// ------------------------------------------------------------------------------------------------
//  <copyright file="RelationshipApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Modules
{
    using System;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Http;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    using SysML2.NET.PSM.DTO;

    /// <summary>
    /// Handlers of the Relationship routes.
    /// </summary>
    /// <remarks>
    /// Binds <c>ElementNavigationService::getRelationshipsByRelatedElement</c> (Systems Modeling API and Services 1.0 §7.2.2) to its §8.1.3 endpoint.
    /// </remarks>
    public partial class RelationshipApi : ApiBase
    {
        /// <summary>
        /// Handles <c>GET /projects/{projectId}/commits/{commitId}/elements/{relatedElementId}/relationships</c>: <c>ElementNavigationService::getRelationshipsByRelatedElement</c> (Systems Modeling API and Services 1.0 §7.2.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="projectId">The project identifier.</param>
        /// <param name="commitId">The commit identifier.</param>
        /// <param name="relatedElementId">The identifier of the element the relationships relate to.</param>
        /// <param name="navigationService">The <see cref="IElementNavigationService"/>.</param>
        /// <param name="elementGraphService">The <see cref="IElementGraphService"/> that computes the derived properties a client prefers.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <remarks>
        /// The <c>direction</c> query parameter takes <c>in</c>, <c>out</c> or <c>both</c>; the <c>excludeUsed</c> query parameter, <c>false</c> when absent, leaves
        /// out the relationships of the project usages.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static async Task GetRelationshipsByProjectCommitRelatedElement(HttpContext context, Guid projectId, Guid commitId, Guid relatedElementId,
            [FromServices] IElementNavigationService navigationService, [FromServices] IElementGraphService elementGraphService, ILogger<RelationshipApi> logger)
        {
            const string operationId = "getRelationshipsByProjectCommitRelatedElement";

            ArgumentNullException.ThrowIfNull(context);

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("{OperationId} invoked for project {ProjectId}, commit {CommitId} and related element {RelatedElementId}", operationId,
                    projectId, commitId, relatedElementId);
            }

            try
            {
                var direction = context.Request.ReadDirection();

                if (direction.IsError)
                {
                    await Failed(context, operationId, direction.Errors);

                    return;
                }

                var excludeUsed = context.Request.ReadExcludeUsed();

                if (excludeUsed.IsError)
                {
                    await Failed(context, operationId, excludeUsed.Errors);

                    return;
                }

                await PagedAsync(context, operationId, async queryParameters => await WithDerivedPropertiesAsync(context, elementGraphService, projectId, commitId,
                    await navigationService.GetRelationshipsByRelatedElementAsync(projectId, commitId, relatedElementId, direction.Value, excludeUsed.Value,
                        queryParameters, context.RequestAborted), WithDerivedProperties));
            }
            catch (Exception exception)
            {
                await Failure(context, operationId, exception, logger);
            }
        }
    }
}
