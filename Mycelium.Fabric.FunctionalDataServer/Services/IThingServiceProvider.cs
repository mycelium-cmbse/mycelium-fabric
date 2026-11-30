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
    /// Provides the service of a concrete model class from its class kind, the modeled class name, so that each object of a request is handled by
    /// the service of its own class.
    /// </summary>
    public interface IThingServiceProvider
    {
        /// <summary>
        /// Resolves the service of the concrete class named by <paramref name="classKind"/>.
        /// </summary>
        /// <param name="classKind">The modeled name of the concrete class, compared ordinally.</param>
        /// <returns>The service of that class in the current scope.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        /// <exception cref="ArgumentException">No service handles <paramref name="classKind"/>.</exception>
        IThingService Resolve(string classKind);
    }
}
