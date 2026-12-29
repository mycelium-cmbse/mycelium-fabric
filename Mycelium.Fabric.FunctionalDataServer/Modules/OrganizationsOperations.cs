// ------------------------------------------------------------------------------------------------
//  <copyright file="OrganizationsOperations.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Serves the operations of the Organizations tag of the interface control document through the service layer. The operations on the
    /// organization, its members and its policy are implemented; those on its invitations answer <see cref="OperationErrors.NotImplemented"/>.
    /// </summary>
    public sealed class OrganizationsOperations : OperationsBase, IOrganizationsOperations
    {
        /// <summary>
        /// The classes of the objects that can be created with an organization.
        /// </summary>
        private static readonly Type[] OrganizationPartClasses = [typeof(OrganizationPolicy), typeof(OrganizationMember)];

        /// <summary>
        /// Initializes a new instance of the <see cref="OrganizationsOperations"/> class.
        /// </summary>
        /// <param name="organizationService">The service of the organizations.</param>
        /// <param name="organizationMemberService">The service of the organization members.</param>
        /// <param name="organizationPolicyService">The service of the organization policies.</param>
        /// <param name="thingPatcher">The <see cref="IThingPatcher"/> that applies the patch of an update.</param>
        /// <param name="containmentChainValidator">The <see cref="IContainmentChainValidator"/> that validates the owners a nested route names.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public OrganizationsOperations(IOrganizationService organizationService, IOrganizationMemberService organizationMemberService,
            IOrganizationPolicyService organizationPolicyService, IThingPatcher thingPatcher, IContainmentChainValidator containmentChainValidator)
        {
            this.OrganizationService = organizationService ?? throw new ArgumentNullException(nameof(organizationService));
            this.OrganizationMemberService = organizationMemberService ?? throw new ArgumentNullException(nameof(organizationMemberService));
            this.OrganizationPolicyService = organizationPolicyService ?? throw new ArgumentNullException(nameof(organizationPolicyService));
            this.ThingPatcher = thingPatcher ?? throw new ArgumentNullException(nameof(thingPatcher));
            this.ContainmentChainValidator = containmentChainValidator ?? throw new ArgumentNullException(nameof(containmentChainValidator));
        }

        /// <summary>
        /// Gets the service of the organizations.
        /// </summary>
        private IOrganizationService OrganizationService { get; }

        /// <summary>
        /// Gets the service of the organization members.
        /// </summary>
        private IOrganizationMemberService OrganizationMemberService { get; }

        /// <summary>
        /// Gets the service of the organization policies.
        /// </summary>
        private IOrganizationPolicyService OrganizationPolicyService { get; }

        /// <summary>
        /// Gets the <see cref="IThingPatcher"/> that applies the patch of an update.
        /// </summary>
        private IThingPatcher ThingPatcher { get; }

        /// <summary>
        /// Gets the <see cref="IContainmentChainValidator"/> that validates the owners a nested route names.
        /// </summary>
        private IContainmentChainValidator ContainmentChainValidator { get; }

        /// <summary>
        /// Reads every organization through the organization service.
        /// </summary>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The organizations, followed by the Things they include; or the errors of the read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationsAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return this.OrganizationService.ReadAllAsync(CreateQueryParameter(includeReferenced, includeComposed), cancellationToken);
        }

        /// <summary>
        /// Creates the organization, its policy and the administrator membership that the request body carries, through the organization service,
        /// which dispatches each object to the service of its class and writes them in one transaction. The body carries exactly one organization, and
        /// otherwise only organization policies and organization members.
        /// </summary>
        /// <param name="things">The objects the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The objects created; an <see cref="OperationErrors.BodyInvalid"/> error when the body carries other objects, in which case the service is
        /// not called; or the errors of the creation, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateOrganizationAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            return CheckCreationBody(things, typeof(Organization), OrganizationPartClasses)
                .ThenAsync(body => this.OrganizationService.CreateAsync(body, cancellationToken));
        }

        /// <summary>
        /// Reads one organization through the organization service.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The organization, followed by the Things it includes; a not-found error; or the errors of the read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationAsync(Guid organizationId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return this.OrganizationService.ReadByIdAsync(organizationId, CreateQueryParameter(includeReferenced, includeComposed), cancellationToken);
        }

        /// <summary>
        /// Deletes one organization through the organization service; composition carries the delete down to the objects it contains.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns><see cref="Deleted"/>; a not-found error; or the errors of the deletion.</returns>
        public Task<ErrorOr<Deleted>> DeleteOrganizationAsync(Guid organizationId, CancellationToken cancellationToken)
        {
            return this.OrganizationService.DeleteAsync([organizationId], cancellationToken);
        }

        /// <summary>
        /// Updates one organization with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organization">The patch of the organization.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The updated organization; a not-found error; or the errors of the patch or of the update.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="organization"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateOrganizationAsync(Guid organizationId, ThingPatch<Organization> organization, CancellationToken cancellationToken)
        {
            return PatchAsync(this.OrganizationService, this.ThingPatcher, organizationId, organization, cancellationToken);
        }

        /// <summary>
        /// Reads the invitations to an organization; not implemented yet.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationInvitationsAsync(Guid organizationId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Invites a user to join an organization; not implemented yet.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationInvitation">The invitation the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateOrganizationInvitationAsync(Guid organizationId, OrganizationInvitation organizationInvitation,
            CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Reads the members of an organization: those its stored list of involved users names.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The organization members, followed by the Things they include; a not-found error of the organization; or the errors of a read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationMembersAsync(Guid organizationId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return GetPartsAsync(token => ReadAsync(this.OrganizationService, organizationId, token), organization => organization.InvolvedUser,
                this.OrganizationMemberService, includeReferenced, includeComposed, cancellationToken);
        }

        /// <summary>
        /// Adds a member to an organization; a membership whose owning organization is empty is given the organization of the route.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationMember">The membership the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization member, as a one-element array; a not-found error of the organization; an <see cref="OperationErrors.OwnerMismatch"/>
        /// error; or the errors of the creation.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="organizationMember"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> AddOrganizationMemberAsync(Guid organizationId, OrganizationMember organizationMember, CancellationToken cancellationToken)
        {
            return CreatePartAsync(token => ReadAsync(this.OrganizationService, organizationId, token), this.OrganizationMemberService, organizationMember,
                member => member.OwningOrganization, (member, ownerId) => member.OwningOrganization = ownerId, organizationId, cancellationToken);
        }

        /// <summary>
        /// Removes a member from an organization.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error of the member, or the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner the
        /// route names; or the errors of the deletion.
        /// </returns>
        public Task<ErrorOr<Deleted>> RemoveOrganizationMemberAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
        {
            return DeletePartAsync(this.OrganizationMemberService, this.ContainmentChainValidator, memberId, cancellationToken, organizationId);
        }

        /// <summary>
        /// Updates a member of an organization with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="organizationMember">The patch of the membership the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization member, as a one-element array; a not-found error of the member, or the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner the
        /// route names; an <see cref="OperationErrors.OwnerMismatch"/> error when the patch moves it to another organization; or the errors of the
        /// patch or of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="organizationMember"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateOrganizationMemberAsync(Guid organizationId, Guid memberId, ThingPatch<OrganizationMember> organizationMember,
            CancellationToken cancellationToken)
        {
            return PatchPartAsync(this.OrganizationMemberService, this.ThingPatcher, organizationMember,
                token => ReadPartAsync(this.OrganizationMemberService, this.ContainmentChainValidator, memberId, token, organizationId),
                member => member.OwningOrganization, organizationId, cancellationToken);
        }

        /// <summary>
        /// Reads the policy of an organization: the one its stored policy reference names.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization policy, followed by the Things it includes; a not-found error of the organization or of the policy, or the not-found
        /// error <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner
        /// the route names; or the errors of a read.
        /// </returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetOrganizationPolicyAsync(Guid organizationId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return ReadAsync(this.OrganizationService, organizationId, cancellationToken).ThenAsync(organization => GetPartAsync(this.OrganizationPolicyService,
                this.ContainmentChainValidator, organization.Policy, includeReferenced, includeComposed, cancellationToken, organizationId));
        }

        /// <summary>
        /// Updates the policy of an organization, the one its stored policy reference names, with the patch the request body carries: the members it
        /// omits keep their stored value.
        /// </summary>
        /// <param name="organizationId">The identifier of the organization.</param>
        /// <param name="organizationPolicy">The patch of the policy the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The organization policy, as a one-element array; a not-found error of the organization or of the policy, or the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner the
        /// route names; an <see cref="OperationErrors.OwnerMismatch"/> error when the patch moves it to another organization; or the errors of the
        /// patch or of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="organizationPolicy"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateOrganizationPolicyAsync(Guid organizationId, ThingPatch<OrganizationPolicy> organizationPolicy,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(organizationPolicy);

            return ReadAsync(this.OrganizationService, organizationId, cancellationToken).ThenAsync(organization => PatchPartAsync(this.OrganizationPolicyService,
                this.ThingPatcher, organizationPolicy,
                token => ReadPartAsync(this.OrganizationPolicyService, this.ContainmentChainValidator, organization.Policy, token, organizationId),
                policy => policy.OwningOrganization, organizationId, cancellationToken));
        }
    }
}
