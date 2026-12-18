// ------------------------------------------------------------------------------------------------
//  <copyright file="IActorScope.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Permissions
{
    using System;

    /// <summary>
    /// Carries the <see cref="Actor"/> that performs the operations of the current scope.
    /// </summary>
    public interface IActorScope
    {
        /// <summary>
        /// Gets the <see cref="Actor"/> in scope, <see cref="Actor.Anonymous"/> unless one was entered.
        /// </summary>
        Actor Actor { get; }

        /// <summary>
        /// Makes an actor perform the operations of the current scope until the returned handle is disposed.
        /// </summary>
        /// <param name="actor">The <see cref="Actor"/>.</param>
        /// <returns>The <see cref="IDisposable"/> that leaves the scope when disposed.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="actor"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException">An actor is already in scope.</exception>
        IDisposable Enter(Actor actor);
    }
}
