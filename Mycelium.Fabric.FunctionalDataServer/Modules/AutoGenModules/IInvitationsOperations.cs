// ------------------------------------------------------------------------------------------------
//  <copyright file="IInvitationsOperations.cs" company="Starion Group S.A.">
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
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Defines the operations of the Invitations tag of the interface control document of
    /// the Mycelium Functional Data Service, which the generated handlers of
    /// <see cref="InvitationsApi" /> call and a hand-written class implements.
    /// </summary>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public interface IInvitationsOperations
    {
        /// <summary>
        /// Get invitations.
        /// </summary>
        /// <remarks>
        /// The invitations addressed to the requesting user that can still be answered, of both kinds: those Pending whose expiresOn has not passed. Expiry is judged by the server, so an expired invitation never appears.
        /// </remarks>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The unexpired pending invitations, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetInvitationsAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Revoke invitation.
        /// </summary>
        /// <remarks>
        /// Marks the invitation Revoked and keeps the record. Limited to its sender and the administrators of the organization or project it targets, and refused once it is no longer pending.
        /// </remarks>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> RevokeInvitationAsync(Guid invitationId, CancellationToken cancellationToken);

        /// <summary>
        /// Accept invitation.
        /// </summary>
        /// <remarks>
        /// Creates the organization or project membership the invitation describes and marks it Accepted. Limited to its invitee, and refused once it has expired or is no longer pending.
        /// </remarks>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The accepted invitation, followed by the membership it created. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> AcceptInvitationAsync(Guid invitationId, CancellationToken cancellationToken);

        /// <summary>
        /// Decline invitation.
        /// </summary>
        /// <remarks>
        /// Marks the invitation Declined. Limited to its invitee, and refused once it has expired or is no longer pending.
        /// </remarks>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The declined invitation, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> DeclineInvitationAsync(Guid invitationId, CancellationToken cancellationToken);
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
