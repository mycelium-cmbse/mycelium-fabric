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
    /// Provides the Organizations routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// The route registration and the request handlers are generated. Each generated handler binds the
    /// request and calls the hand-written implementation of the operations interface of the tag, which
    /// serves it; <see cref="ApiBase" /> writes the response. The handler of an operation that the interface
    /// control document marks as internal is hand-written on the companion partial.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class OrganizationsApi : ApiBase, ICarterModule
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

        /// <summary>
        /// Handles <c>GET /mycelium/organizations</c>, the <c>getOrganizations</c> operation: Get organizations.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetOrganizations(HttpContext context, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getOrganizations", logger, 200,
                cancellationToken => operations.GetOrganizationsAsync(includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/organizations</c>, the <c>createOrganization</c> operation: Create organization.
        /// </summary>
        /// <remarks>
        /// The body holds the organization, its policy and the requesting user&apos;s administrator membership, linked by client-assigned identifiers, and is created in one transaction.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="things">The request body, bound as a list of <see cref="IThing" />.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task CreateOrganization(HttpContext context, ThingsBody<IThing> things, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleAsync(context, "createOrganization", logger, 201, things.Content,
                (content, cancellationToken) => operations.CreateOrganizationAsync(content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/organizations/{organizationId}</c>, the <c>getOrganization</c> operation: Get organization.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetOrganization(HttpContext context, Guid organizationId, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getOrganization", logger, 200,
                cancellationToken => operations.GetOrganizationAsync(organizationId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/organizations/{organizationId}</c>, the <c>deleteOrganization</c> operation: Delete organization.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to the policy and to every project beneath.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeleteOrganization(HttpContext context, Guid organizationId, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleNoContentAsync(context, "deleteOrganization", logger, 204,
                cancellationToken => operations.DeleteOrganizationAsync(organizationId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/organizations/{organizationId}</c>, the <c>updateOrganization</c> operation: Update organization.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organization">The request body, bound as a patch of an existing <see cref="Organization" />.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateOrganization(HttpContext context, Guid organizationId, ThingPatchBody<Organization> organization, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleAsync(context, "updateOrganization", logger, 200, organization.Content,
                (content, cancellationToken) => operations.UpdateOrganizationAsync(organizationId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/organizations/{organizationId}/invitations</c>, the <c>getOrganizationInvitations</c> operation: Get organization invitations.
        /// </summary>
        /// <remarks>
        /// Every invitation to the organization for its administrators; for any other user, only the invitations they sent.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetOrganizationInvitations(HttpContext context, Guid organizationId, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getOrganizationInvitations", logger, 200,
                cancellationToken => operations.GetOrganizationInvitationsAsync(organizationId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/organizations/{organizationId}/invitations</c>, the <c>createOrganizationInvitation</c> operation: Create organization invitation.
        /// </summary>
        /// <remarks>
        /// Invites a user, by account or by email address, to join the organization with a role; the membership is created only when the invitee accepts. Refused when the invitee is already a member or already holds a pending invitation to it.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationInvitation">The request body, bound as the <see cref="OrganizationInvitation" /> it carries.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task CreateOrganizationInvitation(HttpContext context, Guid organizationId, ThingBody<OrganizationInvitation> organizationInvitation, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleAsync(context, "createOrganizationInvitation", logger, 201, organizationInvitation.Content,
                (content, cancellationToken) => operations.CreateOrganizationInvitationAsync(organizationId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/organizations/{organizationId}/members</c>, the <c>getOrganizationMembers</c> operation: Get organization members.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetOrganizationMembers(HttpContext context, Guid organizationId, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getOrganizationMembers", logger, 200,
                cancellationToken => operations.GetOrganizationMembersAsync(organizationId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/organizations/{organizationId}/members</c>, the <c>addOrganizationMember</c> operation: Add organization member.
        /// </summary>
        /// <remarks>
        /// Refused when the user is already a member of the organization.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationMember">The request body, bound as the <see cref="OrganizationMember" /> it carries.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task AddOrganizationMember(HttpContext context, Guid organizationId, ThingBody<OrganizationMember> organizationMember, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleAsync(context, "addOrganizationMember", logger, 201, organizationMember.Content,
                (content, cancellationToken) => operations.AddOrganizationMemberAsync(organizationId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/organizations/{organizationId}/members/{memberId}</c>, the <c>removeOrganizationMember</c> operation: Remove organization member.
        /// </summary>
        /// <remarks>
        /// Removing the last member or the last administrator is refused, because an organization is modelled as having at least one of each.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task RemoveOrganizationMember(HttpContext context, Guid organizationId, Guid memberId, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleNoContentAsync(context, "removeOrganizationMember", logger, 204,
                cancellationToken => operations.RemoveOrganizationMemberAsync(organizationId, memberId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/organizations/{organizationId}/members/{memberId}</c>, the <c>updateOrganizationMember</c> operation: Update organization member.
        /// </summary>
        /// <remarks>
        /// Refused when it would leave the organization without an administrator.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="organizationMember">The request body, bound as a patch of an existing <see cref="OrganizationMember" />.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateOrganizationMember(HttpContext context, Guid organizationId, Guid memberId, ThingPatchBody<OrganizationMember> organizationMember, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleAsync(context, "updateOrganizationMember", logger, 200, organizationMember.Content,
                (content, cancellationToken) => operations.UpdateOrganizationMemberAsync(organizationId, memberId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/organizations/{organizationId}/policy</c>, the <c>getOrganizationPolicy</c> operation: Get organization policy.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetOrganizationPolicy(HttpContext context, Guid organizationId, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getOrganizationPolicy", logger, 200,
                cancellationToken => operations.GetOrganizationPolicyAsync(organizationId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/organizations/{organizationId}/policy</c>, the <c>updateOrganizationPolicy</c> operation: Update organization policy.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationPolicy">The request body, bound as a patch of an existing <see cref="OrganizationPolicy" />.</param>
        /// <param name="operations">The operations of the Organizations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateOrganizationPolicy(HttpContext context, Guid organizationId, ThingPatchBody<OrganizationPolicy> organizationPolicy, [FromServices] IOrganizationsOperations operations, ILogger<OrganizationsApi> logger)
        {
            return HandleAsync(context, "updateOrganizationPolicy", logger, 200, organizationPolicy.Content,
                (content, cancellationToken) => operations.UpdateOrganizationPolicyAsync(organizationId, content, cancellationToken));
        }
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
