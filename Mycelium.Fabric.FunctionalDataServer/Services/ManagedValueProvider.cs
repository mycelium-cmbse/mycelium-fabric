// ------------------------------------------------------------------------------------------------
//  <copyright file="ManagedValueProvider.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;

    /// <summary>
    /// Holds the acting user of one scope: the caller of a unit of work records it through <see cref="IActingUserSetter"/>, and the services read
    /// it through <see cref="IManagedValueProvider"/>.
    /// </summary>
    public sealed class ManagedValueProvider : IManagedValueProvider, IActingUserSetter
    {
        /// <summary>
        /// Gets or sets the identifier of the acting user, or <see langword="null"/> when none has been recorded.
        /// </summary>
        private Guid? ActingUserId { get; set; }

        /// <summary>
        /// Records the identifier of the acting user of the current unit of work.
        /// </summary>
        /// <param name="actingUserId">The identifier of the acting user, that of a stored <c>User</c>.</param>
        /// <exception cref="ArgumentException"><paramref name="actingUserId"/> is <see cref="Guid.Empty"/>.</exception>
        public void SetActingUserId(Guid actingUserId)
        {
            if (actingUserId == Guid.Empty)
            {
                throw new ArgumentException("The acting user cannot be the empty identifier.", nameof(actingUserId));
            }

            this.ActingUserId = actingUserId;
        }

        /// <summary>
        /// Queries the identifier of the acting user of the current unit of work, without raising an exception when none has been recorded.
        /// </summary>
        /// <param name="actingUserId">The identifier of the acting user, or <see cref="Guid.Empty"/> when none has been recorded.</param>
        /// <returns><see langword="true"/> when an acting user has been recorded; otherwise <see langword="false"/>.</returns>
        public bool TryQueryActingUserId(out Guid actingUserId)
        {
            actingUserId = this.ActingUserId ?? Guid.Empty;

            return this.ActingUserId.HasValue;
        }
    }
}
