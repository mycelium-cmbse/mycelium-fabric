// ------------------------------------------------------------------------------------------------
//  <copyright file="IPreviousState.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// The part of the state at the previous commits of a change that the change reads, extended on demand.
    /// </summary>
    public interface IPreviousState
    {
        /// <summary>
        /// Gets the project usages in effect at the previous commits.
        /// </summary>
        IReadOnlyList<DataVersion> ProjectUsages { get; }

        /// <summary>
        /// Gives whether data exists at the previous commits.
        /// </summary>
        /// <param name="identityId">The identifier of the data identity, read before.</param>
        /// <returns><c>true</c> when the data is live at the previous commits.</returns>
        /// <exception cref="InvalidOperationException">The data identity was not read.</exception>
        bool Contains(Guid identityId);

        /// <summary>
        /// Gives the version in effect at the previous commits of data read before.
        /// </summary>
        /// <param name="identityId">The identifier of the data identity, read before.</param>
        /// <returns>The <see cref="DataVersion"/>, or <c>null</c> when the data is not live at the previous commits.</returns>
        /// <exception cref="InvalidOperationException">The data identity was not read.</exception>
        DataVersion Find(Guid identityId);

        /// <summary>
        /// Reads the versions in effect at the previous commits of the given data that were not read yet, from the history of those commits.
        /// </summary>
        /// <param name="identityIds">The identifiers of the data identities.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors that prevented the read.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="identityIds"/> is <c>null</c>.</exception>
        Task<ErrorOr<Success>> ReadAsync(IReadOnlyCollection<Guid> identityIds, CancellationToken cancellationToken);
    }
}
