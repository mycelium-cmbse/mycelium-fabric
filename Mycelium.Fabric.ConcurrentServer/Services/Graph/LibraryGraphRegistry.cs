// ------------------------------------------------------------------------------------------------
//  <copyright file="LibraryGraphRegistry.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;
    using System.Collections.Concurrent;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    /// <summary>
    /// Holds the <see cref="LibraryGraph"/>s of the standard library commits for the lifetime of the server, since such a commit never changes.
    /// </summary>
    public sealed class LibraryGraphRegistry : ILibraryGraphRegistry, IDisposable
    {
        /// <summary>
        /// Gets the registered graphs, by library commit.
        /// </summary>
        private ConcurrentDictionary<Guid, LibraryGraph> Graphs { get; } = new();

        /// <summary>
        /// Gets the lock that lets one warm-up run at a time.
        /// </summary>
        private SemaphoreSlim WarmUpLock { get; } = new(1, 1);

        /// <summary>
        /// Releases the lock of the warm-ups.
        /// </summary>
        public void Dispose() => this.WarmUpLock.Dispose();

        /// <summary>
        /// Gets the graph of a standard library commit, running a warm-up that registers it when it is not registered yet, one warm-up at a time.
        /// </summary>
        /// <param name="commitId">The identifier of the library commit.</param>
        /// <param name="warmUp">The warm-up that assembles the graph, run only when no other warm-up has registered it in the meantime.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The registered graph, or the errors of the warm-up, after which a later call tries again.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="warmUp"/> is <c>null</c>.</exception>
        public async Task<ErrorOr<LibraryGraph>> GetOrWarmUpAsync(Guid commitId, Func<CancellationToken, Task<ErrorOr<LibraryGraph>>> warmUp,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(warmUp);

            if (this.Graphs.TryGetValue(commitId, out var registered))
            {
                return registered;
            }

            await this.WarmUpLock.WaitAsync(cancellationToken);

            try
            {
                if (this.Graphs.TryGetValue(commitId, out registered))
                {
                    return registered;
                }

                var warmed = await warmUp(cancellationToken);

                return warmed.Then(graph => this.Register(commitId, graph));
            }
            finally
            {
                this.WarmUpLock.Release();
            }
        }

        /// <summary>
        /// Gets the graph of a standard library commit, layered on those of the libraries it uses.
        /// </summary>
        /// <param name="commitId">The identifier of the library commit.</param>
        /// <param name="graph">The graph, <c>null</c> when it is not registered.</param>
        /// <returns><c>true</c> when the graph is registered.</returns>
        public bool TryGet(Guid commitId, out LibraryGraph graph) => this.Graphs.TryGetValue(commitId, out graph);

        /// <summary>
        /// Registers the graph of a standard library commit, unless one is registered already.
        /// </summary>
        /// <param name="commitId">The identifier of the library commit.</param>
        /// <param name="graph">The graph.</param>
        /// <returns>The registered graph.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="graph"/> is <c>null</c>.</exception>
        public LibraryGraph Register(Guid commitId, LibraryGraph graph)
        {
            ArgumentNullException.ThrowIfNull(graph);

            return this.Graphs.GetOrAdd(commitId, graph);
        }
    }
}
