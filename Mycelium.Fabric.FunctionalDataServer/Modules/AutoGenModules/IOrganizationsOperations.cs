// ------------------------------------------------------------------------------------------------
//  <copyright file="IOrganizationsOperations.cs" company="Starion Group S.A.">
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
    /// Defines the operations of the Organizations tag of the interface control document of
    /// the Mycelium Functional Data Service, which the generated handlers of
    /// <see cref="OrganizationsApi" /> call and a hand-written class implements.
    /// </summary>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public interface IOrganizationsOperations
    {
        /// <summary>
        /// Get organizations.
        /// </summary>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organizations, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationsAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Create organization.
        /// </summary>
        /// <remarks>
        /// The body holds the organization, its policy and the requesting user&apos;s administrator membership, linked by client-assigned identifiers, and is created in one transaction.
        /// </remarks>
        /// <param name="things">The <see cref="IThing" /> elements that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The created organization, policy and membership. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateOrganizationAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken);

        /// <summary>
        /// Get organization.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization, followed by the Things it includes when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationAsync(Guid organizationId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Delete organization.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to the policy and to every project beneath.
        /// </remarks>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> DeleteOrganizationAsync(Guid organizationId, CancellationToken cancellationToken);

        /// <summary>
        /// Update organization.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organization">The patch of the <see cref="Organization" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateOrganizationAsync(Guid organizationId, ThingPatch<Organization> organization, CancellationToken cancellationToken);

        /// <summary>
        /// Get organization invitations.
        /// </summary>
        /// <remarks>
        /// Every invitation to the organization for its administrators; for any other user, only the invitations they sent.
        /// </remarks>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization invitations, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationInvitationsAsync(Guid organizationId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Create organization invitation.
        /// </summary>
        /// <remarks>
        /// Invites a user, by account or by email address, to join the organization with a role; the membership is created only when the invitee accepts. Refused when the invitee is already a member or already holds a pending invitation to it.
        /// </remarks>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationInvitation">The <see cref="OrganizationInvitation" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization invitation, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateOrganizationInvitationAsync(Guid organizationId, OrganizationInvitation organizationInvitation, CancellationToken cancellationToken);

        /// <summary>
        /// Get organization members.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization members, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationMembersAsync(Guid organizationId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Add organization member.
        /// </summary>
        /// <remarks>
        /// Refused when the user is already a member of the organization.
        /// </remarks>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationMember">The <see cref="OrganizationMember" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization member, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> AddOrganizationMemberAsync(Guid organizationId, OrganizationMember organizationMember, CancellationToken cancellationToken);

        /// <summary>
        /// Remove organization member.
        /// </summary>
        /// <remarks>
        /// Removing the last member or the last administrator is refused, because an organization is modelled as having at least one of each.
        /// </remarks>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> RemoveOrganizationMemberAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken);

        /// <summary>
        /// Update organization member.
        /// </summary>
        /// <remarks>
        /// Refused when it would leave the organization without an administrator.
        /// </remarks>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="organizationMember">The patch of the <see cref="OrganizationMember" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization member, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateOrganizationMemberAsync(Guid organizationId, Guid memberId, ThingPatch<OrganizationMember> organizationMember, CancellationToken cancellationToken);

        /// <summary>
        /// Get organization policy.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization policy, followed by the Things it includes when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationPolicyAsync(Guid organizationId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Update organization policy.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationPolicy">The patch of the <see cref="OrganizationPolicy" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization policy, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateOrganizationPolicyAsync(Guid organizationId, ThingPatch<OrganizationPolicy> organizationPolicy, CancellationToken cancellationToken);
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
