// ------------------------------------------------------------------------------------------------
//  <copyright file="ActorKind.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Permissions
{
    /// <summary>
    /// The kinds of <see cref="Actor"/> that operate on the server.
    /// </summary>
    public enum ActorKind
    {
        /// <summary>
        /// A user, who operates through the API.
        /// </summary>
        User,

        /// <summary>
        /// A service the host runs itself, outside any request.
        /// </summary>
        Host
    }
}
