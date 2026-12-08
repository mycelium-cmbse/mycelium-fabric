// ------------------------------------------------------------------------------------------------
//  <copyright file="InvitationsApi.cs" company="Starion Group S.A.">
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
    /// Hand-coded request handlers for the Invitations routes registered by the generated companion partial.
    /// </summary>
    /// <remarks>
    /// Binds the operations of the <c>Invitations</c> tag of the Mycelium Functional Data Service ICD 0.4.2 to their routes. The interface control
    /// document describes the tag as: Invitations to join an organization or a project, visible only to their sender, their invitee and the
    /// administrators of the organization or project they target.
    /// <para>
    /// No operation is implemented yet: each handler logs its invocation and answers <c>500</c> until the Functional Data services behind it exist.
    /// </para>
    /// </remarks>
    public partial class InvitationsApi : ApiBase
    {
        /// <summary>
        /// Handles <c>GET /mycelium/invitations</c>: <c>getInvitations</c>, “Get invitations” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: The invitations addressed to the requesting user that can still be answered, of both kinds:
        /// those Pending whose expiresOn has not passed. Expiry is judged by the server, so an expired invitation never appears.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetInvitations(HttpContext context, ILogger<InvitationsApi> logger)
        {
            const string operationId = "getInvitations";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/invitations/{invitationId}</c>: <c>revokeInvitation</c>, “Revoke invitation” (Mycelium Functional Data Service
        /// ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Marks the invitation Revoked and keeps the record. Limited to its sender and the administrators
        /// of the organization or project it targets, and refused once it is no longer pending.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task RevokeInvitation(HttpContext context, Guid invitationId, ILogger<InvitationsApi> logger)
        {
            const string operationId = "revokeInvitation";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvitationInvokedLogTemplate, operationId, invitationId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>POST /mycelium/invitations/{invitationId}/accept</c>: <c>acceptInvitation</c>, “Accept invitation” (Mycelium Functional Data
        /// Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Creates the organization or project membership the invitation describes and marks it Accepted.
        /// Limited to its invitee, and refused once it has expired or is no longer pending.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task AcceptInvitation(HttpContext context, Guid invitationId, ILogger<InvitationsApi> logger)
        {
            const string operationId = "acceptInvitation";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvitationInvokedLogTemplate, operationId, invitationId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>POST /mycelium/invitations/{invitationId}/decline</c>: <c>declineInvitation</c>, “Decline invitation” (Mycelium Functional Data
        /// Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Marks the invitation Declined. Limited to its invitee, and refused once it has expired or is no
        /// longer pending.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task DeclineInvitation(HttpContext context, Guid invitationId, ILogger<InvitationsApi> logger)
        {
            const string operationId = "declineInvitation";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvitationInvokedLogTemplate, operationId, invitationId);
            }

            return NotYetImplemented(context, operationId);
        }
    }
}
