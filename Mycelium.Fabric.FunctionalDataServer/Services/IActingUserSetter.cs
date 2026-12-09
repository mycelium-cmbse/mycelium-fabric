// ------------------------------------------------------------------------------------------------
//  <copyright file="IActingUserSetter.cs" company="Starion Group S.A.">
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
    /// Lets the caller of a unit of work record its acting user before the first create or update.
    /// </summary>
    public interface IActingUserSetter
    {
        /// <summary>
        /// Records the identifier of the acting user of the current unit of work.
        /// </summary>
        /// <param name="actingUserId">The identifier of the acting user, that of a stored <c>User</c>.</param>
        /// <exception cref="ArgumentException"><paramref name="actingUserId"/> is <see cref="Guid.Empty"/>.</exception>
        void SetActingUserId(Guid actingUserId);
    }
}
