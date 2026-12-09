// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadReference.cs" company="Starion Group S.A.">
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
    /// A stored non-composite reference from an element of the head graph to another one.
    /// </summary>
    /// <param name="Property">The name of the referencing property.</param>
    /// <param name="TargetId">The identifier of the referenced data identity.</param>
    /// <param name="IsRelationshipEnd">Whether the property subsets <c>Relationship::relatedElement</c>, so that the relationship goes with its end (§7.2.3).</param>
    /// <param name="IsOwningRelationship">Whether the target is the second owner, the <c>owningRelationship</c>, which the data takes along when deleted.</param>
    public sealed record HeadReference(string Property, Guid TargetId, bool IsRelationshipEnd, bool IsOwningRelationship = false);
}
