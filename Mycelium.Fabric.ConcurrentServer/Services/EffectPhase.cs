// ------------------------------------------------------------------------------------------------
//  <copyright file="EffectPhase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    /// <summary>
    /// Orders the effects of a change: a phase sees every version of the change and runs until it adds none before the next phase starts.
    /// </summary>
    public enum EffectPhase
    {
        /// <summary>
        /// The effects that only delete data, run until a round deletes nothing more.
        /// </summary>
        Deletion,

        /// <summary>
        /// The effects that create or update data once every deletion is known; they delete nothing.
        /// </summary>
        Update
    }
}
