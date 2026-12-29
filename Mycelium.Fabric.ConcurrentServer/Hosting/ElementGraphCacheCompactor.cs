// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphCacheCompactor.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Hosting
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.ConcurrentServer.Services.Graph;

    /// <summary>
    /// Releases the expired graphs of the <see cref="IElementGraphMemoryCache"/> at every interval, which the cache otherwise does only when it is used.
    /// </summary>
    public class ElementGraphCacheCompactor : BackgroundService
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ElementGraphCacheCompactor"/> class.
        /// </summary>
        /// <param name="cache">The <see cref="IElementGraphMemoryCache"/>.</param>
        /// <param name="options">The <see cref="ElementGraphOptions"/> that give the interval.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public ElementGraphCacheCompactor(IElementGraphMemoryCache cache, IOptions<ElementGraphOptions> options)
        {
            this.Cache = cache ?? throw new ArgumentNullException(nameof(cache));
            this.Interval = (options ?? throw new ArgumentNullException(nameof(options))).Value.CompactionInterval;
        }

        /// <summary>
        /// Gets the <see cref="IElementGraphMemoryCache"/>.
        /// </summary>
        private IElementGraphMemoryCache Cache { get; }

        /// <summary>
        /// Gets the interval between two passes, the first one included.
        /// </summary>
        private TimeSpan Interval { get; }

        /// <summary>
        /// Removes the expired graphs at every interval until the host stops.
        /// </summary>
        /// <param name="stoppingToken">The <see cref="CancellationToken"/> that signals the host stops.</param>
        /// <returns>A <see cref="Task"/> that completes when the host stops.</returns>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(this.Interval);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                this.Cache.Compact(0);
            }
        }
    }
}
