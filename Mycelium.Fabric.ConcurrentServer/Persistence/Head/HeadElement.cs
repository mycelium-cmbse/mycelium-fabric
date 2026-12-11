// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadElement.cs" company="Starion Group S.A.">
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

    using SysML2.NET.Core;

    /// <summary>
    /// The row of an element in the head graph of a branch: the version in effect, its metaclass, its composite owner and its references.
    /// </summary>
    /// <param name="IdentityId">The identifier of the data identity.</param>
    /// <param name="VersionId">The identifier of the version in effect at the head.</param>
    /// <param name="Kind">The <see cref="ClassKind"/> of the data.</param>
    /// <param name="OwnerId">The composite owner, <c>owningRelatedElement</c> of a relationship, <c>owningRelationship</c> otherwise, or <c>null</c> for a root.</param>
    /// <param name="IsOwnedRelatedElement">Whether the owner is the <c>owningRelationship</c>, which the data takes along when deleted.</param>
    /// <param name="IsRelationship">Whether the data is a relationship.</param>
    /// <param name="IsEnd">Whether the data is a feature with <c>isEnd</c>.</param>
    /// <param name="References">The stored non-composite references of the data, in order.</param>
    public sealed record HeadElement(Guid IdentityId, Guid VersionId, ClassKind Kind, Guid? OwnerId, bool IsOwnedRelatedElement, bool IsRelationship, bool IsEnd,
        IReadOnlyList<HeadReference> References);
}
