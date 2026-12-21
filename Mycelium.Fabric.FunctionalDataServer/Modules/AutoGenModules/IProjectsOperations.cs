// ------------------------------------------------------------------------------------------------
//  <copyright file="IProjectsOperations.cs" company="Starion Group S.A.">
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
    /// Defines the operations of the Projects tag of the interface control document of
    /// the Mycelium Functional Data Service, which the generated handlers of
    /// <see cref="ProjectsApi" /> call and a hand-written class implements.
    /// </summary>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public interface IProjectsOperations
    {
        /// <summary>
        /// Get projects.
        /// </summary>
        /// <remarks>
        /// Scoped by visibility, so a public project appears across organizations.
        /// </remarks>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The functional projects, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectsAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Create project.
        /// </summary>
        /// <remarks>
        /// The body holds the project, its policy and the requesting user&apos;s administrator membership, optionally with further members, ownerships and branch protection rules, linked by client-assigned identifiers, and is created in one transaction.
        /// </remarks>
        /// <param name="things">The <see cref="IThing" /> elements that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The created project and the things created with it. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateProjectAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken);

        /// <summary>
        /// Get project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The functional project, followed by the Things it includes when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Delete project.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to the policy, the members, the ownerships, the reviews and the protection rules.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> DeleteProjectAsync(Guid projectId, CancellationToken cancellationToken);

        /// <summary>
        /// Update project.
        /// </summary>
        /// <remarks>
        /// Carries the lifecycle, the mode and the policy flags, so the handler authorises each field rather than the route.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="functionalProject">The patch of the <see cref="FunctionalProject" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The functional project, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateProjectAsync(Guid projectId, ThingPatch<FunctionalProject> functionalProject, CancellationToken cancellationToken);

        /// <summary>
        /// Get branch protection rules.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The branch protection rules, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetBranchProtectionRulesAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Replace branch protection rules.
        /// </summary>
        /// <remarks>
        /// The whole set is replaced, since nothing references a rule by identity. Refused when two rules protect the same branch.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchProtectionRules">The <see cref="BranchProtectionRule" /> elements that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The branch protection rules. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> ReplaceBranchProtectionRulesAsync(Guid projectId, IReadOnlyList<BranchProtectionRule> branchProtectionRules, CancellationToken cancellationToken);

        /// <summary>
        /// Get project invitations.
        /// </summary>
        /// <remarks>
        /// Every invitation to the project for its administrators; for any other user, only the invitations they sent.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The project invitations, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectInvitationsAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Create project invitation.
        /// </summary>
        /// <remarks>
        /// Invites a user, by account or by email address, to join the project with a role; the membership is created only when the invitee accepts. Refused when the invitee is already a member or already holds a pending invitation to it.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="projectInvitation">The <see cref="ProjectInvitation" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The project invitation, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateProjectInvitationAsync(Guid projectId, ProjectInvitation projectInvitation, CancellationToken cancellationToken);

        /// <summary>
        /// Get project members.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The project members, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectMembersAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Add project member.
        /// </summary>
        /// <remarks>
        /// Refused when the user is already a member of the project, or when an outside collaborator would be made administrator.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="projectMember">The <see cref="ProjectMember" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The project member, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> AddProjectMemberAsync(Guid projectId, ProjectMember projectMember, CancellationToken cancellationToken);

        /// <summary>
        /// Remove project member.
        /// </summary>
        /// <remarks>
        /// Removing the last administrator is refused.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> RemoveProjectMemberAsync(Guid projectId, Guid memberId, CancellationToken cancellationToken);

        /// <summary>
        /// Update project member.
        /// </summary>
        /// <remarks>
        /// Transferring administration and reassigning an ownership are both changes to the membership. Refused when it would leave the project without an administrator, make an outside collaborator administrator, or activate an ownership the member does not hold.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="projectMember">The patch of the <see cref="ProjectMember" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The project member, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateProjectMemberAsync(Guid projectId, Guid memberId, ThingPatch<ProjectMember> projectMember, CancellationToken cancellationToken);

        /// <summary>
        /// Get project ownerships.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The ownerships, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectOwnershipsAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Create project ownership.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownership">The <see cref="Ownership" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The ownership, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateProjectOwnershipAsync(Guid projectId, Ownership ownership, CancellationToken cancellationToken);

        /// <summary>
        /// Delete project ownership.
        /// </summary>
        /// <remarks>
        /// Refused while a member is still assigned to it.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> DeleteProjectOwnershipAsync(Guid projectId, Guid ownershipId, CancellationToken cancellationToken);

        /// <summary>
        /// Update project ownership.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="ownership">The patch of the <see cref="Ownership" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The ownership, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateProjectOwnershipAsync(Guid projectId, Guid ownershipId, ThingPatch<Ownership> ownership, CancellationToken cancellationToken);
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
