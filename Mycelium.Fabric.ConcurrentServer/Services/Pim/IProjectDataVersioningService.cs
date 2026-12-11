// ------------------------------------------------------------------------------------------------
//  <copyright file="IProjectDataVersioningService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Pim
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Extends the ProjectDataVersioningService of Systems Modeling API and Services 1.0 §7.2.3 with the reads the REST/HTTP PSM needs to embed the records a PIM record references.
    /// </summary>
    public partial interface IProjectDataVersioningService
    {
        /// <summary>
        /// Gets the <see cref="DataVersion"/> records of a project with the given identifiers.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="versionIds">The identifiers of the versions.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions found, none for an identifier the project has no version of, or the errors that prevented reading them.</returns>
        Task<ErrorOr<IReadOnlyList<DataVersion>>> GetDataVersionsByIdsAsync(Guid projectId, IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken);
    }
}
