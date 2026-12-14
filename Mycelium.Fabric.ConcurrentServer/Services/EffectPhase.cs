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
    /// Orders the effects of a change: a phase after <see cref="Request"/> sees every version of the change and runs until it neither adds nor rewrites
    /// one before the next phase starts.
    /// </summary>
    public enum EffectPhase
    {
        /// <summary>
        /// The effects of the requested versions as the client sent them, run once before the change is applied; they create or update data, including
        /// requested data, and delete nothing.
        /// </summary>
        Request,

        /// <summary>
        /// The effects that only delete data the change does not version yet, run until a round deletes nothing more.
        /// </summary>
        Deletion,

        /// <summary>
        /// The effects that write the model once every deletion is known: versions of new data, of existing data or of data the change already versions;
        /// they delete nothing.
        /// </summary>
        Write
    }
}
