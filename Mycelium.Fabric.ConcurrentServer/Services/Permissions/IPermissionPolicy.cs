// ------------------------------------------------------------------------------------------------
//  <copyright file="IPermissionPolicy.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Permissions
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    /// <summary>
    /// One rule on which <see cref="ProjectOperation"/> an <see cref="Actor"/> may perform on a project; every implementation in this assembly is registered
    /// as a singleton and consulted by the <see cref="IPermissionService"/>.
    /// </summary>
    public interface IPermissionPolicy
    {
        /// <summary>
        /// Decides whether an actor may perform an operation on a project.
        /// </summary>
        /// <param name="actor">The <see cref="Actor"/> that attempts the operation.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operation">The <see cref="ProjectOperation"/> attempted.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the decision.</param>
        /// <returns>Success when the policy allows the operation, or <see cref="ErrorType.Forbidden"/> naming the rule it breaks.</returns>
        Task<ErrorOr<Success>> AuthorizeAsync(Actor actor, Guid projectId, ProjectOperation operation, CancellationToken cancellationToken);
    }
}
