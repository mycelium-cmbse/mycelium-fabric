// ------------------------------------------------------------------------------------------------
//  <copyright file="CascadeCleanup.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Head
{
    /// <summary>
    /// What the clean-up of a cascade deleted from the head graph of a branch, by rule.
    /// </summary>
    /// <param name="ChainedFeatureCount">The number of features deleted because a feature of their chain was deleted.</param>
    /// <param name="RelationshipCount">The number of connectors and associations deleted because an end lost what defined it.</param>
    /// <param name="SpecializingRelationshipCount">The number of connectors and associations deleted because they inherited the ends of a deleted one.</param>
    public sealed record CascadeCleanup(int ChainedFeatureCount, int RelationshipCount, int SpecializingRelationshipCount)
    {
        /// <summary>
        /// Gets the number of data the clean-up deleted.
        /// </summary>
        public int Count => this.ChainedFeatureCount + this.RelationshipCount + this.SpecializingRelationshipCount;
    }
}
