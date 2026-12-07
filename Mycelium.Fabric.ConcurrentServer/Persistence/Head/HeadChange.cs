// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadChange.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Head
{
    using System;

    /// <summary>
    /// Data the cascade of a change touched in the head graph of a branch.
    /// </summary>
    /// <param name="IdentityId">The identifier of the data identity.</param>
    /// <param name="IsDeleted">Whether the cascade deleted the data, rather than removed some of its references.</param>
    public sealed record HeadChange(Guid IdentityId, bool IsDeleted);
}
