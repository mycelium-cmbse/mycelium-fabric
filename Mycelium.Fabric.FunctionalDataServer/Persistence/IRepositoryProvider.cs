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
    using System.Collections.Generic;

    /// <summary>
    /// Provides the type repository of a model class that has subclasses, an abstract class or a concrete parent, and the class kinds of the
    /// concrete classes of its subtree, from its class kind, the modeled class name. A concrete class without subclasses has no repository.
    /// </summary>
    public interface IRepositoryProvider
    {
        /// <summary>
        /// Resolves the repository that reads the objects of the concrete classes of the subtree of a class kind that has subclasses.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a class that has subclasses.</param>
        /// <returns>The <see cref="IBaseRepository"/> of the class kind.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// No repository reads <paramref name="classKind"/>, which includes every concrete class kind without subclasses.
        /// </exception>
        IBaseRepository Resolve(string classKind);

        /// <summary>
        /// Resolves the repository of a class kind when it names a class that has subclasses, so that a caller holding a class kind that may or may
        /// not have subclasses needs no list of such classes.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a class, abstract or concrete.</param>
        /// <param name="repository">The <see cref="IBaseRepository"/> of the class kind, or <see langword="null"/> when none reads it.</param>
        /// <returns><see langword="true"/> when a repository reads <paramref name="classKind"/>; otherwise <see langword="false"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        bool TryResolve(string classKind, out IBaseRepository repository);

        /// <summary>
        /// Queries the class kinds of the concrete classes of the subtree of a class kind when it names a class that has subclasses, from the model
        /// as generated, without resolving a repository; the class kind itself is among them when it names a concrete parent.
        /// </summary>
        /// <param name="classKind">The class kind: the modeled name of a class, abstract or concrete.</param>
        /// <param name="concreteClassKinds">
        /// The class kinds of the concrete classes of the subtree of <paramref name="classKind"/> when it names a class that has subclasses;
        /// otherwise <see langword="null"/>.
        /// </param>
        /// <returns>
        /// <see langword="true"/> when <paramref name="classKind"/> names a class that has subclasses; otherwise <see langword="false"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="classKind"/> is null.</exception>
        bool TryQueryConcreteClassKinds(string classKind, out IReadOnlyCollection<string> concreteClassKinds);
    }
}
