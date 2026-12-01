// ------------------------------------------------------------------------------------------------
//  <copyright file="TagRepository.cs" company="Starion Group S.A.">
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
    /// Implements the <see cref="ITagRepository"/> over the <c>tag</c> table.
    /// </summary>
    public sealed class TagRepository : CommitReferenceRepositoryBase<Tag>, ITagRepository
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TagRepository"/> class.
        /// </summary>
        public TagRepository() : base("tag", "tagged_commit_id")
        {
        }

        /// <summary>
        /// Gets no statement, a tag holding nothing besides its row.
        /// </summary>
        protected override string DeleteRelatedSql => string.Empty;

        /// <summary>
        /// Refuses to update a tag.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The tag.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: Systems Modeling API and Services 1.0 §7.1.2 makes a tag immutable.</exception>
        public override Task<ErrorOr<Tag>> UpdateAsync(IDataStoreTransaction transaction, Tag record, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Systems Modeling API and Services 1.0 §7.1.2 makes a tag immutable: delete it and create another.");
    }
}
