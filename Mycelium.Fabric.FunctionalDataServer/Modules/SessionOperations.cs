// ------------------------------------------------------------------------------------------------
//  <copyright file="SessionOperations.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Serves the operations of the Session tag of the interface control document; none is implemented yet, so each answers
    /// <see cref="OperationErrors.NotImplemented"/>.
    /// </summary>
    public sealed class SessionOperations : OperationsBase, ISessionOperations
    {
        /// <summary>
        /// Reads the session of the requesting user; not implemented yet.
        /// </summary>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<Session>> GetSessionAsync(CancellationToken cancellationToken)
        {
            return NotImplementedAsync<Session>();
        }
    }
}
