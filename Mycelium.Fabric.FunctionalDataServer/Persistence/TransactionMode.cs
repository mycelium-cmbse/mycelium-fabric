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
    /// The kind of work a transaction is opened for, which decides whether a write can take part in it.
    /// </summary>
    public enum TransactionMode
    {
        /// <summary>
        /// The transaction serves reads only; a write cannot join it.
        /// </summary>
        ReadOnly,

        /// <summary>
        /// The transaction serves reads and writes.
        /// </summary>
        ReadWrite
    }
}
