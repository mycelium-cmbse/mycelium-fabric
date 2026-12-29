// ------------------------------------------------------------------------------------------------
//  <copyright file="UnsettledKind.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Head
{
    /// <summary>
    /// The kind of dependency an element written by a change has on data the head graph does not hold.
    /// </summary>
    public enum UnsettledKind
    {
        /// <summary>
        /// The composite owner of the element is missing.
        /// </summary>
        Owner,

        /// <summary>
        /// The composite owner of the element is data of another project.
        /// </summary>
        ForeignOwner,

        /// <summary>
        /// A related element of the relationship is missing.
        /// </summary>
        End,

        /// <summary>
        /// The target of another reference is missing.
        /// </summary>
        Reference
    }
}
