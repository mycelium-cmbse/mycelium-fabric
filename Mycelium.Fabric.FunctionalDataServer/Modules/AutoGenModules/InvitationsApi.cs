// ------------------------------------------------------------------------------------------------
//  <copyright file="InvitationsApi.cs" company="Starion Group S.A.">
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
    /// Provides the Invitations routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// The route registration and the request handlers are generated. Each generated handler binds the
    /// request and calls the hand-written implementation of the operations interface of the tag, which
    /// serves it; <see cref="ApiBase" /> writes the response. The handler of an operation that the interface
    /// control document marks as internal is hand-written on the companion partial.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class InvitationsApi : ApiBase, ICarterModule
    {
        /// <summary>
        /// Invoked at startup to add routes to the HTTP pipeline
        /// </summary>
        /// <remarks>Implementations of <see cref="ICarterModule"/> should not inject constructor dependencies. All dependencies should be supplied in the route <see cref="RequestDelegate"/></remarks>
        /// <param name="app">An instance of <see cref="IEndpointRouteBuilder"/></param>
        public void AddRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/mycelium/invitations", GetInvitations)
                .WithName("getInvitations")
                .WithSummary("Get invitations")
                .WithTags("Invitations");

            app.MapDelete("/mycelium/invitations/{invitationId:guid}", RevokeInvitation)
                .WithName("revokeInvitation")
                .WithSummary("Revoke invitation")
                .WithTags("Invitations");

            app.MapPost("/mycelium/invitations/{invitationId:guid}/accept", AcceptInvitation)
                .WithName("acceptInvitation")
                .WithSummary("Accept invitation")
                .WithTags("Invitations");

            app.MapPost("/mycelium/invitations/{invitationId:guid}/decline", DeclineInvitation)
                .WithName("declineInvitation")
                .WithSummary("Decline invitation")
                .WithTags("Invitations");
        }

        /// <summary>
        /// Handles <c>GET /mycelium/invitations</c>, the <c>getInvitations</c> operation: Get invitations.
        /// </summary>
        /// <remarks>
        /// The invitations addressed to the requesting user that can still be answered, of both kinds: those Pending whose expiresOn has not passed. Expiry is judged by the server, so an expired invitation never appears.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operations">The operations of the Invitations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetInvitations(HttpContext context, [FromServices] IInvitationsOperations operations, ILogger<InvitationsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getInvitations", logger, 200,
                cancellationToken => operations.GetInvitationsAsync(includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/invitations/{invitationId}</c>, the <c>revokeInvitation</c> operation: Revoke invitation.
        /// </summary>
        /// <remarks>
        /// Marks the invitation Revoked and keeps the record. Limited to its sender and the administrators of the organization or project it targets, and refused once it is no longer pending.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="operations">The operations of the Invitations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task RevokeInvitation(HttpContext context, Guid invitationId, [FromServices] IInvitationsOperations operations, ILogger<InvitationsApi> logger)
        {
            return HandleNoContentAsync(context, "revokeInvitation", logger, 204,
                cancellationToken => operations.RevokeInvitationAsync(invitationId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/invitations/{invitationId}/accept</c>, the <c>acceptInvitation</c> operation: Accept invitation.
        /// </summary>
        /// <remarks>
        /// Creates the organization or project membership the invitation describes and marks it Accepted. Limited to its invitee, and refused once it has expired or is no longer pending.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="operations">The operations of the Invitations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task AcceptInvitation(HttpContext context, Guid invitationId, [FromServices] IInvitationsOperations operations, ILogger<InvitationsApi> logger)
        {
            return HandleAsync(context, "acceptInvitation", logger, 200,
                cancellationToken => operations.AcceptInvitationAsync(invitationId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/invitations/{invitationId}/decline</c>, the <c>declineInvitation</c> operation: Decline invitation.
        /// </summary>
        /// <remarks>
        /// Marks the invitation Declined. Limited to its invitee, and refused once it has expired or is no longer pending.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="operations">The operations of the Invitations tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeclineInvitation(HttpContext context, Guid invitationId, [FromServices] IInvitationsOperations operations, ILogger<InvitationsApi> logger)
        {
            return HandleAsync(context, "declineInvitation", logger, 200,
                cancellationToken => operations.DeclineInvitationAsync(invitationId, cancellationToken));
        }
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
