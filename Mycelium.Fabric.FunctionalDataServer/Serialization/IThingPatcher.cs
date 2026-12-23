// ------------------------------------------------------------------------------------------------
//  <copyright file="IThingPatcher.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using ErrorOr;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Applies the patch that a <c>PATCH</c> request carries to the stored object it updates, for every class of the Mycelium model.
    /// </summary>
    public interface IThingPatcher
    {
        /// <summary>
        /// Applies a patch to a stored object: every member the patch carries replaces that of the stored object, and every member it omits keeps
        /// its stored value.
        /// </summary>
        /// <typeparam name="TThing">The class of the object the patch updates.</typeparam>
        /// <param name="stored">The stored object, which is not changed.</param>
        /// <param name="patch">The patch to apply.</param>
        /// <returns>
        /// The patched object, a new instance; or a <see cref="RequestBodyErrors"/> validation error when the patch carries another <c>@id</c> or
        /// <c>@type</c> than the stored object, or when the patched object cannot be read.
        /// </returns>
        ErrorOr<TThing> Apply<TThing>(TThing stored, ThingPatch<TThing> patch) where TThing : class, IThing;
    }
}
