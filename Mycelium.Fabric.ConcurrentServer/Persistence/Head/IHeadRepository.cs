// ------------------------------------------------------------------------------------------------
//  <copyright file="IHeadRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Head
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    /// <summary>
    /// The head graph of each branch: the elements in effect at its head, their composite owners and their references, from which the store
    /// cascades a deletion and records what the cascade touched.
    /// </summary>
    public interface IHeadRepository : IBaseRepository
    {
        /// <summary>
        /// Opens a change on a branch, waiting for any other change on it to commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The identifier of the head commit the change builds on, <c>null</c> when the branch has no commit yet, or <see cref="ErrorType.NotFound"/> when the
        /// branch does not exist.
        /// </returns>
        Task<ErrorOr<Guid?>> BeginChangeAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken);

        /// <summary>
        /// Creates or replaces elements in the head graph of a branch, with their references to data of the project.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="projectId">The identifier of the project, whose data identities are the only reference targets kept.</param>
        /// <param name="elements">The elements, whose data identities exist.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented the write.</returns>
        Task<ErrorOr<Success>> PutAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId, IReadOnlyList<HeadElement> elements,
            CancellationToken cancellationToken);

        /// <summary>
        /// Deletes an element from the head graph of a branch, the store cascading the deletion.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="identityId">The identifier of the data identity.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns><c>true</c> when the element was deleted, <c>false</c> when the head graph no longer held it.</returns>
        Task<ErrorOr<bool>> DeleteAsync(IDataStoreTransaction transaction, Guid branchId, Guid identityId, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the dependencies of written elements on data the head graph of a branch does not hold.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="projectId">The identifier of the project, an owner outside which is <see cref="UnsettledKind.ForeignOwner"/>.</param>
        /// <param name="writtenIds">The identifiers of the written elements.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The unsettled dependencies, or the errors that prevented reading them.</returns>
        Task<ErrorOr<IReadOnlyList<UnsettledDependency>>> ReadUnsettledAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId,
            IReadOnlyCollection<Guid> writtenIds, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the cycles of composite ownership in the head graph of a branch that pass through data whose owner a change set or changed.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="movedIds">The identifiers of the data whose owner the change set or changed.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="OwnershipCycle"/>s, one per cycle, or the errors that prevented reading them.</returns>
        Task<ErrorOr<IReadOnlyList<OwnershipCycle>>> ReadOwnershipCyclesAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyCollection<Guid> movedIds,
            CancellationToken cancellationToken);

        /// <summary>
        /// Reads the data the cascade touched in the head graph of a branch since the change was opened.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The touched data, or the errors that prevented reading it.</returns>
        Task<ErrorOr<IReadOnlyList<HeadChange>>> ReadChangesAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes from the head graph of a branch what the cascade of the change left incoherent, until nothing is left: the features whose chain lost a
        /// feature, the connectors and associations whose end lost what defined it, and those that inherited the ends of a deleted one.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the change takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="requestedDeletionIds">The identifiers of the data whose deletion the change requested, which the clean-up never repairs.</param>
        /// <param name="kinds">The <see cref="CascadeCleanupKinds"/> that tell the metaclasses apart.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="CascadeCleanup"/> counting what was deleted, or the errors that prevented the clean-up.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="requestedDeletionIds"/> or <paramref name="kinds"/> is <c>null</c>.</exception>
        /// <remarks>
        /// Systems Modeling API and Services 1.0 §7.2.3: the deletion of an element deletes its incoming relationships, those through the derived
        /// <c>Connector::relatedFeature</c> and <c>Association::relatedType</c> included. The clean-up repairs only what the cascade broke, never what the
        /// client did, so an end re-pointed within one change survives.
        /// </remarks>
        Task<ErrorOr<CascadeCleanup>> CleanUpCascadeAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyCollection<Guid> requestedDeletionIds,
            CascadeCleanupKinds kinds, CancellationToken cancellationToken);

        /// <summary>
        /// Points elements of the head graph of a branch at the versions a commit wrote, then checks the deferred constraints of the head graph.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="versionByIdentity">The identifier of the written version, by data identity.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of a constraint the head graph breaks.</returns>
        /// <remarks>
        /// The last change of a commit to the head graph: the deferred constraints are immediate for the rest of the transaction.
        /// </remarks>
        Task<ErrorOr<Success>> SetVersionsAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyDictionary<Guid, Guid> versionByIdentity,
            CancellationToken cancellationToken);

        /// <summary>
        /// Creates the head graph of a branch, as a copy of the head graph of another branch or empty.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="fromBranchId">The identifier of the branch whose head graph is copied, or <c>null</c> for an empty head graph.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented creating it.</returns>
        Task<ErrorOr<Success>> CreateHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid? fromBranchId, CancellationToken cancellationToken);

        /// <summary>
        /// Stages the head graph of a new branch as standalone tables, copied in one snapshot from another branch's head graph, without locking it.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="fromBranchId">The identifier of the branch whose head graph is copied, or <c>null</c> for an empty stage.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The head commit of the source in the copied snapshot, <c>null</c> when nothing was copied because the source is missing, deleted or empty, or
        /// the errors of the store.
        /// </returns>
        Task<ErrorOr<Guid?>> StageHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid? fromBranchId, CancellationToken cancellationToken);

        /// <summary>
        /// Rewinds a staged head graph to the state at an older commit, for the data versioned since that commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="projectId">The identifier of the project, whose data identities are the only reference targets kept.</param>
        /// <param name="changedIds">The identifiers of the data versioned since the older commit.</param>
        /// <param name="restored">The data among them the older commit held, as it held them.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of the store.</returns>
        Task<ErrorOr<Success>> RewindStagedHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId, IReadOnlyCollection<Guid> changedIds,
            IReadOnlyList<HeadElement> restored, CancellationToken cancellationToken);

        /// <summary>
        /// Builds the keys, indexes and capture triggers of a staged head graph and attaches it.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of a constraint the staged rows break.</returns>
        Task<ErrorOr<Success>> AttachHeadAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken);

        /// <summary>
        /// Fills an empty head graph with the elements in effect at a commit, without their references.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the branch.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The number of elements loaded, or the errors that prevented loading them.</returns>
        Task<ErrorOr<long>> LoadHeadAsync(IDataStoreTransaction transaction, Guid branchId, Guid projectId, Guid commitId, CancellationToken cancellationToken);

        /// <summary>
        /// Empties a staged head graph before it is attached, when the branch is built rather than copied.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="branchId">The identifier of the new branch.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of the store, which refuses an attached head graph.</returns>
        /// <remarks>
        /// An attached head graph is never emptied in a request: readers that cannot prune partitions hold every one of them, so a TRUNCATE would queue
        /// behind them and every later read behind it. A deleted branch keeps its head graph until the <c>HeadPartitionReclaimer</c> drops it.
        /// </remarks>
        Task<ErrorOr<Success>> ResetStagedHeadAsync(IDataStoreTransaction transaction, Guid branchId, CancellationToken cancellationToken);
    }
}
