// ------------------------------------------------------------------------------------------------
//  <copyright file="IManagedValueProvider.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;

    /// <summary>
    /// The source of the acting user that the services assign to the managed user references. It supplies no time: the database assigns it.
    /// </summary>
    public interface IManagedValueProvider
    {
        /// <summary>
        /// Queries the identifier of the acting user of the current unit of work, without raising an exception when none has been recorded.
        /// </summary>
        /// <param name="actingUserId">The identifier of the acting user, or <see cref="Guid.Empty"/> when none has been recorded.</param>
        /// <returns><see langword="true"/> when an acting user has been recorded; otherwise <see langword="false"/>.</returns>
        bool TryQueryActingUserId(out Guid actingUserId);
    }
}
