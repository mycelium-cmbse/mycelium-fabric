// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingPatch.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using System;
    using System.Diagnostics.CodeAnalysis;
    using System.Text.Json.Nodes;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// The members that the body of a <c>PATCH</c> request carries for an object of a class, which the <see cref="IThingPatcher"/> applies to the
    /// stored object: a member the body omits keeps its stored value.
    /// </summary>
    /// <typeparam name="TThing">The data transfer object class of the object the patch updates.</typeparam>
    [SuppressMessage("Major Code Smell", "S2326:Unused type parameters should be removed",
        Justification = "TThing names the class of the object the patch updates, so that each route binds the patch of its own class.")]
    public sealed class ThingPatch<TThing> where TThing : class, IThing
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ThingPatch{TThing}"/> class.
        /// </summary>
        /// <param name="members">The JSON members the body carries.</param>
        /// <exception cref="ArgumentNullException"><paramref name="members"/> is null.</exception>
        public ThingPatch(JsonObject members)
        {
            this.Members = members ?? throw new ArgumentNullException(nameof(members));
        }

        /// <summary>
        /// Gets the JSON members the body carries.
        /// </summary>
        public JsonObject Members { get; }
    }
}
