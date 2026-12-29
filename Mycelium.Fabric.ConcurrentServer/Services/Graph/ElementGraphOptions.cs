// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphOptions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;

    /// <summary>
    /// The settings of the cache of the <see cref="ElementGraph"/>s and <see cref="LibraryGraph"/>s, read from the <see cref="SectionName"/> section of the
    /// configuration of the host.
    /// </summary>
    public class ElementGraphOptions
    {
        /// <summary>
        /// The name of the configuration section that holds these settings.
        /// </summary>
        public const string SectionName = "ElementGraph";

        /// <summary>
        /// Gets or sets how long a graph stays cached after it was assembled.
        /// </summary>
        public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(10);

        /// <summary>
        /// Gets or sets the number of POCOs the cached graphs may hold together.
        /// </summary>
        public long SizeLimit { get; set; } = 500_000;

        /// <summary>
        /// Gets or sets the share of the cache freed when a graph does not fit within the <see cref="SizeLimit"/>.
        /// </summary>
        public double CompactionPercentage { get; set; } = 0.3;

        /// <summary>
        /// Gets or sets the interval at which the expired graphs are released while the cache is not used.
        /// </summary>
        public TimeSpan CompactionInterval { get; set; } = TimeSpan.FromMinutes(1);
    }
}
