// ------------------------------------------------------------------------------------------------
//  <copyright file="OwnershipError.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    /// <summary>
    /// Identifies the errors of a change whose composite ownership does not form trees rooted in namespaces of the project (KerML §10.1).
    /// </summary>
    public static class OwnershipError
    {
        /// <summary>
        /// The code of the error that data owns itself, directly or through its owners.
        /// </summary>
        public const string CycleCode = "change.ownership.cycle";

        /// <summary>
        /// The code of the error that data names an owner of another project.
        /// </summary>
        public const string ForeignCode = "change.ownership.foreign";

        /// <summary>
        /// The code of the error that an element other than a namespace has no owner.
        /// </summary>
        public const string RootCode = "change.ownership.root";
    }
}
