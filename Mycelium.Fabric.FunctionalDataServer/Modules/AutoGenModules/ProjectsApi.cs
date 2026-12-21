// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectsApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.CodeDom.Compiler;
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Routing;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Provides the Projects routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// The route registration and the request handlers are generated. Each generated handler binds the
    /// request and calls the hand-written implementation of the operations interface of the tag, which
    /// serves it; <see cref="ApiBase" /> writes the response. The handler of an operation that the interface
    /// control document marks as internal is hand-written on the companion partial.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class ProjectsApi : ApiBase, ICarterModule
    {
        /// <summary>
        /// Invoked at startup to add routes to the HTTP pipeline
        /// </summary>
        /// <remarks>Implementations of <see cref="ICarterModule"/> should not inject constructor dependencies. All dependencies should be supplied in the route <see cref="RequestDelegate"/></remarks>
        /// <param name="app">An instance of <see cref="IEndpointRouteBuilder"/></param>
        public void AddRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/mycelium/projects", GetProjects)
                .WithName("getProjects")
                .WithSummary("Get projects")
                .WithTags("Projects");

            app.MapPost("/mycelium/projects", CreateProject)
                .WithName("createProject")
                .WithSummary("Create project")
                .WithTags("Projects");

            app.MapGet("/mycelium/projects/{projectId:guid}", GetProject)
                .WithName("getProject")
                .WithSummary("Get project")
                .WithTags("Projects");

            app.MapDelete("/mycelium/projects/{projectId:guid}", DeleteProject)
                .WithName("deleteProject")
                .WithSummary("Delete project")
                .WithTags("Projects");

            app.MapPatch("/mycelium/projects/{projectId:guid}", UpdateProject)
                .WithName("updateProject")
                .WithSummary("Update project")
                .WithTags("Projects");

            app.MapGet("/mycelium/projects/{projectId:guid}/branch-protection-rules", GetBranchProtectionRules)
                .WithName("getBranchProtectionRules")
                .WithSummary("Get branch protection rules")
                .WithTags("Projects");

            app.MapPut("/mycelium/projects/{projectId:guid}/branch-protection-rules", ReplaceBranchProtectionRules)
                .WithName("replaceBranchProtectionRules")
                .WithSummary("Replace branch protection rules")
                .WithTags("Projects");

            app.MapGet("/mycelium/projects/{projectId:guid}/invitations", GetProjectInvitations)
                .WithName("getProjectInvitations")
                .WithSummary("Get project invitations")
                .WithTags("Projects");

            app.MapPost("/mycelium/projects/{projectId:guid}/invitations", CreateProjectInvitation)
                .WithName("createProjectInvitation")
                .WithSummary("Create project invitation")
                .WithTags("Projects");

            app.MapGet("/mycelium/projects/{projectId:guid}/members", GetProjectMembers)
                .WithName("getProjectMembers")
                .WithSummary("Get project members")
                .WithTags("Projects");

            app.MapPost("/mycelium/projects/{projectId:guid}/members", AddProjectMember)
                .WithName("addProjectMember")
                .WithSummary("Add project member")
                .WithTags("Projects");

            app.MapDelete("/mycelium/projects/{projectId:guid}/members/{memberId:guid}", RemoveProjectMember)
                .WithName("removeProjectMember")
                .WithSummary("Remove project member")
                .WithTags("Projects");

            app.MapPatch("/mycelium/projects/{projectId:guid}/members/{memberId:guid}", UpdateProjectMember)
                .WithName("updateProjectMember")
                .WithSummary("Update project member")
                .WithTags("Projects");

            app.MapGet("/mycelium/projects/{projectId:guid}/ownerships", GetProjectOwnerships)
                .WithName("getProjectOwnerships")
                .WithSummary("Get project ownerships")
                .WithTags("Projects");

            app.MapPost("/mycelium/projects/{projectId:guid}/ownerships", CreateProjectOwnership)
                .WithName("createProjectOwnership")
                .WithSummary("Create project ownership")
                .WithTags("Projects");

            app.MapDelete("/mycelium/projects/{projectId:guid}/ownerships/{ownershipId:guid}", DeleteProjectOwnership)
                .WithName("deleteProjectOwnership")
                .WithSummary("Delete project ownership")
                .WithTags("Projects");

            app.MapPatch("/mycelium/projects/{projectId:guid}/ownerships/{ownershipId:guid}", UpdateProjectOwnership)
                .WithName("updateProjectOwnership")
                .WithSummary("Update project ownership")
                .WithTags("Projects");
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects</c>, the <c>getProjects</c> operation: Get projects.
        /// </summary>
        /// <remarks>
        /// Scoped by visibility, so a public project appears across organizations.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetProjects(HttpContext context, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getProjects", logger, 200,
                cancellationToken => operations.GetProjectsAsync(includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects</c>, the <c>createProject</c> operation: Create project.
        /// </summary>
        /// <remarks>
        /// The body holds the project, its policy and the requesting user&apos;s administrator membership, optionally with further members, ownerships and branch protection rules, linked by client-assigned identifiers, and is created in one transaction.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="things">The request body, bound as a list of <see cref="IThing" />.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task CreateProject(HttpContext context, ThingsBody<IThing> things, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "createProject", logger, 201, things.Content,
                (content, cancellationToken) => operations.CreateProjectAsync(content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}</c>, the <c>getProject</c> operation: Get project.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetProject(HttpContext context, Guid projectId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getProject", logger, 200,
                cancellationToken => operations.GetProjectAsync(projectId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}</c>, the <c>deleteProject</c> operation: Delete project.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to the policy, the members, the ownerships, the reviews and the protection rules.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeleteProject(HttpContext context, Guid projectId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleNoContentAsync(context, "deleteProject", logger, 204,
                cancellationToken => operations.DeleteProjectAsync(projectId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}</c>, the <c>updateProject</c> operation: Update project.
        /// </summary>
        /// <remarks>
        /// Carries the lifecycle, the mode and the policy flags, so the handler authorises each field rather than the route.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="functionalProject">The request body, bound as a patch of an existing <see cref="FunctionalProject" />.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateProject(HttpContext context, Guid projectId, ThingPatchBody<FunctionalProject> functionalProject, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "updateProject", logger, 200, functionalProject.Content,
                (content, cancellationToken) => operations.UpdateProjectAsync(projectId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/branch-protection-rules</c>, the <c>getBranchProtectionRules</c> operation: Get branch protection rules.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetBranchProtectionRules(HttpContext context, Guid projectId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getBranchProtectionRules", logger, 200,
                cancellationToken => operations.GetBranchProtectionRulesAsync(projectId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PUT /mycelium/projects/{projectId}/branch-protection-rules</c>, the <c>replaceBranchProtectionRules</c> operation: Replace branch protection rules.
        /// </summary>
        /// <remarks>
        /// The whole set is replaced, since nothing references a rule by identity. Refused when two rules protect the same branch.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchProtectionRules">The request body, bound as a list of <see cref="BranchProtectionRule" />.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task ReplaceBranchProtectionRules(HttpContext context, Guid projectId, ThingsBody<BranchProtectionRule> branchProtectionRules, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "replaceBranchProtectionRules", logger, 200, branchProtectionRules.Content,
                (content, cancellationToken) => operations.ReplaceBranchProtectionRulesAsync(projectId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/invitations</c>, the <c>getProjectInvitations</c> operation: Get project invitations.
        /// </summary>
        /// <remarks>
        /// Every invitation to the project for its administrators; for any other user, only the invitations they sent.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetProjectInvitations(HttpContext context, Guid projectId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getProjectInvitations", logger, 200,
                cancellationToken => operations.GetProjectInvitationsAsync(projectId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/invitations</c>, the <c>createProjectInvitation</c> operation: Create project invitation.
        /// </summary>
        /// <remarks>
        /// Invites a user, by account or by email address, to join the project with a role; the membership is created only when the invitee accepts. Refused when the invitee is already a member or already holds a pending invitation to it.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="projectInvitation">The request body, bound as the <see cref="ProjectInvitation" /> it carries.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task CreateProjectInvitation(HttpContext context, Guid projectId, ThingBody<ProjectInvitation> projectInvitation, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "createProjectInvitation", logger, 201, projectInvitation.Content,
                (content, cancellationToken) => operations.CreateProjectInvitationAsync(projectId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/members</c>, the <c>getProjectMembers</c> operation: Get project members.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetProjectMembers(HttpContext context, Guid projectId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getProjectMembers", logger, 200,
                cancellationToken => operations.GetProjectMembersAsync(projectId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/members</c>, the <c>addProjectMember</c> operation: Add project member.
        /// </summary>
        /// <remarks>
        /// Refused when the user is already a member of the project, or when an outside collaborator would be made administrator.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="projectMember">The request body, bound as the <see cref="ProjectMember" /> it carries.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task AddProjectMember(HttpContext context, Guid projectId, ThingBody<ProjectMember> projectMember, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "addProjectMember", logger, 201, projectMember.Content,
                (content, cancellationToken) => operations.AddProjectMemberAsync(projectId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}/members/{memberId}</c>, the <c>removeProjectMember</c> operation: Remove project member.
        /// </summary>
        /// <remarks>
        /// Removing the last administrator is refused.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task RemoveProjectMember(HttpContext context, Guid projectId, Guid memberId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleNoContentAsync(context, "removeProjectMember", logger, 204,
                cancellationToken => operations.RemoveProjectMemberAsync(projectId, memberId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}/members/{memberId}</c>, the <c>updateProjectMember</c> operation: Update project member.
        /// </summary>
        /// <remarks>
        /// Transferring administration and reassigning an ownership are both changes to the membership. Refused when it would leave the project without an administrator, make an outside collaborator administrator, or activate an ownership the member does not hold.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="projectMember">The request body, bound as a patch of an existing <see cref="ProjectMember" />.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateProjectMember(HttpContext context, Guid projectId, Guid memberId, ThingPatchBody<ProjectMember> projectMember, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "updateProjectMember", logger, 200, projectMember.Content,
                (content, cancellationToken) => operations.UpdateProjectMemberAsync(projectId, memberId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/ownerships</c>, the <c>getProjectOwnerships</c> operation: Get project ownerships.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetProjectOwnerships(HttpContext context, Guid projectId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getProjectOwnerships", logger, 200,
                cancellationToken => operations.GetProjectOwnershipsAsync(projectId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/ownerships</c>, the <c>createProjectOwnership</c> operation: Create project ownership.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownership">The request body, bound as the <see cref="Ownership" /> it carries.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task CreateProjectOwnership(HttpContext context, Guid projectId, ThingBody<Ownership> ownership, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "createProjectOwnership", logger, 201, ownership.Content,
                (content, cancellationToken) => operations.CreateProjectOwnershipAsync(projectId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}/ownerships/{ownershipId}</c>, the <c>deleteProjectOwnership</c> operation: Delete project ownership.
        /// </summary>
        /// <remarks>
        /// Refused while a member is still assigned to it.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeleteProjectOwnership(HttpContext context, Guid projectId, Guid ownershipId, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleNoContentAsync(context, "deleteProjectOwnership", logger, 204,
                cancellationToken => operations.DeleteProjectOwnershipAsync(projectId, ownershipId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}/ownerships/{ownershipId}</c>, the <c>updateProjectOwnership</c> operation: Update project ownership.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="ownership">The request body, bound as a patch of an existing <see cref="Ownership" />.</param>
        /// <param name="operations">The operations of the Projects tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateProjectOwnership(HttpContext context, Guid projectId, Guid ownershipId, ThingPatchBody<Ownership> ownership, [FromServices] IProjectsOperations operations, ILogger<ProjectsApi> logger)
        {
            return HandleAsync(context, "updateProjectOwnership", logger, 200, ownership.Content,
                (content, cancellationToken) => operations.UpdateProjectOwnershipAsync(projectId, ownershipId, content, cancellationToken));
        }
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
