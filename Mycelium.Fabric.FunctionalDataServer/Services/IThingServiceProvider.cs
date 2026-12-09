// ------------------------------------------------------------------------------------------------
//  <copyright file="IThingServiceProvider.cs" company="Starion Group S.A.">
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
    /// Provides the service of a concrete model class from its class kind, the modeled class name.
    /// </summary>
    public interface IThingServiceProvider
    {
        /// <summary>
        /// Resolves the service that handles the objects of a concrete class kind.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a concrete class.</param>
        /// <returns>The <see cref="IThingService"/> of the class kind.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        /// <exception cref="ArgumentException">No service handles <paramref name="classKind"/>.</exception>
        IThingService Resolve(string classKind);
    }
}
