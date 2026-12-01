// ------------------------------------------------------------------------------------------------
//  <copyright file="IProjectRepository.cs" company="Starion Group S.A.">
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
    /// Extends the persistence contract of the <see cref="Project"/> records with the read that a change to a project starts from.
    /// </summary>
    public partial interface IProjectRepository
    {
        /// <summary>
        /// Reads a project and locks it until the transaction ends, so that concurrent changes to it apply one after the other.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The project, <see cref="ErrorType.NotFound"/> when no project has the identifier, or the errors the store raised.</returns>
        Task<ErrorOr<Project>> ReadForUpdateAsync(IDataStoreTransaction transaction, Guid projectId, CancellationToken cancellationToken);
    }
}
