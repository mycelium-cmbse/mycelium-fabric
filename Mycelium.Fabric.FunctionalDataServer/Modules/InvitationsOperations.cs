// ------------------------------------------------------------------------------------------------
//  <copyright file="InvitationsOperations.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Serves the operations of the Invitations tag of the interface control document; none is implemented yet, so each answers
    /// <see cref="OperationErrors.NotImplemented"/>.
    /// </summary>
    public sealed class InvitationsOperations : OperationsBase, IInvitationsOperations
    {
        /// <summary>
        /// Reads the invitations of the requesting user; not implemented yet.
        /// </summary>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetInvitationsAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Revokes an invitation; not implemented yet.
        /// </summary>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<Deleted>> RevokeInvitationAsync(Guid invitationId, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<Deleted>();
        }

        /// <summary>
        /// Accepts an invitation; not implemented yet.
        /// </summary>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> AcceptInvitationAsync(Guid invitationId, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Declines an invitation; not implemented yet.
        /// </summary>
        /// <param name="invitationId">The identifier of the invitation.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> DeclineInvitationAsync(Guid invitationId, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }
    }
}
