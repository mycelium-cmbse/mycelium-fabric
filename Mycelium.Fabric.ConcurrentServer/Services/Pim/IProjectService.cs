// ------------------------------------------------------------------------------------------------
//  <copyright file="IProjectService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Pim
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.Library;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Extends the ProjectService of Systems Modeling API and Services 1.0 §7.2.1 with the creation of the read-only standard library projects.
    /// </summary>
    public partial interface IProjectService
    {
        /// <summary>
        /// Creates the read-only project of a standard library, with the identifiers of its catalog entry, unless it exists already.
        /// </summary>
        /// <param name="library">The <see cref="StandardLibraryProject"/> of the library.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The created or existing project, or the errors that prevented creating it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="library"/> is <c>null</c>.</exception>
        Task<ErrorOr<Project>> ProvisionStandardLibraryProjectAsync(StandardLibraryProject library, CancellationToken cancellationToken);
    }
}
