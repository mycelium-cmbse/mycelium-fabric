// ------------------------------------------------------------------------------------------------
//  <copyright file="TransactionMode.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    /// <summary>
    /// The access an operation needs from its transaction.
    /// </summary>
    public enum TransactionMode
    {
        /// <summary>
        /// The operation only reads; a write cannot join its transaction.
        /// </summary>
        ReadOnly,

        /// <summary>
        /// The operation reads and writes.
        /// </summary>
        ReadWrite
    }
}
