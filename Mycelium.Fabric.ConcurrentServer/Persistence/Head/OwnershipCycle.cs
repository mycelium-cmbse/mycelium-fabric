// ------------------------------------------------------------------------------------------------
//  <copyright file="OwnershipCycle.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Head
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A cycle of composite ownership in the head graph of a branch, through data a change moved.
    /// </summary>
    /// <param name="IdentityId">The identifier of the moved data the cycle starts from.</param>
    /// <param name="Owners">The identifiers of its owners in turn, up to itself.</param>
    public sealed record OwnershipCycle(Guid IdentityId, IReadOnlyList<Guid> Owners);
}
