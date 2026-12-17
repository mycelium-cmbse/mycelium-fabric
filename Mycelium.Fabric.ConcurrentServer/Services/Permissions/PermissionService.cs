// ------------------------------------------------------------------------------------------------
//  <copyright file="PermissionService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Permissions
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    /// <summary>
    /// The <see cref="IPermissionService"/> that consults every <see cref="IPermissionPolicy"/>, to be registered with a scoped lifetime.
    /// </summary>
    public sealed class PermissionService : IPermissionService
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="PermissionService"/> class.
        /// </summary>
        /// <param name="actorScope">The <see cref="IActorScope"/> of the current scope.</param>
        /// <param name="policies">The <see cref="IPermissionPolicy"/>s, consulted in turn.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public PermissionService(IActorScope actorScope, IEnumerable<IPermissionPolicy> policies)
        {
            this.ActorScope = actorScope ?? throw new ArgumentNullException(nameof(actorScope));
            this.Policies = [.. policies ?? throw new ArgumentNullException(nameof(policies))];
        }

        /// <summary>
        /// Gets the <see cref="IActorScope"/> of the current scope.
        /// </summary>
        private IActorScope ActorScope { get; }

        /// <summary>
        /// Gets the <see cref="IPermissionPolicy"/>s, consulted in turn.
        /// </summary>
        private List<IPermissionPolicy> Policies { get; }

        /// <summary>
        /// Decides whether the actor in scope may perform an operation on a project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operation">The <see cref="ProjectOperation"/> attempted.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the decision.</param>
        /// <returns>Success when every policy allows the operation, or the <see cref="ErrorType.Forbidden"/> error of the first policy that does not.</returns>
        public async Task<ErrorOr<Success>> AuthorizeAsync(Guid projectId, ProjectOperation operation, CancellationToken cancellationToken)
        {
            var actor = this.ActorScope.Actor;

            foreach (var policy in this.Policies)
            {
                var decision = await policy.AuthorizeAsync(actor, projectId, operation, cancellationToken);

                if (decision.IsError)
                {
                    return decision.Errors;
                }
            }

            return Result.Success;
        }
    }
}
