// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadPartitionReclaimerOptions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Hosting
{
    using System;

    /// <summary>
    /// The settings of the <see cref="HeadPartitionReclaimer"/>, read from the <see cref="SectionName"/> section of the configuration of the host.
    /// </summary>
    public class HeadPartitionReclaimerOptions
    {
        /// <summary>
        /// The name of the configuration section that holds these settings.
        /// </summary>
        public const string SectionName = "HeadPartitionReclaimer";

        /// <summary>
        /// Gets or sets the interval between two passes, the first one included; a deleted branch keeps its head graph partitions for at most that long.
        /// </summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(10);
    }
}
