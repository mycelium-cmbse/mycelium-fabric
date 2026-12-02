// ------------------------------------------------------------------------------------------------
//  <copyright file="RulePhase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    /// <summary>
    /// Orders the validation of a change: the rules of a phase run only when every earlier phase found no error.
    /// </summary>
    public enum RulePhase
    {
        /// <summary>
        /// The rules that the references of an element resolve to data of the expected kind.
        /// </summary>
        Reference,

        /// <summary>
        /// The rules on the constraints of the metamodel and of the domain, which rely on the references resolving.
        /// </summary>
        Constraint
    }
}
