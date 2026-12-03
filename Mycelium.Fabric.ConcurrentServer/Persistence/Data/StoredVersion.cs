// ------------------------------------------------------------------------------------------------
//  <copyright file="StoredVersion.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Data
{
    using System;

    using SysML2.NET.Core;

    /// <summary>
    /// Locates the payload of one <c>element_version</c> row.
    /// </summary>
    /// <param name="ProjectId">The identifier of the project the version belongs to.</param>
    /// <param name="VersionId">The identifier of the version.</param>
    /// <param name="IdentityId">The identifier of the data identity the version versions.</param>
    /// <param name="ClassKind">The <see cref="SysML2.NET.Core.ClassKind"/> of the data.</param>
    public readonly record struct StoredVersion(Guid ProjectId, Guid VersionId, Guid IdentityId, ClassKind ClassKind);
}
