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

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Provides the service of a concrete model class from its class kind, the modeled class name, or from an object by its exact DTO class.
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

        /// <summary>
        /// Resolves the service that handles an object, from the exact runtime type of the object, without deriving a class kind from it.
        /// </summary>
        /// <param name="thing">The object, whose exact runtime type is the DTO class of a concrete class.</param>
        /// <returns>The <see cref="IThingService"/> of the class of <paramref name="thing"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="thing"/> is null.</exception>
        /// <exception cref="ArgumentException">No service handles the exact runtime type of <paramref name="thing"/>.</exception>
        IThingService Resolve(IThing thing);
    }
}
