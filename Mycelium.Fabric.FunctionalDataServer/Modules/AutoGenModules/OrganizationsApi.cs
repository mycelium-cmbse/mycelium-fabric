// ------------------------------------------------------------------------------------------------
//  <copyright file="OrganizationsApi.cs" company="Starion Group S.A.">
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
    /// Provides the Organizations routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// Only the route registration is generated. Each route is mapped onto a hand-written static handler of
    /// the same name declared on the companion partial. A Carter module carries no dependencies of its own:
    /// the handler receives whatever services it needs from dependency injection through minimal-API
    /// parameter binding, and reads query parameters from the request.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class OrganizationsApi : ICarterModule
    {
        /// <summary>
        /// Invoked at startup to add routes to the HTTP pipeline
        /// </summary>
        /// <remarks>Implementations of <see cref="ICarterModule"/> should not inject constructor dependencies. All dependencies should be supplied in the route <see cref="RequestDelegate"/></remarks>
        /// <param name="app">An instance of <see cref="IEndpointRouteBuilder"/></param>
        public void AddRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/mycelium/organizations", GetOrganizations)
                .WithName("getOrganizations")
                .WithSummary("Get organizations")
                .WithTags("Organizations");

            app.MapPost("/mycelium/organizations", CreateOrganization)
                .WithName("createOrganization")
                .WithSummary("Create organization")
                .WithTags("Organizations");

            app.MapGet("/mycelium/organizations/{organizationId:guid}", GetOrganization)
                .WithName("getOrganization")
                .WithSummary("Get organization")
                .WithTags("Organizations");

            app.MapDelete("/mycelium/organizations/{organizationId:guid}", DeleteOrganization)
                .WithName("deleteOrganization")
                .WithSummary("Delete organization")
                .WithTags("Organizations");

            app.MapPatch("/mycelium/organizations/{organizationId:guid}", UpdateOrganization)
                .WithName("updateOrganization")
                .WithSummary("Update organization")
                .WithTags("Organizations");

            app.MapGet("/mycelium/organizations/{organizationId:guid}/invitations", GetOrganizationInvitations)
                .WithName("getOrganizationInvitations")
                .WithSummary("Get organization invitations")
                .WithTags("Organizations");

            app.MapPost("/mycelium/organizations/{organizationId:guid}/invitations", CreateOrganizationInvitation)
                .WithName("createOrganizationInvitation")
                .WithSummary("Create organization invitation")
                .WithTags("Organizations");

            app.MapGet("/mycelium/organizations/{organizationId:guid}/members", GetOrganizationMembers)
                .WithName("getOrganizationMembers")
                .WithSummary("Get organization members")
                .WithTags("Organizations");

            app.MapPost("/mycelium/organizations/{organizationId:guid}/members", AddOrganizationMember)
                .WithName("addOrganizationMember")
                .WithSummary("Add organization member")
                .WithTags("Organizations");

            app.MapDelete("/mycelium/organizations/{organizationId:guid}/members/{memberId:guid}", RemoveOrganizationMember)
                .WithName("removeOrganizationMember")
                .WithSummary("Remove organization member")
                .WithTags("Organizations");

            app.MapPatch("/mycelium/organizations/{organizationId:guid}/members/{memberId:guid}", UpdateOrganizationMember)
                .WithName("updateOrganizationMember")
                .WithSummary("Update organization member")
                .WithTags("Organizations");

            app.MapGet("/mycelium/organizations/{organizationId:guid}/policy", GetOrganizationPolicy)
                .WithName("getOrganizationPolicy")
                .WithSummary("Get organization policy")
                .WithTags("Organizations");

            app.MapPatch("/mycelium/organizations/{organizationId:guid}/policy", UpdateOrganizationPolicy)
                .WithName("updateOrganizationPolicy")
                .WithSummary("Update organization policy")
                .WithTags("Organizations");
        }
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
