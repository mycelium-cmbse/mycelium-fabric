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

    using Mycelium.SDK.Library;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Extends the ProjectDataVersioningService of Systems Modeling API and Services 1.0 §7.2.3 with the reads the REST/HTTP PSM needs to embed the records a PIM
    /// record references, and with the commit of a standard library release.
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

        /// <summary>
        /// Commits a release of a standard library to the default branch of its project, as the commit its catalog entry names, and tags it with the release.
        /// </summary>
        /// <param name="library">The <see cref="StandardLibraryProject"/> of the library, whose project exists.</param>
        /// <param name="release">The release, as the OMG <c>SysML-v2-Release</c> repository tags it.</param>
        /// <param name="change">The <see cref="DataVersion"/>s of the release: its elements and the project usages of the libraries it uses.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The commit of the release, the tagged commit when the release is already committed, or the errors that prevented committing it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="library"/> or <paramref name="change"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="release"/> is <c>null</c>, empty or white space.</exception>
        Task<ErrorOr<Commit>> ProvisionStandardLibraryReleaseAsync(StandardLibraryProject library, string release, IReadOnlyList<DataVersion> change,
            CancellationToken cancellationToken);
    }
}
