// ------------------------------------------------------------------------------------------------
//  <copyright file="BranchRepository.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using NpgsqlTypes;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the <see cref="IBranchRepository"/> over the <c>branch</c> table.
    /// </summary>
    public sealed class BranchRepository : CommitReferenceRepositoryBase<Branch>, IBranchRepository
    {
        /// <summary>
        /// The statement that updates a live branch.
        /// </summary>
        private const string UpdateSql = """
            UPDATE sysml2.branch
            SET name = @name, description = @description, head_commit_id = @head
            WHERE id = @record_id AND deleted IS NULL;
            """;

        /// <summary>
        /// Initializes a new instance of the <see cref="BranchRepository"/> class.
        /// </summary>
        public BranchRepository() : base("branch", "head_commit_id")
        {
        }

        /// <summary>
        /// Gets the statement that purges the head overlay of a live branch, a cache only a live branch is read through.
        /// </summary>
        protected override string DeleteRelatedSql => """
            DELETE FROM sysml2.branch_head AS head
            USING sysml2.branch AS branch
            WHERE branch.id = @record_id AND branch.deleted IS NULL AND head.project_id = branch.project_id AND head.branch_id = branch.id;
            """;

        /// <summary>
        /// Updates the name, the description and the head of a live branch.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The branch that is updated.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The updated branch, <see cref="ErrorType.NotFound"/> when no live branch has its identifier, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public override async Task<ErrorOr<Branch>> UpdateAsync(IDataStoreTransaction transaction, Branch record, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(record);

            var updated = await ExecuteOnExistingAsync(transaction, UpdateSql, record.Id,
            [
                CreateParameter("name", NpgsqlDbType.Text, record.Name),
                CreateParameter("description", NpgsqlDbType.Text, record.Description),
                CreateParameter("head", NpgsqlDbType.Uuid, record.Head)
            ], cancellationToken);

            return updated.IsError ? updated.Errors : record;
        }
    }
}
