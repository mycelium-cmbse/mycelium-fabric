// ------------------------------------------------------------------------------------------------
//  <copyright file="ApiBase.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.FunctionalDataServer.Http;

    /// <summary>
    /// Base class of the Carter modules, carrying the behaviour shared by the request handlers.
    /// </summary>
    /// <remarks>
    /// Modules are singletons, so handlers take their services as <c>[FromServices]</c> parameters, which the host registers for every route it serves.
    /// </remarks>
    public abstract class ApiBase
    {
        /// <summary>
        /// The log message template of the invocation of an operation that takes no identifier.
        /// </summary>
        protected const string InvokedLogTemplate = "{OperationId} invoked";

        /// <summary>
        /// The log message template of the invocation of an operation on an invitation.
        /// </summary>
        protected const string InvitationInvokedLogTemplate = "{OperationId} invoked for invitation {InvitationId}";

        /// <summary>
        /// The log message template of the invocation of an operation on an organization.
        /// </summary>
        protected const string OrganizationInvokedLogTemplate = "{OperationId} invoked for organization {OrganizationId}";

        /// <summary>
        /// The log message template of the invocation of an operation on a member of an organization.
        /// </summary>
        protected const string OrganizationMemberInvokedLogTemplate = "{OperationId} invoked for organization {OrganizationId} and member {MemberId}";

        /// <summary>
        /// The log message template of the invocation of an operation on a project.
        /// </summary>
        protected const string ProjectInvokedLogTemplate = "{OperationId} invoked for project {ProjectId}";

        /// <summary>
        /// The log message template of the invocation of an operation on a member of a project.
        /// </summary>
        protected const string ProjectMemberInvokedLogTemplate = "{OperationId} invoked for project {ProjectId} and member {MemberId}";

        /// <summary>
        /// The log message template of the invocation of an operation on an ownership of a project.
        /// </summary>
        protected const string OwnershipInvokedLogTemplate = "{OperationId} invoked for project {ProjectId} and ownership {OwnershipId}";

        /// <summary>
        /// The log message template of the invocation of an operation on a review.
        /// </summary>
        protected const string ReviewInvokedLogTemplate = "{OperationId} invoked for project {ProjectId} and review {ReviewId}";

        /// <summary>
        /// The log message template of the invocation of an operation on a comment of a review.
        /// </summary>
        protected const string CommentInvokedLogTemplate = "{OperationId} invoked for project {ProjectId}, review {ReviewId} and comment {CommentId}";

        /// <summary>
        /// The log message template of the invocation of an operation on a reply to a comment of a review.
        /// </summary>
        protected const string ReplyInvokedLogTemplate = "{OperationId} invoked for project {ProjectId}, review {ReviewId}, comment {CommentId} and reply {ReplyId}";

        /// <summary>
        /// The log message template of the invocation of an operation on a user.
        /// </summary>
        protected const string UserInvokedLogTemplate = "{OperationId} invoked for user {UserId}";

        /// <summary>
        /// Writes the <c>500</c> response of a route this server does not implement yet.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operationId">The operation id of the route.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        protected static Task NotYetImplemented(HttpContext context, string operationId)
        {
            ArgumentNullException.ThrowIfNull(context);

            return context.Response.NegotiateErrorAsync(StatusCodes.Status500InternalServerError,
                $"{operationId}: the operation is registered but is not yet implemented by this server.");
        }

        /// <summary>
        /// Writes the <c>400</c> response for a request the interface control document does not accept.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operationId">The operation id of the route.</param>
        /// <param name="detail">What is invalid.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        protected static Task Invalid(HttpContext context, string operationId, string detail)
        {
            ArgumentNullException.ThrowIfNull(context);

            return context.Response.NegotiateErrorAsync(StatusCodes.Status400BadRequest, $"{operationId}: {detail}");
        }

        /// <summary>
        /// Writes the <c>401</c> response for a request that carries no valid bearer token.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operationId">The operation id of the route.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        protected static Task Unauthenticated(HttpContext context, string operationId)
        {
            ArgumentNullException.ThrowIfNull(context);

            return context.Response.NegotiateErrorAsync(StatusCodes.Status401Unauthorized, $"{operationId}: the request is not authenticated.");
        }
    }
}
