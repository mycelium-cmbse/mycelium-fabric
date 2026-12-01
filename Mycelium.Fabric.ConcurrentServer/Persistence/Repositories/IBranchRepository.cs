// ------------------------------------------------------------------------------------------------
//  <copyright file="IBranchRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Repositories
{
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Extends the persistence contract of the <see cref="Branch"/> records with the deletion of a commit reference.
    /// </summary>
    public partial interface IBranchRepository : ICommitReferenceRepository<Branch>
    {
    }
}
