// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectsApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Http;

    /// <summary>
    /// Hand-coded request handlers for the Projects routes registered by the generated companion partial.
    /// </summary>
    /// <remarks>
    /// Binds the operations of the <c>Projects</c> tag of the Mycelium Functional Data Service ICD 0.4.1 to their routes. The interface control
    /// document describes the tag as: The project and everything composed into it except reviews, which have their own module.
    /// <para>
    /// No operation is implemented yet: each handler logs its invocation and answers <c>500</c> until the Functional Data services behind it exist.
    /// </para>
    /// </remarks>
    public partial class ProjectsApi : ApiBase
    {
        /// <summary>
        /// Handles <c>GET /mycelium/projects</c>: <c>getProjects</c>, “Get projects” (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Scoped by visibility, so a public project appears across organizations.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetProjects(HttpContext context, ILogger<ProjectsApi> logger)
        {
            const string operationId = "getProjects";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects</c>: <c>createProject</c>, “Create project” (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: The body holds the project, its policy and the requesting user's administrator membership,
        /// optionally with further members, ownerships and branch protection rules, linked by client-assigned identifiers, and is created in one
        /// transaction.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task CreateProject(HttpContext context, ILogger<ProjectsApi> logger)
        {
            const string operationId = "createProject";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}</c>: <c>getProject</c>, “Get project” (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetProject(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "getProject";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}</c>: <c>deleteProject</c>, “Delete project” (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Composition carries the delete down to the policy, the members, the ownerships, the reviews and
        /// the protection rules.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task DeleteProject(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "deleteProject";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}</c>: <c>updateProject</c>, “Update project” (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Carries the lifecycle, the mode and the policy flags, so the handler authorises each field
        /// rather than the route.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task UpdateProject(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "updateProject";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/branch-protection-rules</c>: <c>getBranchProtectionRules</c>, “Get branch protection rules”
        /// (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetBranchProtectionRules(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "getBranchProtectionRules";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>PUT /mycelium/projects/{projectId}/branch-protection-rules</c>: <c>replaceBranchProtectionRules</c>, “Replace branch protection
        /// rules” (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: The whole set is replaced, since nothing references a rule by identity. Refused when two rules
        /// protect the same branch.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task ReplaceBranchProtectionRules(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "replaceBranchProtectionRules";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/invitations</c>: <c>getProjectInvitations</c>, “Get project invitations” (Mycelium
        /// Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Every invitation to the project for its administrators; for any other user, only the invitations
        /// they sent.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetProjectInvitations(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "getProjectInvitations";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/invitations</c>: <c>createProjectInvitation</c>, “Create project invitation” (Mycelium
        /// Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Invites a user, by account or by email address, to join the project with a role; the membership
        /// is created only when the invitee accepts. Refused when the invitee is already a member or already holds a pending invitation to it.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task CreateProjectInvitation(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "createProjectInvitation";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/members</c>: <c>getProjectMembers</c>, “Get project members” (Mycelium Functional Data
        /// Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetProjectMembers(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "getProjectMembers";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/members</c>: <c>addProjectMember</c>, “Add project member” (Mycelium Functional Data
        /// Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Refused when the user is already a member of the project, or when an outside collaborator would
        /// be made administrator.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task AddProjectMember(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "addProjectMember";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}/members/{memberId}</c>: <c>removeProjectMember</c>, “Remove project member” (Mycelium
        /// Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Removing the last administrator is refused.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task RemoveProjectMember(HttpContext context, Guid projectId, Guid memberId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "removeProjectMember";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectMemberInvokedLogTemplate, operationId, projectId, memberId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}/members/{memberId}</c>: <c>updateProjectMember</c>, “Update project member” (Mycelium
        /// Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Transferring administration and reassigning an ownership are both changes to the membership.
        /// Refused when it would leave the project without an administrator, make an outside collaborator administrator, or activate an ownership the
        /// member does not hold.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task UpdateProjectMember(HttpContext context, Guid projectId, Guid memberId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "updateProjectMember";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectMemberInvokedLogTemplate, operationId, projectId, memberId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/ownerships</c>: <c>getProjectOwnerships</c>, “Get project ownerships” (Mycelium Functional
        /// Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetProjectOwnerships(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "getProjectOwnerships";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/ownerships</c>: <c>createProjectOwnership</c>, “Create project ownership” (Mycelium
        /// Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task CreateProjectOwnership(HttpContext context, Guid projectId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "createProjectOwnership";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(ProjectInvokedLogTemplate, operationId, projectId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}/ownerships/{ownershipId}</c>: <c>deleteProjectOwnership</c>, “Delete project ownership”
        /// (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Refused while a member is still assigned to it.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task DeleteProjectOwnership(HttpContext context, Guid projectId, Guid ownershipId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "deleteProjectOwnership";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(OwnershipInvokedLogTemplate, operationId, projectId, ownershipId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}/ownerships/{ownershipId}</c>: <c>updateProjectOwnership</c>, “Update project ownership”
        /// (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task UpdateProjectOwnership(HttpContext context, Guid projectId, Guid ownershipId, ILogger<ProjectsApi> logger)
        {
            const string operationId = "updateProjectOwnership";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(OwnershipInvokedLogTemplate, operationId, projectId, ownershipId);
            }

            return NotYetImplemented(context, operationId);
        }
    }
}
