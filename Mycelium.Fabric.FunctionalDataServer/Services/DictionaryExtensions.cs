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
    /// Extends the dictionary in which the services collect the identifiers of an operation, by the DTO interface of their declared type, so that
    /// every type is read in one batch.
    /// </summary>
    public static class DictionaryExtensions
    {
        /// <param name="idsByType">The identifiers collected so far, by the DTO interface of their declared type.</param>
        extension(Dictionary<Type, HashSet<Guid>> idsByType)
        {
            /// <summary>
            /// Adds an identifier to the set of its DTO type, creating the set when the type has none, with a single dictionary lookup.
            /// </summary>
            /// <param name="dtoType">The DTO interface of the declared type of the identified object.</param>
            /// <param name="id">The identifier to add.</param>
            /// <exception cref="ArgumentNullException">The dictionary or <paramref name="dtoType"/> is null.</exception>
            public void AddId(Type dtoType, Guid id)
            {
                ArgumentNullException.ThrowIfNull(idsByType);
                ArgumentNullException.ThrowIfNull(dtoType);

                ref var ids = ref CollectionsMarshal.GetValueRefOrAddDefault(idsByType, dtoType, out _);

                ids ??= [];
                ids.Add(id);
            }
        }
    }
}
