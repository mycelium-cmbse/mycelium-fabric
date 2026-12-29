// ------------------------------------------------------------------------------------------------
//  <copyright file="IElementGraphMemoryCache.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using Microsoft.Extensions.Caching.Memory;

    /// <summary>
    /// The <see cref="IMemoryCache"/> that holds the cached <see cref="ElementGraph"/>s and <see cref="LibraryGraph"/>s.
    /// </summary>
    public interface IElementGraphMemoryCache : IMemoryCache
    {
        /// <summary>
        /// Removes the expired entries, then the given share of the remaining size, lowest priority and least recently used first.
        /// </summary>
        /// <param name="percentage">The share of the size to remove, between 0 and 1.</param>
        void Compact(double percentage);
    }
}
