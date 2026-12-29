// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectDataVersioningService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Pim
{
    using System;
    using System.Collections.Frozen;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;
    using Mycelium.SDK.Library;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Extensions.Core.DTO;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    /// <summary>
    /// The ProjectDataVersioningService of Systems Modeling API and Services 1.0 §7.2.3, confined to the project of the request.
    /// </summary>
    public class ProjectDataVersioningService : ServiceBase, IProjectDataVersioningService
    {
        /// <summary>
        /// The smallest interval the data store distinguishes between two commit timestamps.
        /// </summary>
        private static readonly TimeSpan TimestampResolution = TimeSpan.FromTicks(10);

        /// <summary>
        /// The operations that committing and tagging a standard library release performs on its project.
        /// </summary>
        private static readonly ProjectOperation[] ReleaseOperations = [ProjectOperation.Commit, ProjectOperation.ManageTags];

        /// <summary>
        /// The log template of a created commit.
        /// </summary>
        private const string CommittedTemplate = "Created commit {CommitId} in project {ProjectId}, recording {VersionCount} versions for {RequestedCount} requested, "
                                                 + "restoring {RestoredCount} data and cascading {CascadedDeletionCount} deletions and {CascadedUpdateCount} updates";

        /// <summary>
        /// The log template of a merge commit.
        /// </summary>
        private const string MergedTemplate = "Merged commit {CommitId} into branch {BranchId} of project {ProjectId}, recording {VersionCount} versions, "
                                              + "restoring {RestoredCount} data and cascading {CascadedDeletionCount} deletions and {CascadedUpdateCount} updates";

        /// <summary>
        /// The log template of a head graph built from the state at a commit.
        /// </summary>
        private const string HeadBuiltTemplate = "Built the head graph of branch {BranchId} of project {ProjectId} from commit {CommitId} with {DataCount} data";

        /// <summary>
        /// Initializes a new instance of the <see cref="ProjectDataVersioningService"/> class.
        /// </summary>
        /// <param name="databaseHandler">The <see cref="IDatabaseHandler"/> that manages the transaction of the request.</param>
        /// <param name="projectScope">The <see cref="IProjectScope"/> of the request.</param>
        /// <param name="projectRepository">The <see cref="IProjectRepository"/> of the projects.</param>
        /// <param name="branchRepository">The <see cref="IBranchRepository"/> of the branches.</param>
        /// <param name="tagRepository">The <see cref="ITagRepository"/> of the tags.</param>
        /// <param name="commitRepository">The <see cref="ICommitRepository"/> of the commits.</param>
        /// <param name="dataVersionRepository">The <see cref="IDataVersionRepository"/> of the data versions.</param>
        /// <param name="commitGraphRepository">The <see cref="ICommitGraphRepository"/> that walks the commit graph.</param>
        /// <param name="dataRepository">The <see cref="IDataRepository"/> of the versioned payload.</param>
        /// <param name="headRepository">The <see cref="IHeadRepository"/> of the head graph of each branch.</param>
        /// <param name="referenceCatalog">The <see cref="IReferenceCatalog"/> that describes a payload for the head graph.</param>
        /// <param name="changeExpander">The <see cref="IChangeExpander"/> that adds the effects of a change to it before it is validated.</param>
        /// <param name="changeValidator">The <see cref="IChangeValidator"/> that validates a change before it is committed.</param>
        /// <param name="options">The <see cref="ProjectDataVersioningOptions"/>.</param>
        /// <param name="permissionService">The <see cref="IPermissionService"/> that decides which operations the actor of the request may perform.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that records the warnings and failures of the operations.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public ProjectDataVersioningService(IDatabaseHandler databaseHandler, IProjectScope projectScope, IProjectRepository projectRepository, IBranchRepository branchRepository,
            ITagRepository tagRepository, ICommitRepository commitRepository, IDataVersionRepository dataVersionRepository,
            ICommitGraphRepository commitGraphRepository, IDataRepository dataRepository, IHeadRepository headRepository, IReferenceCatalog referenceCatalog,
            IChangeExpander changeExpander, IChangeValidator changeValidator, IOptions<ProjectDataVersioningOptions> options, IPermissionService permissionService,
            ILogger<ProjectDataVersioningService> logger)
            : base(databaseHandler, projectScope, projectRepository, permissionService, logger)
        {
            this.Options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
            this.ChangeExpander = changeExpander ?? throw new ArgumentNullException(nameof(changeExpander));
            this.ChangeValidator = changeValidator ?? throw new ArgumentNullException(nameof(changeValidator));
            this.BranchRepository = branchRepository ?? throw new ArgumentNullException(nameof(branchRepository));
            this.TagRepository = tagRepository ?? throw new ArgumentNullException(nameof(tagRepository));
            this.CommitRepository = commitRepository ?? throw new ArgumentNullException(nameof(commitRepository));
            this.DataVersionRepository = dataVersionRepository ?? throw new ArgumentNullException(nameof(dataVersionRepository));
            this.CommitGraphRepository = commitGraphRepository ?? throw new ArgumentNullException(nameof(commitGraphRepository));
            this.DataRepository = dataRepository ?? throw new ArgumentNullException(nameof(dataRepository));
            this.HeadRepository = headRepository ?? throw new ArgumentNullException(nameof(headRepository));
            this.ReferenceCatalog = referenceCatalog ?? throw new ArgumentNullException(nameof(referenceCatalog));
            this.CleanupKinds = CleanupKindsOf(this.ReferenceCatalog);
        }

        /// <summary>
        /// Gets the <see cref="IBranchRepository"/> of the branches.
        /// </summary>
        private IBranchRepository BranchRepository { get; }

        /// <summary>
        /// Gets the <see cref="CascadeCleanupKinds"/> that tell the metaclasses apart when the cascade of a change is cleaned up.
        /// </summary>
        private CascadeCleanupKinds CleanupKinds { get; }

        /// <summary>
        /// Gets the <see cref="IChangeExpander"/> that adds the effects of a change to it before it is validated.
        /// </summary>
        private IChangeExpander ChangeExpander { get; }

        /// <summary>
        /// Gets the <see cref="IChangeValidator"/> that validates a change before it is committed.
        /// </summary>
        private IChangeValidator ChangeValidator { get; }

        /// <summary>
        /// Gets the <see cref="ICommitGraphRepository"/> that walks the commit graph.
        /// </summary>
        private ICommitGraphRepository CommitGraphRepository { get; }

        /// <summary>
        /// Gets the <see cref="ICommitRepository"/> of the commits.
        /// </summary>
        private ICommitRepository CommitRepository { get; }

        /// <summary>
        /// Gets the <see cref="IDataRepository"/> of the versioned payload.
        /// </summary>
        private IDataRepository DataRepository { get; }

        /// <summary>
        /// Gets the <see cref="IDataVersionRepository"/> of the data versions.
        /// </summary>
        private IDataVersionRepository DataVersionRepository { get; }

        /// <summary>
        /// Gets the <see cref="IHeadRepository"/> of the head graph of each branch.
        /// </summary>
        private IHeadRepository HeadRepository { get; }

        /// <summary>
        /// Gets the <see cref="ProjectDataVersioningOptions"/>.
        /// </summary>
        private ProjectDataVersioningOptions Options { get; }

        /// <summary>
        /// Gets the <see cref="IReferenceCatalog"/> that describes a payload for the head graph.
        /// </summary>
        private IReferenceCatalog ReferenceCatalog { get; }

        /// <summary>
        /// Gets the <see cref="ITagRepository"/> of the tags.
        /// </summary>
        private ITagRepository TagRepository { get; }

        /// <summary>
        /// Creates a branch of the project of the request whose head is the given commit.
        /// </summary>
        /// <param name="branch">The branch to create, of which only the name, aliases, description, owning project and head are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created branch, or the errors that prevented creating it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="branch"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException">The branch names a project other than the one of the request.</exception>
        public async Task<ErrorOr<Branch>> CreateBranchAsync(Branch branch, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(branch);

            if (string.IsNullOrWhiteSpace(branch.Name))
            {
                return Error.Validation("branch.name.missing", "A branch is created with a name.");
            }

            if (branch.Head is not { } requestedHeadId || requestedHeadId == Guid.Empty)
            {
                return Error.Validation("branch.head.missing", "A branch is created with a head commit.");
            }

            var projectId = branch.OwningProject;
            int? builtCount = null;

            var createdBranch = await this.WriteInProjectAsync<Branch>(projectId, ProjectOperation.ManageBranches, async transaction =>
            {
                var head = await ReadReferencedCommitAsync(this.CommitRepository, transaction, projectId, requestedHeadId, cancellationToken);

                if (head.IsError)
                {
                    return head.Errors;
                }

                var nameIsFree = await VerifyNameIsFreeAsync(this.BranchRepository, transaction, OwningProjectProperty, projectId, branch.Name, Guid.Empty, cancellationToken);

                if (nameIsFree.IsError)
                {
                    return nameIsFree.Errors;
                }

                var created = new Branch
                {
                    Id = Guid.CreateVersion7(),
                    Name = branch.Name,
                    Alias = AliasIncludingName(branch.Alias, branch.Name),
                    Description = branch.Description,
                    OwningProject = projectId,
                    Head = head.Value.Id,
                    Created = DateTime.UtcNow
                };

                var stored = await this.BranchRepository.CreateAsync(transaction, created, cancellationToken);

                if (stored.IsError)
                {
                    return stored.Errors;
                }

                var headed = await this.CreateBranchHeadAsync(transaction, projectId, stored.Value, cancellationToken);

                if (headed.IsError)
                {
                    return headed.Errors;
                }

                builtCount = headed.Value;

                return stored;
            }, cancellationToken);

            if (!createdBranch.IsError)
            {
                this.LogHeadBuilt(createdBranch.Value, builtCount, projectId);
            }

            return createdBranch;
        }

        /// <summary>
        /// Creates a commit of the given change on a branch of the project of the request, and moves the head of that branch to it.
        /// </summary>
        /// <param name="change">The <see cref="DataVersion"/> records that create, update or delete data.</param>
        /// <param name="branchId">The identifier of the branch, or <c>null</c> for the default branch of the project.</param>
        /// <param name="commit">The commit to create, of which only the name, aliases, description, owning project and previous commits are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created commit, or the errors that prevented creating it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="change"/> or <paramref name="commit"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException">The commit names a project other than the one of the request.</exception>
        /// <remarks>
        /// Annex A (PIM-PCB-010): the previous commits are the head of the branch together with the given ones, and the head moves to the
        /// created commit. The recorded change can exceed the requested one: §7.2.3 adds what the deletion of an element cascades to, the data the
        /// change depends on and the branch no longer holds is restored, §7.1.2 adds the versions that settle what the previous commits disagree on,
        /// and each <see cref="IElementEffect"/> what the change of an element entails.
        /// </remarks>
        public async Task<ErrorOr<Commit>> CreateCommitAsync(IReadOnlyList<DataVersion> change, Guid? branchId, Commit commit, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(change);
            ArgumentNullException.ThrowIfNull(commit);

            if (change.Count == 0)
            {
                return Error.Validation("change.missing", "A commit is created with at least one change.");
            }

            var projectId = commit.OwningProject;
            ChangeCounts counts = null;
            Branch opened = null;
            var settled = false;

            var created = await this.WriteInProjectAsync<Commit>(projectId, ProjectOperation.Commit, async transaction =>
            {
                var branch = await this.ReadBranchOrDefaultAsync(transaction, projectId, branchId, cancellationToken);

                if (branch.IsError)
                {
                    return branch.Errors;
                }

                var locked = await this.BeginChangeAsync(transaction, branch.Value, cancellationToken);

                if (locked.IsError)
                {
                    return locked.Errors;
                }

                opened = locked.Value;
                var head = opened.Head;

                List<Guid> otherParents = [.. (commit.PreviousCommits ?? []).Where(parentId => parentId != Guid.Empty && parentId != head).Distinct()];

                var fullChange = await this.IncludeParentChangesAsync(transaction, projectId, opened, otherParents, change, cancellationToken);

                if (fullChange.IsError)
                {
                    return fullChange.Errors;
                }

                var committed = await this.CommitChangeAsync(transaction, projectId, opened, fullChange.Value, otherParents, commit, Guid.CreateVersion7(), cancellationToken);

                if (committed.IsError)
                {
                    return committed.Errors;
                }

                counts = committed.Value.Counts;
                settled = !committed.Value.IsRecorded;

                return committed.Value.Commit;
            }, _ => settled, cancellationToken);

            if (!created.IsError && settled)
            {
                this.LogSettled(opened.Id, projectId, created.Value.Id, change.Count);

                return created;
            }

            if (!created.IsError && this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation(CommittedTemplate, created.Value.Id, projectId, created.Value.Change.Count, change.Count, counts.RestoredCount,
                    counts.CascadedDeletionCount, counts.CascadedUpdateCount);
            }

            return created;
        }

        /// <summary>
        /// Creates a tag of the project of the request on the given commit.
        /// </summary>
        /// <param name="tag">The tag to create, of which only the name, aliases, description, owning project and tagged commit are read.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created tag, or the errors that prevented creating it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException">The tag names a project other than the one of the request.</exception>
        public async Task<ErrorOr<Tag>> CreateTagAsync(Tag tag, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(tag);

            if (string.IsNullOrWhiteSpace(tag.Name))
            {
                return Error.Validation("tag.name.missing", "A tag is created with a name.");
            }

            if (tag.TaggedCommit == Guid.Empty)
            {
                return Error.Validation("tag.taggedCommit.missing", "A tag is created on a commit.");
            }

            var projectId = tag.OwningProject;

            return await this.WriteInProjectAsync(projectId, ProjectOperation.ManageTags, async transaction =>
            {
                var taggedCommit = await ReadReferencedCommitAsync(this.CommitRepository, transaction, projectId, tag.TaggedCommit, cancellationToken);

                if (taggedCommit.IsError)
                {
                    return taggedCommit.Errors;
                }

                var nameIsFree = await VerifyNameIsFreeAsync(this.TagRepository, transaction, OwningProjectProperty, projectId, tag.Name, Guid.Empty, cancellationToken);

                if (nameIsFree.IsError)
                {
                    return nameIsFree.Errors;
                }

                var created = new Tag
                {
                    Id = Guid.CreateVersion7(),
                    Name = tag.Name,
                    Alias = AliasIncludingName(tag.Alias, tag.Name),
                    Description = tag.Description,
                    OwningProject = projectId,
                    TaggedCommit = taggedCommit.Value.Id,
                    Created = DateTime.UtcNow
                };

                return await this.TagRepository.CreateAsync(transaction, created, cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Deletes a branch of the project of the request, leaving its commits in place.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The deleted branch, or the errors that prevented deleting it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        /// <remarks>
        /// The default branch is refused, a deliberate choice where Annex A is silent: §7.1.2 gives a project exactly one default branch.
        /// </remarks>
        public Task<ErrorOr<Branch>> DeleteBranchAsync(Guid projectId, Guid branchId, CancellationToken cancellationToken)
        {
            return this.WriteInProjectAsync(projectId, ProjectOperation.ManageBranches, async transaction =>
            {
                var project = await this.ProjectRepository.ReadForUpdateAsync(transaction, projectId, cancellationToken);

                if (project.IsError)
                {
                    return project.Errors;
                }

                var branch = await this.ReadBranchAsync(transaction, projectId, branchId, cancellationToken);

                if (branch.IsError)
                {
                    return branch.Errors;
                }

                if (project.Value.DefaultBranch == branchId)
                {
                    return Error.Conflict("branch.default", $"Branch {branchId} is the default branch of project {projectId}; set another default branch before deleting it.");
                }

                return await this.BranchRepository.MarkDeletedAsync(transaction, branchId, cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Deletes a tag of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="tagId">The identifier of the tag.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The deleted tag, or the errors that prevented deleting it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Tag>> DeleteTagAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken)
        {
            return this.WriteInProjectAsync(projectId, ProjectOperation.ManageTags, async transaction =>
            {
                var tag = await this.ReadTagAsync(transaction, projectId, tagId, cancellationToken);

                if (tag.IsError)
                {
                    return tag.Errors;
                }

                return await this.TagRepository.MarkDeletedAsync(transaction, tagId, cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Gets one page of the differences between the state of the project at two of its commits.
        /// </summary>
        /// <param name="baseCommitId">The identifier of the commit compared against.</param>
        /// <param name="compareCommitId">The identifier of the commit that is compared.</param>
        /// <param name="changeTypes">The kinds of difference to keep, all of them when empty.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of differences, ordered by data identity, or the errors that prevented computing them.</returns>
        /// <exception cref="InvalidOperationException">No project is in scope.</exception>
        public Task<ErrorOr<PagedResult<DataDifference>>> DiffCommitsAsync(Guid baseCommitId, Guid compareCommitId, IReadOnlyList<ChangeType> changeTypes,
            QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            var projectId = this.ProjectScope.ProjectId;
            List<ChangeType> selectedTypes = [.. (changeTypes ?? []).Distinct()];

            return this.ReadInProjectAsync(projectId, async transaction =>
            {
                var baseCommit = await ReadReferencedCommitAsync(this.CommitRepository, transaction, projectId, baseCommitId, cancellationToken);

                if (baseCommit.IsError)
                {
                    return baseCommit.Errors;
                }

                var compareCommit = await ReadReferencedCommitAsync(this.CommitRepository, transaction, projectId, compareCommitId, cancellationToken);

                return compareCommit.IsError
                    ? compareCommit.Errors
                    : await this.CommitGraphRepository.ReadDifferencesAsync(transaction, baseCommitId, compareCommitId, selectedTypes, queryParameters, cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Gets a branch of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The branch, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Branch>> GetBranchByIdAsync(Guid projectId, Guid branchId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => this.ReadBranchAsync(transaction, projectId, branchId, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Gets one page of the branches of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of branches, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<Branch>>> GetBranchesAsync(Guid projectId, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => ReadOwnedAsync(this.BranchRepository, transaction, projectId, queryParameters, cancellationToken),
                cancellationToken);
        }

        /// <summary>
        /// Gets a branch of the project of the request that an operation takes as an input reference, or its default branch.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch, or <c>null</c> for the default branch of the project.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The branch, whose head is <c>null</c> while the project has no commit, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Branch>> GetBranchOrDefaultAsync(Guid projectId, Guid? branchId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => this.ReadBranchOrDefaultAsync(transaction, projectId, branchId, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Gets a commit of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The commit, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Commit>> GetCommitByIdAsync(Guid projectId, Guid commitId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => this.ReadCommitAsync(transaction, projectId, commitId, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Gets one page of the change a commit of the project of the request carries.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="changeTypes">The kinds of change to keep, all of them when empty.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of <see cref="DataVersion"/> records, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<DataVersion>>> GetCommitChangeAsync(Guid projectId, Guid commitId, IReadOnlyList<ChangeType> changeTypes, QueryParameters queryParameters,
            CancellationToken cancellationToken)
        {
            List<ChangeType> selectedTypes = [.. (changeTypes ?? []).Distinct()];

            return this.ReadInProjectAsync(projectId, async transaction =>
            {
                var commit = await ReadReferencedCommitAsync(this.CommitRepository, transaction, projectId, commitId, cancellationToken);

                return commit.IsError
                    ? commit.Errors
                    : await this.CommitGraphRepository.ReadChangeAsync(transaction, commitId, selectedTypes, queryParameters, cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Gets one <see cref="DataVersion"/> of the change a commit of the project of the request carries.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="changeId">The identifier of the <see cref="DataVersion"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="DataVersion"/>, or <see cref="ErrorType.NotFound"/> when the commit carries no such change.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<DataVersion>> GetCommitChangeByIdAsync(Guid projectId, Guid commitId, Guid changeId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, async transaction =>
            {
                var commit = await ReadReferencedCommitAsync(this.CommitRepository, transaction, projectId, commitId, cancellationToken);

                if (commit.IsError)
                {
                    return commit.Errors;
                }

                var version = await this.DataVersionRepository.ReadByIdAsync(transaction, changeId, cancellationToken);

                if (version.IsError)
                {
                    return version.Errors;
                }

                return version.Value.Commit == commitId
                    ? version
                    : Error.NotFound("dataVersion.notFound", $"The DataVersion {changeId} is not a change of commit {commitId}.");
            }, cancellationToken);
        }

        /// <summary>
        /// Gets one page of the commits of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of commits, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<Commit>>> GetCommitsAsync(Guid projectId, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => ReadOwnedAsync(this.CommitRepository, transaction, projectId, queryParameters, cancellationToken),
                cancellationToken);
        }

        /// <summary>
        /// Gets the versions of the data of the project of the request with the given identifiers.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="versionIds">The identifiers of the versions.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions found, none for an identifier the project has no version of, or the errors that prevented reading them.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="versionIds"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<IReadOnlyList<DataVersion>>> GetDataVersionsByIdsAsync(Guid projectId, IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(versionIds);

            return this.ReadInProjectAsync(projectId, transaction => this.DataVersionRepository.ReadByIdsAsync(transaction, projectId, versionIds, cancellationToken),
                cancellationToken);
        }

        /// <summary>
        /// Gets the default branch of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The default branch, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Branch>> GetDefaultBranchAsync(Guid projectId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => this.ReadBranchOrDefaultAsync(transaction, projectId, null, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Gets the head commit of a branch of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch, or <c>null</c> for the default branch of the project.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The head commit, <see cref="ErrorType.NotFound"/> when the project has no commit yet, or the errors that prevented reading it.
        /// </returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Commit>> GetHeadCommitAsync(Guid projectId, Guid? branchId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, async transaction =>
            {
                var branch = await this.ReadBranchOrDefaultAsync(transaction, projectId, branchId, cancellationToken);

                if (branch.IsError)
                {
                    return branch.Errors;
                }

                return branch.Value.Head is { } headId
                    ? await this.ReadCommitAsync(transaction, projectId, headId, cancellationToken)
                    : Error.NotFound("branch.head.none", $"Branch {branch.Value.Id} has no head commit: project {projectId} has no commit yet.");
            }, cancellationToken);
        }

        /// <summary>
        /// Gets a tag of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="tagId">The identifier of the tag.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The tag, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Tag>> GetTagByIdAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => this.ReadTagAsync(transaction, projectId, tagId, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Gets the commit a tag of the project of the request is on.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="tagId">The identifier of the tag.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The tagged commit, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<Commit>> GetTaggedCommitAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, async transaction =>
            {
                var tag = await this.ReadTagAsync(transaction, projectId, tagId, cancellationToken);

                return tag.IsError ? tag.Errors : await this.ReadCommitAsync(transaction, projectId, tag.Value.TaggedCommit, cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Gets one page of the tags of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of tags, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<Tag>>> GetTagsAsync(Guid projectId, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            return this.ReadInProjectAsync(projectId, transaction => ReadOwnedAsync(this.TagRepository, transaction, projectId, queryParameters, cancellationToken),
                cancellationToken);
        }

        /// <summary>
        /// Merges commits of the project of the request into one of its branches.
        /// </summary>
        /// <param name="baseBranchId">The identifier of the branch merged into.</param>
        /// <param name="commitsToMergeIds">The identifiers of the commits to merge.</param>
        /// <param name="resolution">The data that resolves the conflicts of the merge.</param>
        /// <param name="description">The description of the merge commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="MergeResult"/> with either the merge commit or the unresolved conflicts, or the errors that prevented the merge.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="commitsToMergeIds"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException">No project is in scope.</exception>
        /// <remarks>
        /// A data identity conflicts when the branch and a merged commit, or two merged commits, changed it differently since their
        /// merge base, or when one side changed data the other side's deletion of an element takes with it. Commits the head already
        /// descends from are not merged again, and a merge that brings no change answers the head itself rather than an empty commit.
        /// </remarks>
        public async Task<ErrorOr<MergeResult>> MergeIntoBranchAsync(Guid baseBranchId, IReadOnlyList<Guid> commitsToMergeIds, IReadOnlyList<IData> resolution, string description,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(commitsToMergeIds);

            var projectId = this.ProjectScope.ProjectId;
            List<IData> resolvingData = [.. resolution ?? []];

            if (commitsToMergeIds.Count == 0)
            {
                return Error.Validation("commitsToMerge.missing", "A merge names at least one commit to merge.");
            }

            if (resolvingData.Any(data => data == null || data.Id == Guid.Empty) || resolvingData.DistinctBy(data => data.Id).Count() != resolvingData.Count)
            {
                return Error.Validation("resolution.invalid", "Every resolving data carries its own, distinct identifier.");
            }

            ChangeCounts counts = null;
            Branch opened = null;
            var settled = false;
            var mergedCount = 0;

            var merged = await this.WriteInProjectAsync<MergeResult>(projectId, ProjectOperation.Merge, async transaction =>
            {
                var referenced = await this.ReadReferencedBranchAsync(transaction, projectId, baseBranchId, cancellationToken);

                if (referenced.IsError)
                {
                    return referenced.Errors;
                }

                var locked = await this.BeginChangeAsync(transaction, referenced.Value, cancellationToken);

                if (locked.IsError)
                {
                    return locked.Errors;
                }

                opened = locked.Value;
                var branch = opened;

                var pending = await this.ReadCommitsToMergeAsync(transaction, projectId, branch, commitsToMergeIds, cancellationToken);

                if (pending.IsError)
                {
                    return pending.Errors;
                }

                if (pending.Value.Count == 0)
                {
                    return new MergeResult { MergeCommit = branch.Head };
                }

                var plan = await this.PlanMergeAsync(transaction, HeadOf(branch), pending.Value, cancellationToken);

                if (plan.IsError)
                {
                    return plan.Errors;
                }

                var resolvedIds = resolvingData.Select(data => data.Id).ToHashSet();
                List<Guid> unresolved = [.. plan.Value.Conflicts.Where(identityId => !resolvedIds.Contains(identityId))];

                if (unresolved.Count > 0)
                {
                    return this.Conflicted(pending.Value.Count, baseBranchId, projectId, unresolved);
                }

                List<DataVersion> change =
                [
                    .. plan.Value.Changes.Where(version => !resolvedIds.Contains(version.Identity.Id)),
                    .. resolvingData.Select(data => new DataVersion { Identity = new DataIdentity { Id = data.Id }, Payload = data })
                ];

                if (change.Count == 0)
                {
                    return new MergeResult { MergeCommit = branch.Head };
                }

                mergedCount = change.Count;

                var mergeCommit = await this.CommitChangeAsync(transaction, projectId, branch, change, pending.Value, new Commit { Description = description },
                    Guid.CreateVersion7(), cancellationToken);

                if (mergeCommit.IsError)
                {
                    return mergeCommit.Errors;
                }

                counts = mergeCommit.Value.Counts;
                settled = !mergeCommit.Value.IsRecorded;

                return new MergeResult { MergeCommit = mergeCommit.Value.Commit.Id };
            }, _ => settled, cancellationToken);

            if (!merged.IsError && settled)
            {
                this.LogSettled(baseBranchId, projectId, merged.Value.MergeCommit.Value, mergedCount);

                return merged;
            }

            if (merged.IsError && merged.Errors.TrueForAll(error => error.Code == DependentUpdatedError.Code))
            {
                return new MergeResult { Conflict = [.. merged.Errors.SelectMany(error => (List<Guid>)error.Metadata[DependentUpdatedError.IdentitiesMetadataKey]).Distinct()] };
            }

            if (!merged.IsError && counts != null && this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation(MergedTemplate, merged.Value.MergeCommit, baseBranchId, projectId, counts.VersionCount, counts.RestoredCount,
                    counts.CascadedDeletionCount, counts.CascadedUpdateCount);
            }

            return merged;
        }

        /// <summary>
        /// Commits a release of a standard library to the default branch of its project, as the commit its catalog entry names, and tags it with the release.
        /// </summary>
        /// <param name="library">The <see cref="StandardLibraryProject"/> of the library, whose project exists.</param>
        /// <param name="release">The release, as the OMG <c>SysML-v2-Release</c> repository tags it.</param>
        /// <param name="change">The <see cref="DataVersion"/>s of the release: its elements and the project usages of the libraries it uses.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The commit of the release, the tagged commit when the release is already committed, <see cref="ErrorType.Forbidden"/> when the actor in scope may not
        /// commit and tag the project, <see cref="ErrorType.Conflict"/> when the project holds another release, or the errors that prevented committing it.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="library"/> or <paramref name="change"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="release"/> is <c>null</c>, empty or white space.</exception>
        /// <remarks>
        /// Not a PIM operation: it keeps the commit and tag identifiers of the catalog entry, which <see cref="CreateCommitAsync"/> and
        /// <see cref="CreateTagAsync"/> generate.
        /// </remarks>
        public Task<ErrorOr<Commit>> ProvisionStandardLibraryReleaseAsync(StandardLibraryProject library, string release, IReadOnlyList<DataVersion> change,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(library);
            ArgumentException.ThrowIfNullOrWhiteSpace(release);
            ArgumentNullException.ThrowIfNull(change);

            return this.WriteAsync(async transaction =>
            {
                foreach (var operation in ReleaseOperations)
                {
                    var authorized = await this.PermissionService.AuthorizeAsync(library.Id, operation, cancellationToken);

                    if (authorized.IsError)
                    {
                        return authorized.Errors;
                    }
                }

                var tag = await this.TagRepository.ReadByIdAsync(transaction, library.QueryTagId(release), cancellationToken);

                if (!tag.IsError)
                {
                    return await this.ReadCommitAsync(transaction, library.Id, tag.Value.TaggedCommit, cancellationToken);
                }

                if (tag.FirstError.Type != ErrorType.NotFound)
                {
                    return tag.Errors;
                }

                var heldTags = await this.TagRepository.ReadByFilterAsync(transaction, SearchFilter.EqualTo(OwningProjectProperty, library.Id),
                    new QueryParameters { PageSize = 1 }, cancellationToken);

                if (heldTags.IsError)
                {
                    return heldTags.Errors;
                }

                if (heldTags.Value.Records is [var heldTag, ..])
                {
                    return Error.Conflict("standardLibrary.release.held",
                        $"Project {library.Id} holds release '{heldTag.Name}' of the standard library '{library.Name}'; moving it to release '{release}' is not supported.");
                }

                var branch = await this.BranchRepository.ReadByIdAsync(transaction, library.DefaultBranchId, cancellationToken);

                if (branch.IsError)
                {
                    return branch.Errors;
                }

                var opened = await this.BeginChangeAsync(transaction, branch.Value, cancellationToken);

                if (opened.IsError)
                {
                    return opened.Errors;
                }

                var template = new Commit { Description = $"Release {release} of the standard library '{library.Name}'." };
                var committed = await this.CommitChangeAsync(transaction, library.Id, opened.Value, change, [], template, library.QueryCommitId(release), cancellationToken);

                if (committed.IsError)
                {
                    return committed.Errors;
                }

                var releaseTag = new Tag
                {
                    Id = library.QueryTagId(release),
                    Name = release,
                    Alias = [release],
                    OwningProject = library.Id,
                    TaggedCommit = committed.Value.Commit.Id,
                    Created = DateTime.UtcNow
                };

                var createdTag = await this.TagRepository.CreateAsync(transaction, releaseTag, cancellationToken);

                return createdTag.IsError ? createdTag.Errors : committed.Value.Commit;
            }, cancellationToken);
        }

        /// <summary>
        /// Makes a branch of the project of the request its default branch.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The updated project, or the errors that prevented updating it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        /// <remarks>
        /// Annex A (PIM-PCB-009) leaves the project unchanged for a branch that is not one of the project's and reports that the project has no
        /// such branch, whoever owns it; the project is not returned alongside the error, since the REST/HTTP PSM answers a failure with an error body only.
        /// </remarks>
        public Task<ErrorOr<Project>> SetDefaultBranchAsync(Guid projectId, Guid branchId, CancellationToken cancellationToken)
        {
            return this.WriteInProjectAsync(projectId, ProjectOperation.Administer, async transaction =>
            {
                var project = await this.ProjectRepository.ReadForUpdateAsync(transaction, projectId, cancellationToken);

                if (project.IsError)
                {
                    return project.Errors;
                }

                var branch = await this.ReadBranchAsync(transaction, projectId, branchId, cancellationToken);

                if (branch.IsError)
                {
                    return branch.Errors;
                }

                project.Value.DefaultBranch = branchId;

                return await this.ProjectRepository.UpdateAsync(transaction, project.Value, cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Gives the metaclasses the clean-up of a cascade tells apart, as the catalog knows them.
        /// </summary>
        /// <param name="referenceCatalog">The <see cref="IReferenceCatalog"/>.</param>
        /// <returns>The <see cref="CascadeCleanupKinds"/>.</returns>
        private static CascadeCleanupKinds CleanupKindsOf(IReferenceCatalog referenceCatalog)
        {
            return new CascadeCleanupKinds(referenceCatalog.ConcreteKindsOf("Connector"), referenceCatalog.ConcreteKindsOf("Association"),
                referenceCatalog.ConcreteKindsOf("ReferenceSubsetting"), referenceCatalog.ConcreteKindsOf("FeatureTyping"), referenceCatalog.ConcreteKindsOf("FeatureChaining"),
                referenceCatalog.ConcreteKindsOf("Specialization").Concat(referenceCatalog.ConcreteKindsOf("Conjugation")).ToFrozenSet());
        }

        /// <summary>
        /// Gives the error of a change that creates or updates data that its own deletions delete.
        /// </summary>
        /// <param name="dependentIds">The identifiers of the data the change creates or updates.</param>
        /// <param name="deletedIds">The identifiers of the deletions of the change they depend on.</param>
        /// <returns>The <see cref="ErrorType.Validation"/> error, whose metadata names every identity involved.</returns>
        private static Error DependentUpdated(IReadOnlyCollection<Guid> dependentIds, IReadOnlyCollection<Guid> deletedIds)
        {
            List<Guid> involved = [.. dependentIds.Concat(deletedIds).Distinct()];

            return Error.Validation(DependentUpdatedError.Code,
                $"The change creates or updates {string.Join(", ", dependentIds)}, which the deletion of {string.Join(", ", deletedIds)} deletes.",
                new Dictionary<string, object> { [DependentUpdatedError.IdentitiesMetadataKey] = involved });
        }

        /// <summary>
        /// Gives the clause of the contract of an effect phase that a version returned by one of its effects breaks.
        /// </summary>
        /// <param name="phase">The <see cref="EffectPhase"/> of the effect.</param>
        /// <param name="effect">The version the effect returns.</param>
        /// <param name="identityId">The identifier of the data the version names, <see cref="Guid.Empty"/> when it names none.</param>
        /// <param name="changed">The versions the change already holds, by data identity.</param>
        /// <param name="previousState">The state at the previous commits, by data identity.</param>
        /// <returns>The breach, or <c>null</c> when the version keeps to the contract.</returns>
        private static string EffectBreach(EffectPhase phase, DataVersion effect, Guid identityId, Dictionary<Guid, DataVersion> changed, IPreviousState previousState)
        {
            return (phase, effect.Payload) switch
            {
                _ when identityId == Guid.Empty => "names no data",
                (EffectPhase.Deletion, _) when changed.ContainsKey(identityId) => "versions data the change already versions",
                (EffectPhase.Deletion, not null) => "creates or updates data",
                (EffectPhase.Deletion, null) when !previousState.Contains(identityId) => "deletes data the previous commits do not hold",
                (not EffectPhase.Deletion, null) => "deletes data",
                (not EffectPhase.Deletion, _) when changed.TryGetValue(identityId, out var version) && version.Payload == null => "updates data the change deletes",
                (not EffectPhase.Deletion, _) when effect.Identity is { } identity && identity.Id != Guid.Empty && identity.Id != identityId =>
                    "names an identity that is not the identifier of its payload",
                _ => null
            };
        }

        /// <summary>
        /// Gives the data identity a version of the given identifier belongs to, reusing the one at the previous commits.
        /// </summary>
        /// <param name="identityId">The identifier of the data identity.</param>
        /// <param name="previousState">The <see cref="IPreviousState"/> of the change, which has read the identity.</param>
        /// <returns>The existing <see cref="DataIdentity"/>, or a new one when the data is created.</returns>
        private static DataIdentity ExistingOrNewIdentity(Guid identityId, IPreviousState previousState)
        {
            return previousState.Find(identityId)?.Identity ?? new DataIdentity { Id = identityId };
        }

        /// <summary>
        /// Gives the head commit of a branch, which every branch here has: a project starts with an initial commit and a branch is created on a commit.
        /// </summary>
        /// <param name="branch">The <see cref="Branch"/>.</param>
        /// <returns>The identifier of the head commit.</returns>
        /// <exception cref="InvalidOperationException">The branch has no head commit.</exception>
        private static Guid HeadOf(Branch branch) => branch.Head ?? throw new InvalidOperationException($"Branch {branch.Id} has no head commit.");

        /// <summary>
        /// Mints the identifier of a new <see cref="DataVersion"/>.
        /// </summary>
        /// <returns>A version 7 UUID.</returns>
        /// <remarks>
        /// §7.1.2 asks for a randomly generated UUID; RFC 9562 version 7 keeps 74 random bits behind its time prefix, which makes the inserts on the
        /// primary key of <c>element_version</c> time-ordered.
        /// </remarks>
        private static Guid NewVersionId() => Guid.CreateVersion7();

        /// <summary>
        /// Gives the creation timestamp of a commit, strictly newer than every one of its previous commits at the resolution of the store.
        /// </summary>
        /// <param name="previousCommits">The previous commits.</param>
        /// <returns>The creation timestamp.</returns>
        /// <remarks>
        /// Systems Modeling API and Services 1.0 §7.1.2 requires version histories to increase monotonically in time.
        /// </remarks>
        private static DateTime NextCreated(IEnumerable<Commit> previousCommits)
        {
            var now = ToStoreResolution(DateTime.UtcNow);
            var latest = ToStoreResolution(previousCommits.Select(commit => commit.Created).DefaultIfEmpty(DateTime.MinValue).Max());

            return now > latest ? now : latest + TimestampResolution;
        }

        /// <summary>
        /// Gets the list of the data an owner owns that holds an owned data.
        /// </summary>
        /// <param name="owner">The payload of the owner.</param>
        /// <param name="ownership">The <see cref="Ownership"/> that lists the owned data.</param>
        /// <param name="owned">The list of the owner in that ownership, or <c>null</c> when the owner cannot own in it.</param>
        /// <returns><c>true</c> when the owner can own in the ownership.</returns>
        private static bool TryGetOwnedData(IData owner, Ownership ownership, out List<Guid> owned)
        {
            owned = owner is IElement element ? ownership.GetOwned(element) : null;
            return owned != null;
        }

        /// <summary>
        /// Gives the owner data names in one of its ownerships.
        /// </summary>
        /// <param name="data">The payload, or <c>null</c> for a deletion.</param>
        /// <param name="ownership">The <see cref="Ownership"/>.</param>
        /// <returns>The identifier of the owner, or <c>null</c> when the data names none in that ownership.</returns>
        private static Guid? OwnerIn(IData data, Ownership ownership) => data is IElement element ? ownership.GetOwner(element) : null;

        /// <summary>
        /// Reads one page of the records of a project.
        /// </summary>
        /// <typeparam name="TRecord">The type of record that is read.</typeparam>
        /// <param name="repository">The <see cref="IRecordRepository{TRecord}"/> of the records.</param>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the read takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of records, or the errors that prevented reading it.</returns>
        private static Task<ErrorOr<PagedResult<TRecord>>> ReadOwnedAsync<TRecord>(IRecordRepository<TRecord> repository, IDataStoreTransaction transaction, Guid projectId,
            QueryParameters queryParameters, CancellationToken cancellationToken) where TRecord : Record
        {
            return repository.ReadByFilterAsync(transaction, SearchFilter.EqualTo(OwningProjectProperty, projectId), queryParameters, cancellationToken);
        }

        /// <summary>
        /// Gives the owned data of an owner once a change is applied.
        /// </summary>
        /// <param name="headList">The owned data of the owner at the head.</param>
        /// <param name="clientList">The owned data the request gives the owner, or <c>null</c> when the owner is not in the request.</param>
        /// <param name="arrived">The data the change creates, restores or moves in under the owner.</param>
        /// <param name="survives">Whether owned data is neither deleted nor moved out by the change.</param>
        /// <returns>
        /// The client's list restricted to surviving data the owner holds or receives, in the client's order, then the surviving data at the head the
        /// client does not list, then the received data it does not list; without client list, the surviving data at the head then the received data.
        /// </returns>
        /// <remarks>
        /// Data a stale client list leaves out is kept, since a concurrent change may have added it; only a deletion or a move removes data.
        /// </remarks>
        private static List<Guid> ReconcileOwnedData(IReadOnlyList<Guid> headList, IReadOnlyList<Guid> clientList, IReadOnlyList<Guid> arrived, Func<Guid, bool> survives)
        {
            var held = headList.Concat(arrived).ToHashSet();
            IReadOnlyList<Guid> listed = clientList ?? [];

            return
            [
                .. listed.Where(ownedId => survives(ownedId) && held.Contains(ownedId))
                    .Concat(headList.Where(ownedId => survives(ownedId) && !listed.Contains(ownedId)))
                    .Concat(arrived.Where(ownedId => !listed.Contains(ownedId)))
                    .Distinct()
            ];
        }

        /// <summary>
        /// Resolves versions requested for a change into the versions that are written.
        /// </summary>
        /// <param name="pending">The <see cref="PendingChange"/> resolved so far.</param>
        /// <param name="requested">The versions requested.</param>
        /// <returns>The versions to add to the change, or the validation errors of the request.</returns>
        /// <remarks>
        /// Systems Modeling API and Services 1.0 §7.1.2 keeps the identity of a version unique within a change.
        /// </remarks>
        private static ErrorOr<List<DataVersion>> ResolveChange(PendingChange pending, IReadOnlyList<DataVersion> requested)
        {
            List<DataVersion> versions = [];
            var identityIds = pending.ByIdentity.Keys.ToHashSet();

            foreach (var request in requested)
            {
                var version = ResolveVersion(request, pending.PreviousState);

                if (version.IsError)
                {
                    return version.Errors;
                }

                if (!identityIds.Add(version.Value.Identity.Id))
                {
                    return Error.Validation("change.identity.duplicate", $"The change versions the data {version.Value.Identity.Id} more than once.");
                }

                versions.Add(version.Value);
            }

            return versions;
        }

        /// <summary>
        /// Resolves one <see cref="DataVersion"/> of a requested change into the version that is written.
        /// </summary>
        /// <param name="version">The requested <see cref="DataVersion"/>.</param>
        /// <param name="previousState">The <see cref="IPreviousState"/> of the change, which has read the identity.</param>
        /// <returns>The version that is written, or the validation error of the request.</returns>
        /// <remarks>
        /// Systems Modeling API and Services 1.0 §7.2.3: a creation may leave its identity empty, an update names an existing identity,
        /// and a deletion names the identity it deletes and has no payload. §7.1.2 requires every data to provide its identifier
        /// and makes it the identifier of its identity; every version gets a new identifier.
        /// </remarks>
        private static ErrorOr<DataVersion> ResolveVersion(DataVersion version, IPreviousState previousState)
        {
            if (version == null)
            {
                return Error.Validation("change.missing", "A change does not hold an empty DataVersion.");
            }

            var identityId = version.Identity?.Id ?? Guid.Empty;

            if (version.Payload == null)
            {
                if (identityId == Guid.Empty)
                {
                    return Error.Validation("change.identity.missing", "A deletion names the identity of the data it deletes.");
                }
            }
            else
            {
                if (version.Payload.Id == Guid.Empty)
                {
                    return Error.Validation("change.payload.id.missing", "The data a change versions carries its own identifier.");
                }

                if (identityId != Guid.Empty && identityId != version.Payload.Id)
                {
                    return Error.Validation("change.identity.mismatch", $"The identity {identityId} is not the identifier {version.Payload.Id} of the data it versions.");
                }

                identityId = version.Payload.Id;
            }

            return new DataVersion
            {
                Id = NewVersionId(),
                Identity = ExistingOrNewIdentity(identityId, previousState),
                Payload = version.Payload
            };
        }

        /// <summary>
        /// Truncates a timestamp to the resolution the store keeps.
        /// </summary>
        /// <param name="timestamp">The timestamp.</param>
        /// <returns>The timestamp as the store keeps it.</returns>
        private static DateTime ToStoreResolution(DateTime timestamp)
        {
            return new DateTime(timestamp.Ticks - timestamp.Ticks % TimestampResolution.Ticks, timestamp.Kind);
        }

        /// <summary>
        /// Verifies that the versions the effects of one phase return keep to the contract of the phase.
        /// </summary>
        /// <param name="phase">The <see cref="EffectPhase"/> of the effects.</param>
        /// <param name="effects">The versions the effects return.</param>
        /// <param name="versions">The versions of the change so far.</param>
        /// <param name="previousState">The <see cref="IPreviousState"/> of the change, which has read the identities of the effects.</param>
        /// <returns>The versions, a deletion that several effects return being kept once.</returns>
        /// <exception cref="InvalidOperationException">A version breaks the contract of the phase, or creating or updating effects version the same data twice.</exception>
        /// <remarks>
        /// A breach is a defect of an effect, not of the request, so it is not reported as a validation error of the change.
        /// </remarks>
        private static List<DataVersion> VerifyEffects(EffectPhase phase, IReadOnlyList<DataVersion> effects, IReadOnlyList<DataVersion> versions,
            IPreviousState previousState)
        {
            var changed = versions.ToDictionary(version => version.Identity.Id);
            var effectIds = new HashSet<Guid>();
            List<DataVersion> verified = [];

            foreach (var effect in effects)
            {
                var identityId = effect.Payload?.Id ?? effect.Identity?.Id ?? Guid.Empty;
                var breach = EffectBreach(phase, effect, identityId, changed, previousState);

                if (breach != null)
                {
                    throw new InvalidOperationException($"An effect of the {phase} phase {breach}: {identityId}.");
                }

                if (effectIds.Add(identityId))
                {
                    verified.Add(effect);
                }
                else if (phase != EffectPhase.Deletion)
                {
                    throw new InvalidOperationException($"The effects of the {phase} phase version the data {identityId} more than once.");
                }
            }

            return verified;
        }

        /// <summary>
        /// Leaves out of the description of data the owner and the references that a state does not hold.
        /// </summary>
        /// <param name="element">The <see cref="HeadElement"/> that describes the data.</param>
        /// <param name="heldIds">The identifiers of the data the state holds.</param>
        /// <returns>The description restricted to the state.</returns>
        private static HeadElement WithinState(HeadElement element, HashSet<Guid> heldIds)
        {
            return element with
            {
                OwnerId = element.OwnerId is { } ownerId && heldIds.Contains(ownerId) ? ownerId : null,
                References = [.. element.References.Where(reference => heldIds.Contains(reference.TargetId))]
            };
        }

        /// <summary>
        /// Adds to a change what the cascade of its deletions touched in the head graph: the deletion of the data it deleted, and a version without the
        /// references to deleted data of the data it kept.
        /// </summary>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="cascade">The data the cascade touched since the change was opened.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions added to the change, or <see cref="DependentUpdatedError.Code"/> when the cascade deleted data the change creates or updates.</returns>
        /// <exception cref="InvalidOperationException">The cascade touched data that neither the previous commits nor the change hold.</exception>
        /// <remarks>
        /// Systems Modeling API and Services 1.0 §7.2.3: deleting an element deletes its incoming relationships and removes the references to it. A version
        /// the change already holds is rewritten rather than duplicated.
        /// </remarks>
        private async Task<ErrorOr<List<DataVersion>>> AbsorbCascadeAsync(PendingChange pending, IReadOnlyList<HeadChange> cascade,
            CancellationToken cancellationToken)
        {
            var read = await pending.PreviousState.ReadAsync([.. cascade.Select(change => change.IdentityId)], cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            List<DataVersion> added = [];
            List<Guid> dependentIds = [];

            foreach (var (identityId, isDeleted) in cascade)
            {
                var changed = pending.ByIdentity.GetValueOrDefault(identityId);
                var previous = pending.PreviousState.Find(identityId);

                if (changed is { Payload: null })
                {
                    continue;
                }

                if (changed != null && isDeleted && !pending.CascadedIds.Contains(identityId))
                {
                    dependentIds.Add(identityId);
                }
                else if (changed != null)
                {
                    changed.Payload = isDeleted ? null : this.ReferenceCatalog.WithoutReferencesTo(changed.Payload, pending.DeletedIds);
                }
                else if (previous?.Payload == null)
                {
                    throw new InvalidOperationException(
                        $"The head graph of branch {pending.BranchId} cascaded to {identityId}, which neither the previous commits nor the change hold.");
                }
                else
                {
                    added.Add(new DataVersion
                    {
                        Id = NewVersionId(),
                        Identity = previous.Identity,
                        Payload = isDeleted ? null : this.ReferenceCatalog.WithoutReferencesTo(previous.Payload, pending.DeletedIds)
                    });
                }
            }

            if (dependentIds.Count > 0)
            {
                var causes = await this.CausingDeletionsAsync(pending, dependentIds, cancellationToken);

                return causes.IsError ? causes.Errors : DependentUpdated(dependentIds, causes.Value);
            }

            pending.Add(added);
            pending.CascadedIds.UnionWith(added.Select(version => version.Identity.Id));

            return added;
        }

        /// <summary>
        /// Applies versions to the head graph of the branch of a change and adds them to the change, together with the data their writes depend on,
        /// what their deletions cascade to and the owners whose owned data they change.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="versions">The resolved versions, new to the change or already in it with a rewritten payload.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions applied or added to the change, or the errors that prevented applying them.</returns>
        /// <remarks>
        /// Writes precede deletions, so that data the change moves out of a deleted owner survives it. A deletion of data the head graph no longer holds is
        /// left out of the change, since an earlier deletion of the change took it and its cascade records it (§7.1.2: a change only versions what it changes).
        /// </remarks>
        private async Task<ErrorOr<List<DataVersion>>> ApplyAsync(IDataStoreTransaction transaction, PendingChange pending, IReadOnlyList<DataVersion> versions,
            CancellationToken cancellationToken)
        {
            List<DataVersion> applied = [.. versions.Where(version => version.Payload != null)];

            var written = await this.PutToHeadAsync(transaction, pending, applied, cancellationToken);

            if (written.IsError)
            {
                return written.Errors;
            }

            List<Guid> writtenIds = [.. applied.Select(version => version.Identity.Id)];
            var deletedCount = 0;

            foreach (var deletion in versions.Where(version => version.Payload == null))
            {
                pending.RequestedDeletionIds.Add(deletion.Identity.Id);
                pending.DeletedIds.Add(deletion.Identity.Id);

                var deleted = await this.HeadRepository.DeleteAsync(transaction, pending.BranchId, deletion.Identity.Id, cancellationToken);

                if (deleted.IsError)
                {
                    return deleted.Errors;
                }

                if (deleted.Value)
                {
                    applied.Add(deletion);
                    deletedCount++;
                }
            }

            pending.Add([.. applied.Where(version => !pending.ByIdentity.ContainsKey(version.Identity.Id))]);

            if (deletedCount > 0)
            {
                var cleaned = await this.CleanUpCascadeAsync(transaction, pending, cancellationToken);

                if (cleaned.IsError)
                {
                    return cleaned.Errors;
                }
            }

            var cascade = await this.HeadRepository.ReadChangesAsync(transaction, pending.BranchId, cancellationToken);

            if (cascade.IsError)
            {
                return cascade.Errors;
            }

            pending.DeletedIds.UnionWith(cascade.Value.Where(change => change.IsDeleted).Select(change => change.IdentityId));

            var restored = await this.SettleAsync(transaction, pending, writtenIds, cancellationToken);

            if (restored.IsError)
            {
                return restored.Errors;
            }

            var cascaded = await this.AbsorbCascadeAsync(pending, cascade.Value, cancellationToken);

            if (cascaded.IsError)
            {
                return cascaded.Errors;
            }

            var reconciled = await ReconcileOwnershipAsync(pending, cancellationToken);

            if (reconciled.IsError)
            {
                return reconciled.Errors;
            }

            return (List<DataVersion>)[.. applied, .. restored.Value, .. cascaded.Value, .. reconciled.Value];
        }

        /// <summary>
        /// Opens a change on a branch: waits for any other change on it to commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branch">The <see cref="Branch"/>, whose head is set to the one the change builds on.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="Branch"/>, or the errors that prevented opening the change.</returns>
        /// <remarks>
        /// The REST/HTTP PSM carries no previous commit for a change (§8.1.3), so a change builds on the head of its branch at the time it is applied.
        /// </remarks>
        private async Task<ErrorOr<Branch>> BeginChangeAsync(IDataStoreTransaction transaction, Branch branch, CancellationToken cancellationToken)
        {
            var head = await this.HeadRepository.BeginChangeAsync(transaction, branch.Id, cancellationToken);

            if (head.IsError)
            {
                return head.Errors;
            }

            branch.Head = head.Value;

            return branch;
        }

        /// <summary>
        /// Fills the empty, attached head graph of a new branch from the state at a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch, whose head graph is empty.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The number of data in the head graph, or the errors that prevented building it.</returns>
        /// <remarks>
        /// The versions are loaded first, so that the payloads are read through the head graph of the branch, which holds the state at its head from then on.
        /// An owner or a reference the state does not hold is left out, so that the head graph accepts whatever the history recorded.
        /// </remarks>
        private async Task<ErrorOr<int>> BuildHeadAsync(IDataStoreTransaction transaction, Guid projectId, Guid branchId, Guid commitId, CancellationToken cancellationToken)
        {
            var loaded = await this.HeadRepository.LoadHeadAsync(transaction, branchId, projectId, commitId, cancellationToken);

            if (loaded.IsError)
            {
                return loaded.Errors;
            }

            var state = await this.CommitGraphRepository.ReadVersionedDataAsync(transaction, commitId, cancellationToken);

            if (state.IsError)
            {
                return state.Errors;
            }

            var heldIds = state.Value.Select(version => version.Identity.Id).ToHashSet();

            List<HeadElement> elements =
            [
                .. state.Value.Where(version => version.Payload != null).Select(version => WithinState(this.ReferenceCatalog.Describe(version.Payload, version.Id), heldIds))
            ];

            foreach (var batch in elements.Chunk(this.Options.HeadBuildBatchSize))
            {
                var put = await this.HeadRepository.PutAsync(transaction, branchId, projectId, batch, cancellationToken);

                if (put.IsError)
                {
                    return put.Errors;
                }
            }

            return elements.Count;
        }

        /// <summary>
        /// Finds the deletions requested by a change that the deletion of the given data follows from, through their owners, their relationship ends and,
        /// for a relationship, its owned related elements.
        /// </summary>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="deletedIds">The identifiers of the deleted data.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The identifiers of the requested deletions found, or of every requested deletion when none is found, or the errors of the reads.</returns>
        private async Task<ErrorOr<List<Guid>>> CausingDeletionsAsync(PendingChange pending, IEnumerable<Guid> deletedIds, CancellationToken cancellationToken)
        {
            var visited = deletedIds.ToHashSet();
            List<Guid> frontier = [.. visited];
            List<Guid> causes = [];

            while (frontier.Count > 0)
            {
                causes.AddRange(frontier.Where(pending.RequestedDeletionIds.Contains));
                List<Guid> unexplained = [.. frontier.Where(identityId => !pending.RequestedDeletionIds.Contains(identityId))];

                var read = await pending.PreviousState.ReadAsync(unexplained, cancellationToken);

                if (read.IsError)
                {
                    return read.Errors;
                }

                frontier =
                [
                    .. unexplained.Select(identityId => pending.ByIdentity.GetValueOrDefault(identityId)?.Payload ?? pending.PreviousState.Find(identityId)?.Payload)
                        .Where(payload => payload != null)
                        .SelectMany(this.DependedOnIds)
                        .Where(visited.Add)
                ];
            }

            return causes.Count > 0 ? causes : [.. pending.RequestedDeletionIds];
        }

        /// <summary>
        /// Deletes from the head graph of the branch of a change what the cascade of its deletions left incoherent, until nothing is left.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented the clean-up.</returns>
        /// <remarks>
        /// Systems Modeling API and Services 1.0 §7.2.3: the deletion of an element deletes its incoming relationships. The ends of a connector or an
        /// association are derived (KerML <c>Connector::relatedFeature</c>, <c>Association::relatedType</c>) and stored nowhere, so the relationship goes when
        /// the cascade deleted what defined one of its ends; only the cascade is repaired, never a deletion the client requested.
        /// </remarks>
        private async Task<ErrorOr<Success>> CleanUpCascadeAsync(IDataStoreTransaction transaction, PendingChange pending, CancellationToken cancellationToken)
        {
            var cleaned = await this.HeadRepository.CleanUpCascadeAsync(transaction, pending.BranchId, pending.RequestedDeletionIds, this.CleanupKinds, cancellationToken);

            if (cleaned.IsError)
            {
                return cleaned.Errors;
            }

            if (cleaned.Value.Count > 0 && this.Logger.IsEnabled(LogLevel.Debug))
            {
                this.Logger.LogDebug("Cleaned up the cascade on branch {BranchId}: deleted {ChainedFeatureCount} features whose chain lost a feature, "
                                     + "{RelationshipCount} relationships whose end lost what defined it and {SpecializingRelationshipCount} relationships "
                                     + "inheriting their ends", pending.BranchId, cleaned.Value.ChainedFeatureCount, cleaned.Value.RelationshipCount,
                    cleaned.Value.SpecializingRelationshipCount);
            }

            return Result.Success;
        }

        /// <summary>
        /// Creates the head graph of a new branch: a copy of the head graph of a branch whose head is the same commit or a descendant of it, rewound to that
        /// commit, or one built from the state at it when no live branch has such a head.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branch">The new <see cref="Branch"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The number of data the head graph was built with, <c>null</c> when it was copied, or the errors that prevented creating it.</returns>
        /// <remarks>
        /// The source is copied in one snapshot and never locked, so the changes on it go on while the branch is created; the rewind costs as much as the
        /// changes made on the source since the commit, not as much as the model.
        /// </remarks>
        private async Task<ErrorOr<int?>> CreateBranchHeadAsync(IDataStoreTransaction transaction, Guid projectId, Branch branch, CancellationToken cancellationToken)
        {
            var sources = await this.CommitGraphRepository.ReadBranchesAtOrAfterAsync(transaction, HeadOf(branch), branch.Id, cancellationToken);

            if (sources.IsError)
            {
                return sources.Errors;
            }

            var sourceId = sources.Value.Count > 0 ? sources.Value[0] : (Guid?)null;
            var staged = await this.HeadRepository.StageHeadAsync(transaction, branch.Id, sourceId, cancellationToken);

            if (staged.IsError)
            {
                return staged.Errors;
            }

            var copied = staged.Value.HasValue;

            if (sourceId is { } source && staged.Value is { } sourceHeadId && sourceHeadId != branch.Head)
            {
                var rewound = await this.RewindStagedHeadAsync(transaction, projectId, branch, source, sourceHeadId, cancellationToken);

                if (rewound.IsError)
                {
                    return rewound.Errors;
                }

                copied = rewound.Value;
            }

            var attached = await this.HeadRepository.AttachHeadAsync(transaction, branch.Id, cancellationToken);

            if (attached.IsError)
            {
                return attached.Errors;
            }

            if (copied)
            {
                return (int?)null;
            }

            var built = await this.BuildHeadAsync(transaction, projectId, branch.Id, HeadOf(branch), cancellationToken);

            return built.IsError ? built.Errors : built.Value;
        }

        /// <summary>
        /// Writes a commit of a change on a branch, whose change is open, and moves the head of the branch to it.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the writes take part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branch">The <see cref="Branch"/> the commit is made on, with the head the change builds on, if the project has a commit.</param>
        /// <param name="change">The change, including the versions that settle what the previous commits disagree on.</param>
        /// <param name="otherParentIds">The identifiers of the previous commits besides the head of the branch.</param>
        /// <param name="template">The commit whose name, aliases and description are kept.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The created commit with the counts of what it records, the head commit when the change leaves nothing to record, or the errors that prevented
        /// creating it.
        /// </returns>
        /// <remarks>
        /// Annex A (PIM-PCB-010) has the service generate the identifier of the commit, so a PIM operation passes a new one and never keeps the caller's.
        /// </remarks>
        private async Task<ErrorOr<CommittedChange>> CommitChangeAsync(IDataStoreTransaction transaction, Guid projectId, Branch branch, IReadOnlyList<DataVersion> change,
            IReadOnlyList<Guid> otherParentIds, Commit template, Guid commitId, CancellationToken cancellationToken)
        {
            IEnumerable<Guid> parentIds = branch.Head is { } headId ? [headId, .. otherParentIds] : otherParentIds;
            List<Guid> previousIds = [.. parentIds.Where(commitId => commitId != Guid.Empty).Distinct()];

            var previousCommits = await this.ReadCommitsAsync(transaction, projectId, previousIds, cancellationToken);

            if (previousCommits.IsError)
            {
                return previousCommits.Errors;
            }

            var previousState = await PreviousState.CreateAsync(transaction, branch.Id, previousIds, this.NeededIds(change), this.CommitGraphRepository,
                cancellationToken);

            if (previousState.IsError)
            {
                return previousState.Errors;
            }

            var pending = new PendingChange(projectId, branch, previousState.Value);
            var expanded = await this.ExpandChangeAsync(transaction, pending, change, cancellationToken);

            if (expanded.IsError)
            {
                return expanded.Errors;
            }

            if (pending.Versions.Count == 0)
            {
                var head = await this.ReadCommitAsync(transaction, projectId, HeadOf(branch), cancellationToken);

                return head.IsError ? head.Errors : new CommittedChange(head.Value, pending.Count(), false);
            }

            var owned = await this.VerifyOwnershipAcyclicAsync(transaction, pending, cancellationToken);

            if (owned.IsError)
            {
                return owned.Errors;
            }

            var validated = await this.ChangeValidator.ValidateAsync(new ChangeContext(transaction, pending.Versions, pending.PreviousState, this.DataRepository),
                cancellationToken);

            if (validated.IsError)
            {
                return validated.Errors;
            }

            var commit = new Commit
            {
                Id = commitId,
                Name = template.Name,
                Alias = AliasIncludingName(template.Alias, template.Name),
                Description = template.Description,
                OwningProject = projectId,
                Created = NextCreated(previousCommits.Value),
                PreviousCommits = previousIds,
                Change = [.. pending.Versions.Select(version => version.Id)]
            };

            var created = await this.CommitRepository.CreateAsync(transaction, commit, cancellationToken);

            if (created.IsError)
            {
                return created.Errors;
            }

            var written = await this.WriteVersionsAsync(transaction, commit.Id, pending.Versions, cancellationToken);

            if (written.IsError)
            {
                return written.Errors;
            }

            var pointed = await this.HeadRepository.SetVersionsAsync(transaction, branch.Id,
                pending.Versions.Where(version => version.Payload != null).ToDictionary(version => version.Identity.Id, version => version.Id), cancellationToken);

            if (pointed.IsError)
            {
                return pointed.Errors;
            }

            var moved = await this.CommitGraphRepository.MoveHeadAsync(transaction, branch.Id, branch.Head, commit.Id, cancellationToken);

            return moved.IsError ? moved.Errors : new CommittedChange(created.Value, pending.Count(), true);
        }

        /// <summary>
        /// Computes one round of the effects of a phase, updates in place the versions of the change they rewrite and resolves the versions they add.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="change">The versions of the change so far.</param>
        /// <param name="unseen">The versions of the change whose effects are computed.</param>
        /// <param name="phase">The <see cref="EffectPhase"/> whose effects are computed.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The resolved versions the effects add and the versions of the change they updated, or the errors of the effects.</returns>
        /// <exception cref="InvalidOperationException">An effect breaks the contract of <paramref name="phase"/>.</exception>
        private async Task<ErrorOr<(List<DataVersion> Added, List<DataVersion> Updated)>> ComputeEffectsAsync(IDataStoreTransaction transaction,
            PendingChange pending, IReadOnlyList<DataVersion> change, IReadOnlyList<DataVersion> unseen, EffectPhase phase, CancellationToken cancellationToken)
        {
            var context = new ChangeContext(transaction, change, pending.PreviousState, this.DataRepository);
            var effects = await this.ChangeExpander.ComputeEffectsAsync(context, unseen, phase, cancellationToken);

            if (effects.IsError)
            {
                return effects.Errors;
            }

            var effectsRead = await pending.PreviousState.ReadAsync([.. effects.Value.Select(effect => effect.Payload?.Id ?? effect.Identity?.Id ?? Guid.Empty)],
                cancellationToken);

            if (effectsRead.IsError)
            {
                return effectsRead.Errors;
            }

            var changed = change.ToDictionary(version => version.Identity.Id);
            var verified = VerifyEffects(phase, effects.Value, change, pending.PreviousState).ToLookup(effect => changed.ContainsKey(effect.Payload?.Id ?? Guid.Empty));

            foreach (var payload in verified[true].Select(effect => effect.Payload))
            {
                changed[payload.Id].Payload = payload;
            }

            List<DataVersion> updated = [.. verified[true].Select(effect => changed[effect.Payload.Id])];
            var added = ResolveChange(pending, [.. verified[false]]);

            return added.IsError ? added.Errors : (added.Value, updated);
        }

        /// <summary>
        /// Gives the result of a merge that left conflicts, after logging them.
        /// </summary>
        /// <param name="commitCount">The number of commits merged.</param>
        /// <param name="branchId">The identifier of the branch merged into.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="conflicts">The identifiers of the conflicting data identities.</param>
        /// <returns>The <see cref="MergeResult"/> that reports the conflicts.</returns>
        private MergeResult Conflicted(int commitCount, Guid branchId, Guid projectId, List<Guid> conflicts)
        {
            if (this.Logger.IsEnabled(LogLevel.Warning))
            {
                this.Logger.LogWarning("Merging {CommitCount} commits into branch {BranchId} of project {ProjectId} left {ConflictCount} conflicts unresolved",
                    commitCount, branchId, projectId, conflicts.Count);
            }

            return new MergeResult { Conflict = conflicts };
        }

        /// <summary>
        /// Leaves out of a set of merged commits those another commit of the set descends from.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the reads take part in.</param>
        /// <param name="commitIds">The identifiers of the merged commits.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The identifiers of the commits no other commit of the set descends from, or the errors that prevented reading their ancestry.</returns>
        /// <remarks>
        /// A commit and one of its own ancestors would otherwise read as two sides that changed the same data differently.
        /// </remarks>
        private async Task<ErrorOr<List<Guid>>> ExcludeAncestorsOfOthersAsync(IDataStoreTransaction transaction, List<Guid> commitIds, CancellationToken cancellationToken)
        {
            if (commitIds.Count < 2)
            {
                return commitIds;
            }

            var ancestorsOfOthers = new HashSet<Guid>();

            foreach (var commitId in commitIds)
            {
                var ancestry = await this.CommitGraphRepository.ReadAncestryAsync(transaction, commitId, cancellationToken);

                if (ancestry.IsError)
                {
                    return ancestry.Errors;
                }

                ancestorsOfOthers.UnionWith(ancestry.Value.Select(commit => commit.Id).Where(ancestorId => ancestorId != commitId));
            }

            return commitIds.Where(commitId => !ancestorsOfOthers.Contains(commitId)).ToList();
        }

        /// <summary>
        /// Gives the owner and the reference targets of a payload.
        /// </summary>
        /// <param name="payload">The payload.</param>
        /// <returns>The identifiers of the data the payload names.</returns>
        private IEnumerable<Guid> DescribedIds(IData payload)
        {
            var described = this.ReferenceCatalog.Describe(payload, Guid.Empty);

            return described.References.Select(reference => reference.TargetId).Prepend(described.OwnerId ?? Guid.Empty);
        }

        /// <summary>
        /// Gives the data whose deletion takes the given data with it: its owner, its relationship ends and, for a relationship, its owned related elements.
        /// </summary>
        /// <param name="payload">The payload of the data.</param>
        /// <returns>The identifiers of the data depended on.</returns>
        private IEnumerable<Guid> DependedOnIds(IData payload)
        {
            var described = this.ReferenceCatalog.Describe(payload, Guid.Empty);

            return
            [
                .. described.OwnerId.HasValue ? [described.OwnerId.Value] : Array.Empty<Guid>(),
                .. described.References.Where(reference => reference.IsRelationshipEnd).Select(reference => reference.TargetId),
                .. (payload as IRelationship)?.OwnedRelatedElement ?? []
            ];
        }

        /// <summary>
        /// Resolves a change and applies it to the head graph of its branch, together with what it cascades to, what it depends on and what its effects entail.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/> that collects the versions.</param>
        /// <param name="change">The change.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented resolving the change.</returns>
        /// <exception cref="InvalidOperationException">An effect breaks the contract of its <see cref="EffectPhase"/>, or a phase does not settle.</exception>
        /// <remarks>
        /// The <see cref="EffectPhase.Request"/> effects see the request as the client sent it, once, and their versions are applied with it. Each later
        /// <see cref="EffectPhase"/> computes the effects of every version of the change, then of the versions it adds, until it adds none, before the next
        /// phase starts; since only the deletion phase deletes, and it only deletes, every deletion is known before a write effect runs. Outside the
        /// deletion phase an effect may rewrite data the change versions, which then counts as unseen again, so a phase is bounded in rounds.
        /// </remarks>
        private async Task<ErrorOr<Success>> ExpandChangeAsync(IDataStoreTransaction transaction, PendingChange pending, IReadOnlyList<DataVersion> change,
            CancellationToken cancellationToken)
        {
            var requested = ResolveChange(pending, change);

            if (requested.IsError)
            {
                return requested.Errors;
            }

            pending.RequestedIds.UnionWith(requested.Value.Where(version => version.Payload != null).Select(version => version.Identity.Id));

            var known = await this.VerifyDeletionsKnownAsync(transaction, pending, requested.Value, cancellationToken);

            if (known.IsError)
            {
                return known.Errors;
            }

            var entailed = await this.ComputeEffectsAsync(transaction, pending, requested.Value, requested.Value, EffectPhase.Request, cancellationToken);

            if (entailed.IsError)
            {
                return entailed.Errors;
            }

            var applied = await this.ApplyAsync(transaction, pending, [.. requested.Value, .. entailed.Value.Added], cancellationToken);

            if (applied.IsError)
            {
                return applied.Errors;
            }

            foreach (var phase in Enum.GetValues<EffectPhase>().Where(phase => phase != EffectPhase.Request))
            {
                List<DataVersion> unseen = [.. pending.Versions];
                var round = 0;

                while (unseen.Count > 0)
                {
                    if (round++ == this.Options.MaxEffectRounds)
                    {
                        throw new InvalidOperationException(
                            $"The {phase} effects of the change on branch {pending.BranchId} did not settle in {this.Options.MaxEffectRounds} rounds.");
                    }

                    var resolved = await this.ComputeEffectsAsync(transaction, pending, pending.Versions, unseen, phase, cancellationToken);

                    if (resolved.IsError)
                    {
                        return resolved.Errors;
                    }

                    var added = await this.ApplyAsync(transaction, pending, [.. resolved.Value.Added, .. resolved.Value.Updated], cancellationToken);

                    if (added.IsError)
                    {
                        return added.Errors;
                    }

                    unseen = added.Value;
                }
            }

            return Result.Success;
        }

        /// <summary>
        /// Completes a requested change with what the previous commits of a commit disagree on, once its conflicts are verified to be resolved.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the reads take part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branch">The <see cref="Branch"/> the commit is made on, with the head the change builds on.</param>
        /// <param name="otherParentIds">The identifiers of the other previous commits.</param>
        /// <param name="change">The requested change.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The completed change, or <see cref="ErrorType.Validation"/> when a conflict is left unresolved.</returns>
        /// <remarks>
        /// Systems Modeling API and Services 1.0 §7.1.2 requires a commit to resolve all conflicts in its parent commits; the merged
        /// versions the requested change does not name are added, as <see cref="MergeIntoBranchAsync"/> adds them.
        /// </remarks>
        private async Task<ErrorOr<List<DataVersion>>> IncludeParentChangesAsync(IDataStoreTransaction transaction, Guid projectId, Branch branch, List<Guid> otherParentIds,
            IReadOnlyList<DataVersion> change, CancellationToken cancellationToken)
        {
            List<DataVersion> fullChange = [.. change];

            if (otherParentIds.Count == 0)
            {
                return fullChange;
            }

            var otherParents = await this.ReadCommitsAsync(transaction, projectId, otherParentIds, cancellationToken);

            if (otherParents.IsError)
            {
                return otherParents.Errors;
            }

            var mergedIds = await this.ExcludeAncestorsOfOthersAsync(transaction, otherParentIds, cancellationToken);

            if (mergedIds.IsError)
            {
                return mergedIds.Errors;
            }

            var plan = await this.PlanMergeAsync(transaction, HeadOf(branch), mergedIds.Value, cancellationToken);

            if (plan.IsError)
            {
                return plan.Errors;
            }

            var changedIds = change.Where(version => version != null).Select(version => version.Identity?.Id ?? version.Payload?.Id ?? Guid.Empty).ToHashSet();
            List<Guid> unresolved = [.. plan.Value.Conflicts.Where(identityId => !changedIds.Contains(identityId))];

            if (unresolved.Count > 0)
            {
                return Error.Validation("commit.conflict.unresolved",
                    $"The change leaves the conflicts between the previous commits on {string.Join(", ", unresolved)} unresolved.");
            }

            fullChange.AddRange(plan.Value.Changes.Where(version => !changedIds.Contains(version.Identity.Id)));

            return fullChange;
        }

        /// <summary>
        /// Logs that the head graph of a branch was built from the state at a commit, which costs a read of the whole state.
        /// </summary>
        /// <param name="branch">The created <see cref="Branch"/>.</param>
        /// <param name="builtCount">The number of data its head graph was built with, or <c>null</c> when it was copied.</param>
        /// <param name="projectId">The identifier of the project.</param>
        private void LogHeadBuilt(Branch branch, int? builtCount, Guid projectId)
        {
            if (builtCount.HasValue && this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation(HeadBuiltTemplate, branch.Id, projectId, branch.Head, builtCount.Value);
            }
        }

        /// <summary>
        /// Logs that a change left nothing to record, so that no commit was created and the head of its branch stayed where it was.
        /// </summary>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="headId">The identifier of the head commit returned instead of a new commit.</param>
        /// <param name="requestedCount">The number of versions requested.</param>
        private void LogSettled(Guid branchId, Guid projectId, Guid headId, int requestedCount)
        {
            if (this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation("Created no commit on branch {BranchId} of project {ProjectId}: its head {CommitId} already settles the {RequestedCount} "
                                           + "requested versions", branchId, projectId, headId, requestedCount);
            }
        }

        /// <summary>
        /// Computes the changes a merge brings in and the data identities it cannot merge.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the reads take part in.</param>
        /// <param name="headId">The identifier of the head commit of the branch merged into.</param>
        /// <param name="mergedCommitIds">The identifiers of the merged commits.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="MergePlan"/>, or the errors that prevented computing it.</returns>
        private async Task<ErrorOr<MergePlan>> PlanMergeAsync(IDataStoreTransaction transaction, Guid headId, IReadOnlyList<Guid> mergedCommitIds,
            CancellationToken cancellationToken)
        {
            var mergeBase = await this.CommitGraphRepository.ReadMergeBaseAsync(transaction, [headId, .. mergedCommitIds], cancellationToken);

            if (mergeBase.IsError && mergeBase.FirstError.Type != ErrorType.NotFound)
            {
                return mergeBase.Errors;
            }

            var baseState = await this.ReadStateAsync(transaction, mergeBase.IsError ? [] : [mergeBase.Value.Id], cancellationToken);

            if (baseState.IsError)
            {
                return baseState.Errors;
            }

            var ours = await this.ReadStateAsync(transaction, [headId], cancellationToken);

            if (ours.IsError)
            {
                return ours.Errors;
            }

            List<Dictionary<Guid, DataVersion>> theirs = [];

            foreach (var mergedCommitId in mergedCommitIds)
            {
                var state = await this.ReadStateAsync(transaction, [mergedCommitId], cancellationToken);

                if (state.IsError)
                {
                    return state.Errors;
                }

                theirs.Add(state.Value);
            }

            var identityIds = baseState.Value.Keys.Union(ours.Value.Keys).Union(theirs.SelectMany(state => state.Keys)).Order();
            var plan = new MergePlan();

            foreach (var identityId in identityIds)
            {
                plan.Include(identityId, baseState.Value.GetValueOrDefault(identityId), ours.Value.GetValueOrDefault(identityId),
                    [.. theirs.Select(state => state.GetValueOrDefault(identityId))]);
            }

            return plan;
        }

        /// <summary>
        /// Gives the data identities a requested change reads at its previous commits: those it versions, and the owners and reference targets of its payloads.
        /// </summary>
        /// <param name="change">The requested change.</param>
        /// <returns>The identifiers of the data identities.</returns>
        private List<Guid> NeededIds(IReadOnlyList<DataVersion> change)
        {
            return
            [
                .. change.Where(version => version != null)
                    .SelectMany(version => version.Payload == null
                        ? [version.Identity?.Id ?? Guid.Empty]
                        : (IEnumerable<Guid>)[version.Identity?.Id ?? Guid.Empty, version.Payload.Id, .. this.DescribedIds(version.Payload)])
                    .Where(identityId => identityId != Guid.Empty)
                    .Distinct()
            ];
        }

        /// <summary>
        /// Creates the identities of versions with a payload and writes them to the head graph of the branch of a change.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="versions">The versions, each with a payload.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented the write.</returns>
        private async Task<ErrorOr<Success>> PutToHeadAsync(IDataStoreTransaction transaction, PendingChange pending, List<DataVersion> versions,
            CancellationToken cancellationToken)
        {
            if (versions.Count == 0)
            {
                return Result.Success;
            }

            var identities = await this.DataVersionRepository.CreateIdentitiesAsync(transaction, pending.ProjectId, [.. versions.Select(version => version.Payload)],
                cancellationToken);

            if (identities.IsError)
            {
                return identities.Errors;
            }

            return await this.HeadRepository.PutAsync(transaction, pending.BranchId, pending.ProjectId,
                [.. versions.Select(version => this.ReferenceCatalog.Describe(version.Payload, version.Id))], cancellationToken);
        }

        /// <summary>
        /// Reads a branch of a project.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the read takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The branch, or <see cref="ErrorType.NotFound"/> when the project has no such branch.</returns>
        private async Task<ErrorOr<Branch>> ReadBranchAsync(IDataStoreTransaction transaction, Guid projectId, Guid branchId, CancellationToken cancellationToken)
        {
            var branch = await this.BranchRepository.ReadByIdAsync(transaction, branchId, cancellationToken);

            return WithinProject(branch, record => record.OwningProject, branchId, projectId);
        }

        /// <summary>
        /// Reads a branch of a project, or its default branch.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the reads take part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch, or <c>null</c> for the default branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The branch, or the errors that prevented reading it.</returns>
        private async Task<ErrorOr<Branch>> ReadBranchOrDefaultAsync(IDataStoreTransaction transaction, Guid projectId, Guid? branchId, CancellationToken cancellationToken)
        {
            if (branchId.HasValue)
            {
                return await this.ReadReferencedBranchAsync(transaction, projectId, branchId.Value, cancellationToken);
            }

            var project = await this.ProjectRepository.ReadByIdAsync(transaction, projectId, cancellationToken);

            return project.IsError ? project.Errors : await this.ReadBranchAsync(transaction, projectId, project.Value.DefaultBranch, cancellationToken);
        }

        /// <summary>
        /// Reads a commit of a project.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the read takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The commit, or <see cref="ErrorType.NotFound"/> when the project has no such commit.</returns>
        private async Task<ErrorOr<Commit>> ReadCommitAsync(IDataStoreTransaction transaction, Guid projectId, Guid commitId, CancellationToken cancellationToken)
        {
            var commit = await this.CommitRepository.ReadByIdAsync(transaction, commitId, cancellationToken);

            return WithinProject(commit, record => record.OwningProject, commitId, projectId);
        }

        /// <summary>
        /// Reads commits that an operation takes as input references.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the reads take part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitIds">The identifiers of the commits.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The commits, or the errors of the first one that could not be read.</returns>
        private async Task<ErrorOr<List<Commit>>> ReadCommitsAsync(IDataStoreTransaction transaction, Guid projectId, IEnumerable<Guid> commitIds,
            CancellationToken cancellationToken)
        {
            List<Commit> commits = [];

            foreach (var commitId in commitIds)
            {
                var commit = await ReadReferencedCommitAsync(this.CommitRepository, transaction, projectId, commitId, cancellationToken);

                if (commit.IsError)
                {
                    return commit.Errors;
                }

                commits.Add(commit.Value);
            }

            return commits;
        }

        /// <summary>
        /// Reads the commits to merge, leaving out those the head already descends from.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the reads take part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branch">The <see cref="Branch"/> merged into, with its head.</param>
        /// <param name="commitIds">The identifiers of the commits to merge.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The identifiers of the commits still to merge, or the errors of the first one that could not be read.</returns>
        private async Task<ErrorOr<List<Guid>>> ReadCommitsToMergeAsync(IDataStoreTransaction transaction, Guid projectId, Branch branch, IEnumerable<Guid> commitIds,
            CancellationToken cancellationToken)
        {
            List<Guid> distinctIds = [.. commitIds.Distinct()];

            var commits = await this.ReadCommitsAsync(transaction, projectId, distinctIds, cancellationToken);

            if (commits.IsError)
            {
                return commits.Errors;
            }

            var ancestry = await this.CommitGraphRepository.ReadAncestryAsync(transaction, HeadOf(branch), cancellationToken);

            if (ancestry.IsError)
            {
                return ancestry.Errors;
            }

            var ancestorIds = ancestry.Value.Select(commit => commit.Id).ToHashSet();

            return await this.ExcludeAncestorsOfOthersAsync(transaction, [.. distinctIds.Where(commitId => !ancestorIds.Contains(commitId))], cancellationToken);
        }

        /// <summary>
        /// Reads the last version with a payload of each given data in the history of the head commit a change builds on.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="identityIds">The identifiers of the data identities.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions found, none when the branch has no commit, or the errors that prevented reading them.</returns>
        private Task<ErrorOr<IReadOnlyList<DataVersion>>> ReadLastLiveVersionsAsync(IDataStoreTransaction transaction, PendingChange pending,
            IReadOnlyCollection<Guid> identityIds, CancellationToken cancellationToken)
        {
            IReadOnlyList<DataVersion> none = [];

            return pending.PreviousHeadId is { } headId
                ? this.CommitGraphRepository.ReadLastLiveVersionsAsync(transaction, headId, identityIds, cancellationToken)
                : Task.FromResult(ErrorOrFactory.From(none));
        }

        /// <summary>
        /// Reads a branch that an operation takes as an input reference.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the read takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The branch, <see cref="ErrorType.NotFound"/> when it does not exist, or <see cref="ErrorType.Validation"/> when another project owns it.</returns>
        private async Task<ErrorOr<Branch>> ReadReferencedBranchAsync(IDataStoreTransaction transaction, Guid projectId, Guid branchId, CancellationToken cancellationToken)
        {
            var branch = await this.BranchRepository.ReadByIdAsync(transaction, branchId, cancellationToken);

            return ReferencedWithinProject(branch, record => record.OwningProject, branchId, projectId);
        }

        /// <summary>
        /// Reads the state of the project at a set of commits, as the data versions in effect keyed by data identity.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the reads take part in.</param>
        /// <param name="commitIds">The identifiers of the commits, the first of which wins when two disagree.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The state, or the errors that prevented reading it.</returns>
        private async Task<ErrorOr<Dictionary<Guid, DataVersion>>> ReadStateAsync(IDataStoreTransaction transaction, IEnumerable<Guid> commitIds,
            CancellationToken cancellationToken)
        {
            var state = new Dictionary<Guid, DataVersion>();

            foreach (var commitId in commitIds)
            {
                var versionedData = await this.CommitGraphRepository.ReadVersionedDataAsync(transaction, commitId, cancellationToken);

                if (versionedData.IsError)
                {
                    return versionedData.Errors;
                }

                foreach (var version in versionedData.Value.Where(version => version.Identity != null))
                {
                    state.TryAdd(version.Identity.Id, version);
                }
            }

            return state;
        }

        /// <summary>
        /// Reads a tag of a project.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the read takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="tagId">The identifier of the tag.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The tag, or <see cref="ErrorType.NotFound"/> when the project has no such tag.</returns>
        private async Task<ErrorOr<Tag>> ReadTagAsync(IDataStoreTransaction transaction, Guid projectId, Guid tagId, CancellationToken cancellationToken)
        {
            var tag = await this.TagRepository.ReadByIdAsync(transaction, tagId, cancellationToken);

            return WithinProject(tag, record => record.OwningProject, tagId, projectId);
        }

        /// <summary>
        /// Rewrites the owned data of every owner a change touches, without the data the change deletes or moves out and with the data it creates, restores
        /// or moves in, keeping the order the client gave when the owner is in the request.
        /// </summary>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions of the owners the change did not version yet, or the errors of the reads.</returns>
        /// <remarks>
        /// A list is never written as the client sent it, so that a stale list neither brings back data deleted since nor drops data created since; data
        /// a requested owner lists under another owner arrives here as a move, made by <see cref="Effects.OwnershipCoherenceEffect"/>.
        /// </remarks>
        private static async Task<ErrorOr<List<DataVersion>>> ReconcileOwnershipAsync(PendingChange pending, CancellationToken cancellationToken)
        {
            var changedRead = await pending.PreviousState.ReadAsync([.. pending.ByIdentity.Keys], cancellationToken);

            if (changedRead.IsError)
            {
                return changedRead.Errors;
            }

            var moves = pending.Versions
                .SelectMany(version => Ownership.All.Select(ownership => (Id: version.Identity.Id, Ownership: ownership,
                    Before: OwnerIn(pending.PreviousState.Find(version.Identity.Id)?.Payload, ownership), After: OwnerIn(version.Payload, ownership))))
                .Where(move => move.Before != move.After)
                .ToList();

            var departures = moves.Where(move => move.Before.HasValue).ToLookup(move => (OwnerId: move.Before.Value, move.Ownership), move => move.Id);
            var arrivals = moves.Where(move => move.After.HasValue).ToLookup(move => (OwnerId: move.After.Value, move.Ownership), move => move.Id);

            List<(Guid OwnerId, Ownership Ownership)> owners =
            [
                .. departures.Select(group => group.Key)
                    .Concat(arrivals.Select(group => group.Key))
                    .Concat(pending.Versions.Select(version => (Id: version.Identity.Id, Element: version.Payload as IElement))
                        .Where(owner => owner.Element != null)
                        .SelectMany(owner => Ownership.All.Where(ownership => ownership.GetOwned(owner.Element) != null).Select(ownership => (OwnerId: owner.Id, ownership))))
                    .Distinct()
                    .Where(owner => !pending.DeletedIds.Contains(owner.OwnerId))
            ];

            var ownersRead = await pending.PreviousState.ReadAsync([.. owners.Select(owner => owner.OwnerId)], cancellationToken);

            if (ownersRead.IsError)
            {
                return ownersRead.Errors;
            }

            List<DataVersion> added = [];

            foreach (var (ownerId, ownership) in owners)
            {
                var changed = pending.ByIdentity.GetValueOrDefault(ownerId);
                var previous = pending.PreviousState.Find(ownerId);
                var payload = changed == null ? previous?.Payload : changed.Payload;

                if (!TryGetOwnedData(payload, ownership, out var owned))
                {
                    continue;
                }

                var key = (ownerId, ownership);
                var departed = departures[key].ToHashSet();
                var requested = changed?.Payload != null && pending.RequestedIds.Contains(ownerId);

                var reconciled = ReconcileOwnedData(TryGetOwnedData(previous?.Payload, ownership, out var headList) ? headList : [], requested ? owned : null, [.. arrivals[key]],
                    ownedId => !pending.DeletedIds.Contains(ownedId) && !departed.Contains(ownedId));

                if (owned.SequenceEqual(reconciled))
                {
                    continue;
                }

                var rewritten = (IData)((IElement)payload).Clone();
                var rewrittenList = ownership.GetOwned((IElement)rewritten);
                rewrittenList.Clear();
                rewrittenList.AddRange(reconciled);

                if (changed != null)
                {
                    changed.Payload = rewritten;
                }
                else
                {
                    var version = new DataVersion { Id = NewVersionId(), Identity = new DataIdentity { Id = ownerId }, Payload = rewritten };
                    pending.Add([version]);
                    pending.CascadedIds.Add(ownerId);
                    added.Add(version);
                }
            }

            return added;
        }

        /// <summary>
        /// Rewinds the head graph staged for a new branch from the head of its source to the head commit of the new branch.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="branch">The new <see cref="Branch"/>.</param>
        /// <param name="sourceId">The identifier of the branch the head graph was copied from.</param>
        /// <param name="sourceHeadId">The head commit of the source in the copied snapshot.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// <c>true</c> once rewound, <c>false</c> with the stage emptied when the head commit of the new branch is not an ancestor of the source's, or the
        /// errors that prevented the rewind.
        /// </returns>
        private async Task<ErrorOr<bool>> RewindStagedHeadAsync(IDataStoreTransaction transaction, Guid projectId, Branch branch, Guid sourceId, Guid sourceHeadId,
            CancellationToken cancellationToken)
        {
            var changed = await this.CommitGraphRepository.ReadIdentitiesChangedSinceAsync(transaction, HeadOf(branch), sourceHeadId, cancellationToken);

            if (changed.IsError && changed.FirstError.Code == "commit.notAncestor")
            {
                var reset = await this.HeadRepository.ResetStagedHeadAsync(transaction, branch.Id, cancellationToken);

                if (reset.IsError)
                {
                    return reset.Errors;
                }

                return false;
            }

            if (changed.IsError)
            {
                return changed.Errors;
            }

            var atHead = await this.CommitGraphRepository.ReadVersionsByIdsInHistoryAsync(transaction, HeadOf(branch), changed.Value, cancellationToken);

            if (atHead.IsError)
            {
                return atHead.Errors;
            }

            var rewound = await this.HeadRepository.RewindStagedHeadAsync(transaction, branch.Id, projectId, changed.Value,
                [.. atHead.Value.Select(version => this.ReferenceCatalog.Describe(version.Payload, version.Id))], cancellationToken);

            if (rewound.IsError)
            {
                return rewound.Errors;
            }

            if (this.Logger.IsEnabled(LogLevel.Debug))
            {
                this.Logger.LogDebug("Copied the head graph of branch {SourceId} at commit {SourceHeadId} for branch {BranchId} and rewound {ChangedCount} data "
                                     + "to commit {CommitId}", sourceId, sourceHeadId, branch.Id, changed.Value.Count, branch.Head);
            }

            return true;
        }

        /// <summary>
        /// Restores the data that written data depends on and the head graph of the branch no longer holds, from its last version on the branch, until
        /// nothing is missing.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="writtenIds">The identifiers of the written data.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The restoring versions, <see cref="DependentUpdatedError.Code"/> when a deletion of the change removed missing
        /// data, <c>change.dependency.missing</c> when the branch never held it, or the errors of the store.
        /// </returns>
        /// <exception cref="InvalidOperationException">The restoration does not converge.</exception>
        /// <remarks>
        /// A change lands on the head of its branch whatever state its client saw, so data deleted since is restored rather than the change refused.
        /// </remarks>
        private async Task<ErrorOr<List<DataVersion>>> SettleAsync(IDataStoreTransaction transaction, PendingChange pending, IReadOnlyCollection<Guid> writtenIds,
            CancellationToken cancellationToken)
        {
            List<DataVersion> restored = [];
            var dependentIds = writtenIds;
            var round = 0;

            while (dependentIds.Count > 0)
            {
                if (round++ == this.Options.MaxSettleRounds)
                {
                    throw new InvalidOperationException(
                        $"Restoring what the change on branch {pending.BranchId} depends on did not settle in {this.Options.MaxSettleRounds} rounds.");
                }

                var unsettled = await this.HeadRepository.ReadUnsettledAsync(transaction, pending.BranchId, pending.ProjectId, dependentIds, cancellationToken);

                if (unsettled.IsError)
                {
                    return unsettled.Errors;
                }

                if (unsettled.Value.Count == 0)
                {
                    break;
                }

                List<Error> foreign =
                [
                    .. unsettled.Value.Where(dependency => dependency.Kind == UnsettledKind.ForeignOwner)
                        .Select(dependency => Error.Validation(OwnershipError.ForeignCode,
                            $"{dependency.IdentityId} names {dependency.MissingId} as its owner, which is data of another project: a project owns only its own data."))
                ];

                if (foreign.Count > 0)
                {
                    return foreign;
                }

                List<UnsettledDependency> deleted = [.. unsettled.Value.Where(dependency => pending.DeletedIds.Contains(dependency.MissingId))];

                if (deleted.Count > 0)
                {
                    var causes = await this.CausingDeletionsAsync(pending, deleted.Select(dependency => dependency.MissingId), cancellationToken);

                    return causes.IsError ? causes.Errors : DependentUpdated([.. deleted.Select(dependency => dependency.IdentityId).Distinct()], causes.Value);
                }

                List<Guid> missingIds = [.. unsettled.Value.Select(dependency => dependency.MissingId).Distinct()];

                var found = await this.ReadLastLiveVersionsAsync(transaction, pending, missingIds, cancellationToken);

                if (found.IsError)
                {
                    return found.Errors;
                }

                var foundIds = found.Value.Select(version => version.Identity.Id).ToHashSet();
                List<UnsettledDependency> unknown = [.. unsettled.Value.Where(dependency => !foundIds.Contains(dependency.MissingId))];

                if (unknown.Count > 0)
                {
                    return Error.Validation("change.dependency.missing",
                        $"The change makes {string.Join(", ", unknown.Select(dependency => dependency.IdentityId).Distinct())} depend on "
                        + $"{string.Join(", ", unknown.Select(dependency => dependency.MissingId).Distinct())}, which branch {pending.BranchId} never held.");
                }

                List<DataVersion> restoring =
                [
                    .. found.Value.Select(version => new DataVersion { Id = NewVersionId(), Identity = new DataIdentity { Id = version.Identity.Id }, Payload = version.Payload })
                ];

                var written = await this.PutToHeadAsync(transaction, pending, restoring, cancellationToken);

                if (written.IsError)
                {
                    return written.Errors;
                }

                pending.Add(restoring);
                pending.RestoredIds.UnionWith(foundIds);
                restored.AddRange(restoring);
                dependentIds = foundIds;
            }

            return restored;
        }

        /// <summary>
        /// Verifies that every requested deletion of data absent from the previous commits names data the branch held earlier.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>.</param>
        /// <param name="requested">The resolved versions of the request.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or <c>change.identity.unknown</c> naming data the branch never held.</returns>
        /// <remarks>
        /// A deletion of data a concurrent commit deleted first is a stale request, not an error, and leaves nothing to record (§7.1.2).
        /// </remarks>
        private async Task<ErrorOr<Success>> VerifyDeletionsKnownAsync(IDataStoreTransaction transaction, PendingChange pending, IReadOnlyList<DataVersion> requested,
            CancellationToken cancellationToken)
        {
            List<Guid> absentIds =
            [
                .. requested.Where(version => version.Payload == null && !pending.PreviousState.Contains(version.Identity.Id)).Select(version => version.Identity.Id)
            ];

            if (absentIds.Count == 0)
            {
                return Result.Success;
            }

            var held = await this.ReadLastLiveVersionsAsync(transaction, pending, absentIds, cancellationToken);

            if (held.IsError)
            {
                return held.Errors;
            }

            var heldIds = held.Value.Select(version => version.Identity.Id).ToHashSet();
            List<Guid> unknownIds = [.. absentIds.Where(identityId => !heldIds.Contains(identityId))];

            return unknownIds.Count == 0
                ? Result.Success
                : Error.Validation("change.identity.unknown", $"The data {string.Join(", ", unknownIds)} does not exist at the previous commits, so it cannot be deleted.");
        }

        /// <summary>
        /// Verifies that no data whose owner a change sets or changes owns itself, directly or through its owners.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="pending">The <see cref="PendingChange"/>, applied to the head graph of its branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, an <see cref="OwnershipError.CycleCode"/> error per cycle naming its data, or the errors of the reads.</returns>
        /// <remarks>
        /// KerML §10.1: a project is a set of root namespaces with all the elements in their ownership trees. A new cycle runs through moved data, so only
        /// the ownership above moved data is walked.
        /// </remarks>
        private async Task<ErrorOr<Success>> VerifyOwnershipAcyclicAsync(IDataStoreTransaction transaction, PendingChange pending, CancellationToken cancellationToken)
        {
            var read = await pending.PreviousState.ReadAsync([.. pending.ByIdentity.Keys], cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            List<Guid> movedIds =
            [
                .. pending.Versions.Where(version => version.Payload is IElement element
                                                     && Ownership.ChangesOwner(pending.PreviousState.Find(version.Identity.Id)?.Payload as IElement, element))
                    .Select(version => version.Identity.Id)
            ];

            if (movedIds.Count == 0)
            {
                return Result.Success;
            }

            var cycles = await this.HeadRepository.ReadOwnershipCyclesAsync(transaction, pending.BranchId, movedIds, cancellationToken);

            if (cycles.IsError)
            {
                return cycles.Errors;
            }

            List<Error> errors =
            [
                .. cycles.Value.Select(cycle => Error.Validation(OwnershipError.CycleCode,
                    $"The change makes {cycle.IdentityId} own itself: its owners up from it are {string.Join(", ", cycle.Owners)}."))
            ];

            return errors.Count == 0 ? Result.Success : errors;
        }

        /// <summary>
        /// Writes the data versions of a commit, the store creating the identities it does not hold yet.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the writes take part in.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="versions">The versions that are written.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented writing.</returns>
        private Task<ErrorOr<Success>> WriteVersionsAsync(IDataStoreTransaction transaction, Guid commitId, IReadOnlyList<DataVersion> versions,
            CancellationToken cancellationToken)
        {
            foreach (var version in versions)
            {
                version.Commit = commitId;
            }

            return this.DataVersionRepository.CreateChangeAsync(transaction, versions, cancellationToken);
        }

        /// <summary>
        /// The number of versions a change records, by origin.
        /// </summary>
        /// <param name="VersionCount">The number of versions.</param>
        /// <param name="RestoredCount">The number of data restored because the change depends on them.</param>
        /// <param name="CascadedDeletionCount">The number of deletions the cascade added.</param>
        /// <param name="CascadedUpdateCount">The number of versions the cascade added to remove references to deleted data.</param>
        private sealed record ChangeCounts(int VersionCount, int RestoredCount, int CascadedDeletionCount, int CascadedUpdateCount);

        /// <summary>
        /// The commit a change ends on and the counts of what it records.
        /// </summary>
        /// <param name="Commit">The created <see cref="SysML2.NET.PIM.DTO.Commit"/>, or the head commit when nothing was recorded.</param>
        /// <param name="Counts">The <see cref="ChangeCounts"/>.</param>
        /// <param name="IsRecorded">Whether a commit was created; a change whose every version is already settled by the head creates none.</param>
        private sealed record CommittedChange(Commit Commit, ChangeCounts Counts, bool IsRecorded);

        /// <summary>
        /// The changes a merge brings in and the data identities it cannot merge.
        /// </summary>
        private sealed class MergePlan
        {
            /// <summary>
            /// Gets the versions the merge commit carries, without identifier, commit or resolution.
            /// </summary>
            public List<DataVersion> Changes { get; } = [];

            /// <summary>
            /// Gets the identifiers of the data identities that were changed differently on two sides of the merge.
            /// </summary>
            public List<Guid> Conflicts { get; } = [];

            /// <summary>
            /// Plans the merge of one data identity from its versions at the merge base, at the head and at each merged commit.
            /// </summary>
            /// <param name="identityId">The identifier of the data identity.</param>
            /// <param name="baseVersion">The version at the merge base, or <c>null</c> when absent.</param>
            /// <param name="ours">The version at the head, or <c>null</c> when absent.</param>
            /// <param name="theirs">The version at each merged commit, <c>null</c> where absent.</param>
            /// <remarks>
            /// The merge commit lists every identity on which a parent differs from the merged state, so that it carries all it brings in
            /// and settles what the parents disagree on (§7.1.2), and a merge that brings nothing has no change.
            /// </remarks>
            public void Include(Guid identityId, DataVersion baseVersion, DataVersion ours, IReadOnlyList<DataVersion> theirs)
            {
                var baseVersionId = baseVersion?.Id;
                List<DataVersion> incoming = [.. theirs.Where(version => version?.Id != baseVersionId).DistinctBy(version => version?.Id)];

                if (incoming.Count > 1 || (incoming.Count == 1 && incoming[0]?.Id != ours?.Id && ours?.Id != baseVersionId))
                {
                    this.Conflicts.Add(identityId);

                    return;
                }

                var merged = incoming.Count == 1 ? incoming[0] : ours;

                if (!theirs.Prepend(ours).Any(parent => parent?.Id != merged?.Id))
                {
                    return;
                }

                this.Changes.Add(new DataVersion
                {
                    Identity = merged?.Identity ?? theirs.Prepend(ours).First(parent => parent != null).Identity,
                    Payload = merged?.Payload
                });
            }
        }

        /// <summary>
        /// A change being applied to the head graph of its branch.
        /// </summary>
        private sealed class PendingChange
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="PendingChange"/> class.
            /// </summary>
            /// <param name="projectId">The identifier of the project.</param>
            /// <param name="branch">The <see cref="Branch"/>, with the head the change builds on, if the project has a commit.</param>
            /// <param name="previousState">The <see cref="IPreviousState"/> of the change.</param>
            public PendingChange(Guid projectId, Branch branch, IPreviousState previousState)
            {
                this.ProjectId = projectId;
                this.BranchId = branch.Id;
                this.PreviousHeadId = branch.Head;
                this.PreviousState = previousState;
            }

            /// <summary>
            /// Gets the identifier of the branch.
            /// </summary>
            public Guid BranchId { get; }

            /// <summary>
            /// Gets the versions of the change, by data identity.
            /// </summary>
            public Dictionary<Guid, DataVersion> ByIdentity { get; } = [];

            /// <summary>
            /// Gets the identifiers of the data whose version the cascade added.
            /// </summary>
            public HashSet<Guid> CascadedIds { get; } = [];

            /// <summary>
            /// Gets the identifiers of the data the change deletes, requested or cascaded.
            /// </summary>
            public HashSet<Guid> DeletedIds { get; } = [];

            /// <summary>
            /// Gets the identifier of the head commit the change builds on, or <c>null</c> when the project has no commit.
            /// </summary>
            public Guid? PreviousHeadId { get; }

            /// <summary>
            /// Gets the state at the previous commits, by data identity.
            /// </summary>
            public IPreviousState PreviousState { get; }

            /// <summary>
            /// Gets the identifier of the project.
            /// </summary>
            public Guid ProjectId { get; }

            /// <summary>
            /// Gets the identifiers of the data whose deletion was requested, by the client or by an effect.
            /// </summary>
            public HashSet<Guid> RequestedDeletionIds { get; } = [];

            /// <summary>
            /// Gets the identifiers of the data restored because the change depends on them.
            /// </summary>
            public HashSet<Guid> RestoredIds { get; } = [];

            /// <summary>
            /// Gets the identifiers of the data the client's request creates or updates.
            /// </summary>
            public HashSet<Guid> RequestedIds { get; } = [];

            /// <summary>
            /// Gets the versions of the change, in the order they were added.
            /// </summary>
            public List<DataVersion> Versions { get; } = [];

            /// <summary>
            /// Adds versions to the change.
            /// </summary>
            /// <param name="versions">The versions, of data the change does not version yet.</param>
            public void Add(IEnumerable<DataVersion> versions)
            {
                foreach (var version in versions)
                {
                    this.Versions.Add(version);
                    this.ByIdentity.Add(version.Identity.Id, version);
                }
            }

            /// <summary>
            /// Counts the versions of the change by origin.
            /// </summary>
            /// <returns>The <see cref="ChangeCounts"/>.</returns>
            public ChangeCounts Count()
            {
                List<DataVersion> cascaded = [.. this.Versions.Where(version => this.CascadedIds.Contains(version.Identity.Id))];

                return new ChangeCounts(this.Versions.Count, this.RestoredIds.Count, cascaded.Count(version => version.Payload == null),
                    cascaded.Count(version => version.Payload != null));
            }
        }
    }
}
