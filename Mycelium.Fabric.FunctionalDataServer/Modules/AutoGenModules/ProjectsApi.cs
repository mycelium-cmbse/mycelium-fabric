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
    using System.CodeDom.Compiler;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Routing;

    /// <summary>
    /// Provides the Projects routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// Only the route registration is generated. Each route is mapped onto a hand-written static handler of
    /// the same name declared on the companion partial. A Carter module carries no dependencies of its own:
    /// the handler receives whatever services it needs from dependency injection through minimal-API
    /// parameter binding, and reads query parameters from the request.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class ProjectsApi : ICarterModule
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
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
