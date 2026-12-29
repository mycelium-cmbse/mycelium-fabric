// ------------------------------------------------------------------------------------------------
//  <copyright file="IElementGraphProvider.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    /// <summary>
    /// Provides the <see cref="ElementGraph"/> of a commit inside the transaction of the caller.
    /// </summary>
    public interface IElementGraphProvider
    {
        /// <summary>
        /// Gets the graph of a commit, assembling it when it is not cached yet.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project of the request.</param>
        /// <param name="commitId">The identifier of the commit, which the caller has verified to belong to the project of the request.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented reading or assembling it.</returns>
        Task<ErrorOr<ElementGraph>> GetAsync(IDataStoreTransaction transaction, Guid projectId, Guid commitId, CancellationToken cancellationToken);

        /// <summary>
        /// Assembles the graph of a standard library commit over those of the libraries it uses, and keeps it in the <see cref="ILibraryGraphRegistry"/>.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="libraryCommitId">The identifier of the library commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The registered graph, or the errors that prevented reading or assembling it.</returns>
        Task<ErrorOr<LibraryGraph>> WarmUpAsync(IDataStoreTransaction transaction, Guid libraryCommitId, CancellationToken cancellationToken);
    }
}
