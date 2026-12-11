// ------------------------------------------------------------------------------------------------
//  <copyright file="IRepositoryProvider.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;

    /// <summary>
    /// Provides the type repository of an abstract model class from its class kind, the modeled class name.
    /// </summary>
    public interface IRepositoryProvider
    {
        /// <summary>
        /// Resolves the repository that reads the objects of the concrete subclasses of an abstract class kind.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of an abstract class.</param>
        /// <returns>The <see cref="IBaseRepository"/> of the class kind.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        /// <exception cref="ArgumentException">No repository reads <paramref name="classKind"/>, which includes every concrete class kind.</exception>
        IBaseRepository Resolve(string classKind);

        /// <summary>
        /// Resolves the repository of a class kind when it names an abstract class, so that a caller holding a class kind that may be abstract or
        /// concrete needs no list of abstract classes.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a class, abstract or concrete.</param>
        /// <param name="repository">The <see cref="IBaseRepository"/> of the class kind, or <see langword="null"/> when none reads it.</param>
        /// <returns><see langword="true"/> when a repository reads <paramref name="classKind"/>; otherwise <see langword="false"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        bool TryResolve(string classKind, out IBaseRepository repository);
    }
}
