// ------------------------------------------------------------------------------------------------
//  <copyright file="UnsettledDependency.cs" company="Starion Group S.A.">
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
    /// A dependency of an element written by a change on data the head graph does not hold.
    /// </summary>
    /// <param name="IdentityId">The identifier of the dependent element.</param>
    /// <param name="MissingId">The identifier of the data it depends on.</param>
    /// <param name="Kind">The kind of dependency.</param>
    public sealed record UnsettledDependency(Guid IdentityId, Guid MissingId, UnsettledKind Kind);
}
