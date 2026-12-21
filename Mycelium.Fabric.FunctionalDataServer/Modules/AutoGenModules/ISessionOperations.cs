// ------------------------------------------------------------------------------------------------
//  <copyright file="ISessionOperations.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.CodeDom.Compiler;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Defines the operations of the Session tag of the interface control document of
    /// the Mycelium Functional Data Service, which the generated handlers of
    /// <see cref="SessionApi" /> call and a hand-written class implements.
    /// </summary>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public interface ISessionOperations
    {
        /// <summary>
        /// Get session.
        /// </summary>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The session. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Session>> GetSessionAsync(CancellationToken cancellationToken);
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
