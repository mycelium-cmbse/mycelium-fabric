// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphMemoryCache.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;

    using Microsoft.Extensions.Caching.Memory;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// The size-limited <see cref="MemoryCache"/> of the element graphs, each entry sized by its number of POCOs.
    /// </summary>
    public sealed class ElementGraphMemoryCache : MemoryCache, IElementGraphMemoryCache
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ElementGraphMemoryCache"/> class.
        /// </summary>
        /// <param name="options">The <see cref="ElementGraphOptions"/> that give the size limit and the compaction percentage.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
        public ElementGraphMemoryCache(IOptions<ElementGraphOptions> options)
            : base(CreateOptions(options))
        {
        }

        /// <summary>
        /// Creates the <see cref="MemoryCacheOptions"/> of the cache.
        /// </summary>
        /// <param name="options">The <see cref="ElementGraphOptions"/>.</param>
        /// <returns>The <see cref="MemoryCacheOptions"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
        private static MemoryCacheOptions CreateOptions(IOptions<ElementGraphOptions> options)
        {
            ArgumentNullException.ThrowIfNull(options);

            return new MemoryCacheOptions { SizeLimit = options.Value.SizeLimit, CompactionPercentage = options.Value.CompactionPercentage };
        }
    }
}
