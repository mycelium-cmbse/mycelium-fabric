// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectUsageRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Repositories
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the <see cref="IProjectUsageRepository"/> over the <see cref="ICommitRepository"/>, whose reads are not confined to a project.
    /// </summary>
    public sealed class ProjectUsageRepository : IProjectUsageRepository
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ProjectUsageRepository"/> class.
        /// </summary>
        /// <param name="commitRepository">The <see cref="ICommitRepository"/> of the commits.</param>
        /// <exception cref="ArgumentNullException"><paramref name="commitRepository"/> is <c>null</c>.</exception>
        public ProjectUsageRepository(ICommitRepository commitRepository)
        {
            this.CommitRepository = commitRepository ?? throw new ArgumentNullException(nameof(commitRepository));
        }

        /// <summary>
        /// Gets the <see cref="ICommitRepository"/> of the commits.
        /// </summary>
        private ICommitRepository CommitRepository { get; }

        /// <summary>
        /// Reads a commit of any project, as the commit a project usage is about to use.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The commit, <see cref="ErrorType.NotFound"/> when it does not exist, or the errors the store raised.</returns>
        public Task<ErrorOr<Commit>> ReadUsedCommitAsync(IDataStoreTransaction transaction, Guid commitId, CancellationToken cancellationToken) =>
            this.CommitRepository.ReadByIdAsync(transaction, commitId, cancellationToken);
    }
}
