// ------------------------------------------------------------------------------------------------
//  <copyright file="IPermissionService.cs" company="Starion Group S.A.">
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
    /// Decides whether the <see cref="Actor"/> of the current scope may perform an operation on a project.
    /// </summary>
    /// <remarks>
    /// Systems Modeling API and Services 1.0 §7.1.2 makes a project a permission target at which access and authorization controls may be applied.
    /// </remarks>
    public interface IPermissionService
    {
        /// <summary>
        /// Decides whether the actor in scope may perform an operation on a project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operation">The <see cref="ProjectOperation"/> attempted.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the decision.</param>
        /// <returns>Success when every policy allows the operation, or the <see cref="ErrorType.Forbidden"/> error of the first policy that does not.</returns>
        Task<ErrorOr<Success>> AuthorizeAsync(Guid projectId, ProjectOperation operation, CancellationToken cancellationToken);
    }
}
