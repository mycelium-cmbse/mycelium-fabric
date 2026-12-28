// ------------------------------------------------------------------------------------------------
//  <copyright file="IElementGraphService.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    /// <summary>
    /// Gives the <see cref="ElementGraph"/> of a commit of the project of the request, from which the derived properties of the returned elements are computed.
    /// </summary>
    public interface IElementGraphService : IBaseService
    {
        /// <summary>
        /// Gets the graph of a commit of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented assembling it.</returns>
        Task<ErrorOr<ElementGraph>> GetElementGraphAsync(Guid projectId, Guid commitId, CancellationToken cancellationToken);
    }
}
