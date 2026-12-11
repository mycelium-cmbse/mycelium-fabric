// ------------------------------------------------------------------------------------------------
//  <copyright file="PreviousState.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.Core;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// The <see cref="IPreviousState"/> of a commit, read by identity at its previous commits, the first of which wins when two disagree.
    /// </summary>
    /// <remarks>
    /// Only the first read may go through the head graph, before the commit writes to it; every later read goes through the history, since the head
    /// graph then holds the change while its branch still names the previous head commit.
    /// </remarks>
    public sealed class PreviousState : IPreviousState
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="PreviousState"/> class.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> of the commit.</param>
        /// <param name="branchId">The identifier of the branch the commit has locked, whose head is the first previous commit.</param>
        /// <param name="commitIds">The identifiers of the previous commits, the head of the branch first.</param>
        /// <param name="commitGraphRepository">The <see cref="ICommitGraphRepository"/> that reads the versions.</param>
        /// <param name="projectUsages">The project usages in effect at the previous commits.</param>
        private PreviousState(IDataStoreTransaction transaction, Guid branchId, IReadOnlyList<Guid> commitIds, ICommitGraphRepository commitGraphRepository,
            IReadOnlyList<DataVersion> projectUsages)
        {
            this.Transaction = transaction;
            this.BranchId = branchId;
            this.CommitIds = commitIds;
            this.CommitGraphRepository = commitGraphRepository;
            this.ProjectUsages = projectUsages;
        }

        /// <summary>
        /// Gets the project usages in effect at the previous commits.
        /// </summary>
        public IReadOnlyList<DataVersion> ProjectUsages { get; }

        /// <summary>
        /// Gets the identifier of the branch the commit has locked, whose head is the first previous commit.
        /// </summary>
        private Guid BranchId { get; }

        /// <summary>
        /// Gets the identifiers of the previous commits, the head of the branch first.
        /// </summary>
        private IReadOnlyList<Guid> CommitIds { get; }

        /// <summary>
        /// Gets the <see cref="ICommitGraphRepository"/> that reads the versions.
        /// </summary>
        private ICommitGraphRepository CommitGraphRepository { get; }

        /// <summary>
        /// Gets the <see cref="IDataStoreTransaction"/> of the commit.
        /// </summary>
        private IDataStoreTransaction Transaction { get; }

        /// <summary>
        /// Gets the versions read so far, <c>null</c> for data not live at the previous commits, by data identity.
        /// </summary>
        private Dictionary<Guid, DataVersion> Versions { get; } = [];

        /// <summary>
        /// Reads the previous state of a commit that has not written to the head graph yet: the given data, through the head graph of the branch it
        /// locked, and the project usages.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> of the commit, which holds the lock on the branch.</param>
        /// <param name="branchId">The identifier of the branch the commit has locked, whose head is the first previous commit.</param>
        /// <param name="commitIds">The identifiers of the previous commits, the head of the branch first.</param>
        /// <param name="identityIds">The identifiers of the data identities the commit is known to need.</param>
        /// <param name="commitGraphRepository">The <see cref="ICommitGraphRepository"/> that reads the versions.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The <see cref="PreviousState"/>, or the errors that prevented reading it.</returns>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public static async Task<ErrorOr<PreviousState>> CreateAsync(IDataStoreTransaction transaction, Guid branchId, IReadOnlyList<Guid> commitIds,
            IReadOnlyCollection<Guid> identityIds, ICommitGraphRepository commitGraphRepository, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transaction);
            ArgumentNullException.ThrowIfNull(commitIds);
            ArgumentNullException.ThrowIfNull(identityIds);
            ArgumentNullException.ThrowIfNull(commitGraphRepository);

            var usages = new Dictionary<Guid, DataVersion>();

            for (var index = 0; index < commitIds.Count; index++)
            {
                var read = index == 0
                    ? await commitGraphRepository.ReadHeadVersionsOfKindsAsync(transaction, branchId, [ClassKind.ProjectUsage], cancellationToken)
                    : await commitGraphRepository.ReadVersionsOfKindsAsync(transaction, commitIds[index], [ClassKind.ProjectUsage], cancellationToken);

                if (read.IsError)
                {
                    return read.Errors;
                }

                foreach (var usage in read.Value)
                {
                    usages.TryAdd(usage.Identity.Id, usage);
                }
            }

            var state = new PreviousState(transaction, branchId, commitIds, commitGraphRepository, [.. usages.Values]);
            var loaded = await state.LoadAsync(identityIds, true, cancellationToken);

            return loaded.IsError ? loaded.Errors : state;
        }

        /// <summary>
        /// Gives whether data exists at the previous commits.
        /// </summary>
        /// <param name="identityId">The identifier of the data identity, read before.</param>
        /// <returns><c>true</c> when the data is live at the previous commits.</returns>
        /// <exception cref="InvalidOperationException">The data identity was not read.</exception>
        public bool Contains(Guid identityId) => this.Find(identityId) != null;

        /// <summary>
        /// Gives the version in effect at the previous commits of data read before.
        /// </summary>
        /// <param name="identityId">The identifier of the data identity, read before.</param>
        /// <returns>The <see cref="DataVersion"/>, or <c>null</c> when the data is not live at the previous commits.</returns>
        /// <exception cref="InvalidOperationException">The data identity was not read.</exception>
        public DataVersion Find(Guid identityId)
        {
            return this.Versions.TryGetValue(identityId, out var version)
                ? version
                : throw new InvalidOperationException($"The previous state of the data {identityId} is used before it is read.");
        }

        /// <summary>
        /// Reads the versions in effect at the previous commits of the given data that were not read yet, from the history of those commits.
        /// </summary>
        /// <param name="identityIds">The identifiers of the data identities.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented the read.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="identityIds"/> is <c>null</c>.</exception>
        public Task<ErrorOr<Success>> ReadAsync(IReadOnlyCollection<Guid> identityIds, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(identityIds);

            return this.LoadAsync(identityIds, false, cancellationToken);
        }

        /// <summary>
        /// Reads the versions of the given data not read yet, at each previous commit in turn.
        /// </summary>
        /// <param name="identityIds">The identifiers of the data identities.</param>
        /// <param name="throughHead">Whether the head commit is read through the head graph of the locked branch, which is only valid before the commit writes to it.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented the read.</returns>
        private async Task<ErrorOr<Success>> LoadAsync(IReadOnlyCollection<Guid> identityIds, bool throughHead, CancellationToken cancellationToken)
        {
            List<Guid> unread = [.. identityIds.Where(identityId => identityId != Guid.Empty && !this.Versions.ContainsKey(identityId)).Distinct()];

            for (var index = 0; index < this.CommitIds.Count && unread.Count > 0; index++)
            {
                var read = throughHead && index == 0
                    ? await this.CommitGraphRepository.ReadHeadVersionsByIdsAsync(this.Transaction, this.BranchId, unread, cancellationToken)
                    : await this.CommitGraphRepository.ReadVersionsByIdsInHistoryAsync(this.Transaction, this.CommitIds[index], unread, cancellationToken);

                if (read.IsError)
                {
                    return read.Errors;
                }

                foreach (var version in read.Value)
                {
                    this.Versions[version.Identity.Id] = version;
                }

                unread.RemoveAll(this.Versions.ContainsKey);
            }

            foreach (var identityId in unread)
            {
                this.Versions[identityId] = null;
            }

            return Result.Success;
        }
    }
}
