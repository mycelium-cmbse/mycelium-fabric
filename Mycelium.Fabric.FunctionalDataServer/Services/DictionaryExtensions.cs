// ------------------------------------------------------------------------------------------------
//  <copyright file="DictionaryExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Extends the dictionary in which the services collect the identifiers of an operation, by the class kind of their declared type, so that
    /// every class kind is read in one batch.
    /// </summary>
    public static class DictionaryExtensions
    {
        /// <param name="idsByClassKind">The identifiers collected so far, by the class kind of their declared type.</param>
        extension(Dictionary<string, HashSet<Guid>> idsByClassKind)
        {
            /// <summary>
            /// Adds an identifier to the set of its class kind, creating the set when the class kind has none, with a single dictionary lookup.
            /// </summary>
            /// <param name="classKind">The class kind of the declared type of the identified object: the modeled name of that type.</param>
            /// <param name="id">The identifier to add.</param>
            /// <exception cref="ArgumentNullException">The dictionary or <paramref name="classKind"/> is null.</exception>
            public void AddId(string classKind, Guid id)
            {
                ArgumentNullException.ThrowIfNull(idsByClassKind);
                ArgumentNullException.ThrowIfNull(classKind);

                ref var ids = ref CollectionsMarshal.GetValueRefOrAddDefault(idsByClassKind, classKind, out _);

                ids ??= [];
                ids.Add(id);
            }
        }
    }
}
