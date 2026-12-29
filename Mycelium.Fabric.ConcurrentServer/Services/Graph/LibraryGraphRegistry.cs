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
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.DependencyInjection;

    using ZiggyCreatures.Caching.Fusion;

    /// <summary>
    /// Holds the <see cref="LibraryGraph"/>s of the standard library commits for the lifetime of the server, since such a commit never changes.
    /// </summary>
    public sealed class LibraryGraphRegistry : ILibraryGraphRegistry
    {
        /// <summary>
        /// The name of the <see cref="IFusionCache"/> of the graphs, which has no size limit so that no graph is evicted.
        /// </summary>
        public const string CacheName = "LibraryGraph";

        /// <summary>
        /// Initializes a new instance of the <see cref="LibraryGraphRegistry"/> class.
        /// </summary>
        /// <param name="cache">The <see cref="IFusionCache"/> of the graphs.</param>
        /// <exception cref="ArgumentNullException"><paramref name="cache"/> is <c>null</c>.</exception>
        public LibraryGraphRegistry([FromKeyedServices(CacheName)] IFusionCache cache)
        {
            this.Cache = cache ?? throw new ArgumentNullException(nameof(cache));
        }

        /// <summary>
        /// Gets the <see cref="IFusionCache"/> of the graphs.
        /// </summary>
        private IFusionCache Cache { get; }

        /// <summary>
        /// Gets the graph of a standard library commit, running a warm-up that registers it when it is not registered yet, one warm-up at a time per commit.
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

            return await this.Cache.GetOrSetAsync<ErrorOr<LibraryGraph>>(commitId.ToString(), async (context, token) =>
            {
                var graph = await warmUp(token);
                context.Options.SetDurationInfinite().SetSkipMemoryCacheWrite(graph.IsError);

                return graph;
            }, token: cancellationToken);
        }

        /// <summary>
        /// Gets the graph of a standard library commit, layered on those of the libraries it uses.
        /// </summary>
        /// <param name="commitId">The identifier of the library commit.</param>
        /// <param name="graph">The graph, <c>null</c> when it is not registered.</param>
        /// <returns><c>true</c> when the graph is registered.</returns>
        public bool TryGet(Guid commitId, out LibraryGraph graph)
        {
            var registered = this.Cache.TryGet<ErrorOr<LibraryGraph>>(commitId.ToString());
            graph = registered.HasValue ? registered.Value.Value : null;

            return registered.HasValue;
        }
    }
}
