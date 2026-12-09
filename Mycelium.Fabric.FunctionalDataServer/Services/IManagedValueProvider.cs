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
        /// Queries the identifier of the acting user of the current unit of work.
        /// </summary>
        /// <returns>The identifier of the acting user.</returns>
        /// <exception cref="InvalidOperationException">No acting user has been recorded.</exception>
        Guid QueryActingUserId();
    }
}
