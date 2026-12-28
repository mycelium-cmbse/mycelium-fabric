// ------------------------------------------------------------------------------------------------
//  <copyright file="ActorScope.cs" company="Starion Group S.A.">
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
    /// The <see cref="IActorScope"/> of one request or host operation, to be registered with a scoped lifetime.
    /// </summary>
    public sealed class ActorScope : IActorScope
    {
        /// <summary>
        /// The actor entered in scope, or <c>null</c> when none is.
        /// </summary>
        private Actor enteredActor;

        /// <summary>
        /// Gets the <see cref="Actor"/> in scope, <see cref="Actor.Anonymous"/> unless one was entered.
        /// </summary>
        public Actor Actor => this.enteredActor ?? Actor.Anonymous;

        /// <summary>
        /// Makes an actor perform the operations of the current scope until the returned handle is disposed.
        /// </summary>
        /// <param name="actor">The <see cref="Actor"/>.</param>
        /// <returns>The <see cref="IDisposable"/> that leaves the scope when disposed.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="actor"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException">An actor is already in scope.</exception>
        public IDisposable Enter(Actor actor)
        {
            ArgumentNullException.ThrowIfNull(actor);

            if (this.enteredActor != null)
            {
                throw new InvalidOperationException($"The actor {this.enteredActor.Name} is already in scope.");
            }

            this.enteredActor = actor;

            return new ScopeExit(this);
        }

        /// <summary>
        /// Leaves the scope that a <see cref="ScopeExit"/> handle was issued for.
        /// </summary>
        private void Leave() => this.enteredActor = null;

        /// <summary>
        /// The handle returned by <see cref="Enter"/>; disposing it more than once leaves the scope only once.
        /// </summary>
        private sealed class ScopeExit : IDisposable
        {
            /// <summary>
            /// The <see cref="ActorScope"/> to leave, or <c>null</c> once it has been left.
            /// </summary>
            private ActorScope scope;

            /// <summary>
            /// Initializes a new instance of the <see cref="ScopeExit"/> class.
            /// </summary>
            /// <param name="scope">The <see cref="ActorScope"/> to leave on disposal.</param>
            public ScopeExit(ActorScope scope)
            {
                this.scope = scope;
            }

            /// <summary>
            /// Leaves the scope, unless this handle has already done so.
            /// </summary>
            public void Dispose()
            {
                this.scope?.Leave();
                this.scope = null;
            }
        }
    }
}
