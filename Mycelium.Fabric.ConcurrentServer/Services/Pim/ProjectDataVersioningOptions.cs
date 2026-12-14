// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectDataVersioningOptions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Pim
{
    /// <summary>
    /// The settings of the <see cref="ProjectDataVersioningService"/>, read from the <see cref="SectionName"/> section of the configuration of the host.
    /// </summary>
    public class ProjectDataVersioningOptions
    {
        /// <summary>
        /// The name of the configuration section that holds these settings.
        /// </summary>
        public const string SectionName = "ProjectDataVersioning";

        /// <summary>
        /// Gets or sets the number of rounds after which restoring what a change depends on is a defect rather than a long dependency chain.
        /// </summary>
        public int MaxSettleRounds { get; set; } = 20;

        /// <summary>
        /// Gets or sets the number of rounds after which the effects of a phase that keep changing the change are a defect rather than a long chain of effects.
        /// </summary>
        public int MaxEffectRounds { get; set; } = 20;

        /// <summary>
        /// Gets or sets the number of data written to the head graph in one statement when it is built from the state at a commit.
        /// </summary>
        public int HeadBuildBatchSize { get; set; } = 5000;
    }
}
