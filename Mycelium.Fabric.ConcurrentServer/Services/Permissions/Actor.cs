// ------------------------------------------------------------------------------------------------
//  <copyright file="Actor.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Permissions
{
    /// <summary>
    /// Who performs the operations of the current scope.
    /// </summary>
    /// <param name="Name">The name of the actor, as logged.</param>
    /// <param name="Kind">The <see cref="ActorKind"/> of the actor.</param>
    public sealed record Actor(string Name, ActorKind Kind)
    {
        /// <summary>
        /// Gets the user of a request, whom the server cannot identify while it authenticates no one.
        /// </summary>
        public static Actor Anonymous { get; } = new("anonymous", ActorKind.User);
    }
}
