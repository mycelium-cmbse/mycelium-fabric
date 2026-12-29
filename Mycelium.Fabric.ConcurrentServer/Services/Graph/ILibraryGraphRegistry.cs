// ------------------------------------------------------------------------------------------------
//  <copyright file="ILibraryGraphRegistry.cs" company="Starion Group S.A.">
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

    /// <summary>
    /// Holds the <see cref="LibraryGraph"/>s of the standard library commits for the lifetime of the server, since such a commit never changes.
    /// </summary>
    public interface ILibraryGraphRegistry
    {
        /// <summary>
        /// Gets the graph of a standard library commit, layered on those of the libraries it uses.
        /// </summary>
        /// <param name="commitId">The identifier of the library commit.</param>
        /// <param name="graph">The graph, <c>null</c> when it is not registered.</param>
        /// <returns><c>true</c> when the graph is registered.</returns>
        bool TryGet(Guid commitId, out LibraryGraph graph);

        /// <summary>
        /// Registers the graph of a standard library commit, unless one is registered already.
        /// </summary>
        /// <param name="commitId">The identifier of the library commit.</param>
        /// <param name="graph">The graph.</param>
        /// <returns>The registered graph.</returns>
        LibraryGraph Register(Guid commitId, LibraryGraph graph);

        /// <summary>
        /// Gets the graph of a standard library commit, running a warm-up that registers it when it is not registered yet, one warm-up at a time.
        /// </summary>
        /// <param name="commitId">The identifier of the library commit.</param>
        /// <param name="warmUp">The warm-up that assembles the graph, run only when no other warm-up has registered it in the meantime.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The registered graph, or the errors of the warm-up, after which a later call tries again.</returns>
        Task<ErrorOr<LibraryGraph>> GetOrWarmUpAsync(Guid commitId, Func<CancellationToken, Task<ErrorOr<LibraryGraph>>> warmUp, CancellationToken cancellationToken);
    }
}
