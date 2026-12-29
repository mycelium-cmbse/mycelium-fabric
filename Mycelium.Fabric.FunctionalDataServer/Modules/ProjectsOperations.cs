// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectsOperations.cs" company="Starion Group S.A.">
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
    /// Serves the operations of the Projects tag of the interface control document through the service layer. The operations on the project, its
    /// members and its ownerships, and the read of its branch protection rules, are implemented; the replacement of its branch protection rules and
    /// the operations on its invitations answer <see cref="OperationErrors.NotImplemented"/>.
    /// </summary>
    public sealed class ProjectsOperations : OperationsBase, IProjectsOperations
    {
        /// <summary>
        /// The classes of the objects that can be created with a project.
        /// </summary>
        private static readonly Type[] ProjectPartClasses = [typeof(FunctionalProjectPolicy), typeof(ProjectMember), typeof(Ownership), typeof(BranchProtectionRule)];

        /// <summary>
        /// Initializes a new instance of the <see cref="ProjectsOperations"/> class.
        /// </summary>
        /// <param name="functionalProjectService">The service of the functional projects.</param>
        /// <param name="projectMemberService">The service of the project members.</param>
        /// <param name="ownershipService">The service of the ownerships.</param>
        /// <param name="branchProtectionRuleService">The service of the branch protection rules.</param>
        /// <param name="thingPatcher">The <see cref="IThingPatcher"/> that applies the patch of an update.</param>
        /// <param name="containmentChainValidator">The <see cref="IContainmentChainValidator"/> that validates the owners a nested route names.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public ProjectsOperations(IFunctionalProjectService functionalProjectService, IProjectMemberService projectMemberService, IOwnershipService ownershipService,
            IBranchProtectionRuleService branchProtectionRuleService, IThingPatcher thingPatcher, IContainmentChainValidator containmentChainValidator)
        {
            this.FunctionalProjectService = functionalProjectService ?? throw new ArgumentNullException(nameof(functionalProjectService));
            this.ProjectMemberService = projectMemberService ?? throw new ArgumentNullException(nameof(projectMemberService));
            this.OwnershipService = ownershipService ?? throw new ArgumentNullException(nameof(ownershipService));
            this.BranchProtectionRuleService = branchProtectionRuleService ?? throw new ArgumentNullException(nameof(branchProtectionRuleService));
            this.ThingPatcher = thingPatcher ?? throw new ArgumentNullException(nameof(thingPatcher));
            this.ContainmentChainValidator = containmentChainValidator ?? throw new ArgumentNullException(nameof(containmentChainValidator));
        }

        /// <summary>
        /// Gets the service of the functional projects.
        /// </summary>
        private IFunctionalProjectService FunctionalProjectService { get; }

        /// <summary>
        /// Gets the service of the project members.
        /// </summary>
        private IProjectMemberService ProjectMemberService { get; }

        /// <summary>
        /// Gets the service of the ownerships.
        /// </summary>
        private IOwnershipService OwnershipService { get; }

        /// <summary>
        /// Gets the service of the branch protection rules.
        /// </summary>
        private IBranchProtectionRuleService BranchProtectionRuleService { get; }

        /// <summary>
        /// Gets the <see cref="IThingPatcher"/> that applies the patch of an update.
        /// </summary>
        private IThingPatcher ThingPatcher { get; }

        /// <summary>
        /// Gets the <see cref="IContainmentChainValidator"/> that validates the owners a nested route names.
        /// </summary>
        private IContainmentChainValidator ContainmentChainValidator { get; }

        /// <summary>
        /// Reads every project through the functional project service.
        /// </summary>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The functional projects, followed by the Things they include; or the errors of the read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectsAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return this.FunctionalProjectService.ReadAllAsync(CreateQueryParameter(includeReferenced, includeComposed), cancellationToken);
        }

        /// <summary>
        /// Creates the project and the objects created with it that the request body carries, through the functional project service, which
        /// dispatches each object to the service of its class and writes them in one transaction. The body carries exactly one functional project, and
        /// otherwise only functional project policies, project members, ownerships and branch protection rules.
        /// </summary>
        /// <param name="things">The objects the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The objects created; an <see cref="OperationErrors.BodyInvalid"/> error when the body carries other objects, in which case the service is
        /// not called; or the errors of the creation, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateProjectAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            return CheckCreationBody(things, typeof(FunctionalProject), ProjectPartClasses)
                .ThenAsync(body => this.FunctionalProjectService.CreateAsync(body, cancellationToken));
        }

        /// <summary>
        /// Reads one project through the functional project service.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The functional project, followed by the Things it includes; a not-found error; or the errors of the read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return this.FunctionalProjectService.ReadByIdAsync(projectId, CreateQueryParameter(includeReferenced, includeComposed), cancellationToken);
        }

        /// <summary>
        /// Deletes one project through the functional project service; composition carries the delete down to the objects it contains.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns><see cref="Deleted"/>; a not-found error; or the errors of the deletion.</returns>
        public Task<ErrorOr<Deleted>> DeleteProjectAsync(Guid projectId, CancellationToken cancellationToken)
        {
            return this.FunctionalProjectService.DeleteAsync([projectId], cancellationToken);
        }

        /// <summary>
        /// Updates one project with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="functionalProject">The patch of the project the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The updated functional project; a not-found error; or the errors of the patch or of the update.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="functionalProject"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateProjectAsync(Guid projectId, ThingPatch<FunctionalProject> functionalProject, CancellationToken cancellationToken)
        {
            return PatchAsync(this.FunctionalProjectService, this.ThingPatcher, projectId, functionalProject, cancellationToken);
        }

        /// <summary>
        /// Reads the branch protection rules of a project: those its stored list of branch rules names.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The branch protection rules, followed by the Things they include; a not-found error of the project; or the errors of a read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetBranchProtectionRulesAsync(Guid projectId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return GetPartsAsync(token => ReadAsync(this.FunctionalProjectService, projectId, token), project => project.BranchRules, this.BranchProtectionRuleService,
                includeReferenced, includeComposed, cancellationToken);
        }

        /// <summary>
        /// Replaces the branch protection rules of a project; not implemented yet.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchProtectionRules">The branch protection rules the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> ReplaceBranchProtectionRulesAsync(Guid projectId, IReadOnlyList<BranchProtectionRule> branchProtectionRules,
            CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Reads the invitations to a project; not implemented yet.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectInvitationsAsync(Guid projectId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Invites a user to join a project; not implemented yet.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="projectInvitation">The invitation the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateProjectInvitationAsync(Guid projectId, ProjectInvitation projectInvitation, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Reads the members of a project: those its stored list of involved members names.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The project members, followed by the Things they include; a not-found error of the project; or the errors of a read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectMembersAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return GetPartsAsync(token => ReadAsync(this.FunctionalProjectService, projectId, token), project => project.Involves, this.ProjectMemberService,
                includeReferenced, includeComposed, cancellationToken);
        }

        /// <summary>
        /// Adds a member to a project; a membership whose owning project is empty is given the project of the route.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="projectMember">The membership the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The project member, as a one-element array; a not-found error of the project; an <see cref="OperationErrors.OwnerMismatch"/> error; or the
        /// errors of the creation.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="projectMember"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> AddProjectMemberAsync(Guid projectId, ProjectMember projectMember, CancellationToken cancellationToken)
        {
            return CreatePartAsync(token => ReadAsync(this.FunctionalProjectService, projectId, token), this.ProjectMemberService, projectMember,
                member => member.OwningProject, (member, ownerId) => member.OwningProject = ownerId, projectId, cancellationToken);
        }

        /// <summary>
        /// Removes a member from a project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error of the member, or the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner the
        /// route names; or the errors of the deletion.
        /// </returns>
        public Task<ErrorOr<Deleted>> RemoveProjectMemberAsync(Guid projectId, Guid memberId, CancellationToken cancellationToken)
        {
            return DeletePartAsync(this.ProjectMemberService, this.ContainmentChainValidator, memberId, cancellationToken, projectId);
        }

        /// <summary>
        /// Updates a member of a project with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="memberId">The identifier of the member.</param>
        /// <param name="projectMember">The patch of the membership the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The project member, as a one-element array; a not-found error of the member, or the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner the
        /// route names; an <see cref="OperationErrors.OwnerMismatch"/> error when the patch moves it to another project; or the errors of the patch
        /// or of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="projectMember"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateProjectMemberAsync(Guid projectId, Guid memberId, ThingPatch<ProjectMember> projectMember,
            CancellationToken cancellationToken)
        {
            return PatchPartAsync(this.ProjectMemberService, this.ThingPatcher, projectMember,
                token => ReadPartAsync(this.ProjectMemberService, this.ContainmentChainValidator, memberId, token, projectId), member => member.OwningProject, projectId,
                cancellationToken);
        }

        /// <summary>
        /// Reads the ownerships of a project: those its stored list of defined ownerships names.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The ownerships, followed by the Things they include; a not-found error of the project; or the errors of a read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetProjectOwnershipsAsync(Guid projectId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return GetPartsAsync(token => ReadAsync(this.FunctionalProjectService, projectId, token), project => project.Defines, this.OwnershipService,
                includeReferenced, includeComposed, cancellationToken);
        }

        /// <summary>
        /// Creates an ownership in a project; an ownership whose owning project is empty is given the project of the route.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownership">The ownership the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The ownership, as a one-element array; a not-found error of the project; an <see cref="OperationErrors.OwnerMismatch"/> error; or the
        /// errors of the creation.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="ownership"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateProjectOwnershipAsync(Guid projectId, Ownership ownership, CancellationToken cancellationToken)
        {
            return CreatePartAsync(token => ReadAsync(this.FunctionalProjectService, projectId, token), this.OwnershipService, ownership,
                created => created.OwningProject, (created, ownerId) => created.OwningProject = ownerId, projectId, cancellationToken);
        }

        /// <summary>
        /// Deletes an ownership of a project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error of the ownership, or the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner the
        /// route names; or the errors of the deletion.
        /// </returns>
        public Task<ErrorOr<Deleted>> DeleteProjectOwnershipAsync(Guid projectId, Guid ownershipId, CancellationToken cancellationToken)
        {
            return DeletePartAsync(this.OwnershipService, this.ContainmentChainValidator, ownershipId, cancellationToken, projectId);
        }

        /// <summary>
        /// Updates an ownership of a project with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="ownershipId">The identifier of the ownership.</param>
        /// <param name="ownership">The patch of the ownership the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The ownership, as a one-element array; a not-found error of the ownership, or the not-found error
        /// <see cref="IContainmentChainValidator.ContainerNotFoundCode"/> when the route does not hold, or the errors of the read of an owner the
        /// route names; an <see cref="OperationErrors.OwnerMismatch"/> error when the patch moves it to another project; or the errors of the patch
        /// or of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="ownership"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateProjectOwnershipAsync(Guid projectId, Guid ownershipId, ThingPatch<Ownership> ownership,
            CancellationToken cancellationToken)
        {
            return PatchPartAsync(this.OwnershipService, this.ThingPatcher, ownership,
                token => ReadPartAsync(this.OwnershipService, this.ContainmentChainValidator, ownershipId, token, projectId), stored => stored.OwningProject, projectId,
                cancellationToken);
        }
    }
}
