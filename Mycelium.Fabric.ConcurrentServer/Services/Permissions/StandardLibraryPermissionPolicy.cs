// ------------------------------------------------------------------------------------------------
//  <copyright file="StandardLibraryPermissionPolicy.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Permissions
{
    using System;
    using System.Collections.Frozen;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.Library;

    /// <summary>
    /// Keeps the standard library projects read-only for every <see cref="ActorKind.User"/>; only a <see cref="ActorKind.Host"/> actor, which provisions
    /// them, may change them.
    /// </summary>
    public sealed class StandardLibraryPermissionPolicy : IPermissionPolicy
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="StandardLibraryPermissionPolicy"/> class.
        /// </summary>
        /// <param name="catalog">The <see cref="IStandardLibraryCatalog"/> of the standard library projects.</param>
        /// <exception cref="ArgumentNullException"><paramref name="catalog"/> is <c>null</c>.</exception>
        public StandardLibraryPermissionPolicy(IStandardLibraryCatalog catalog)
        {
            ArgumentNullException.ThrowIfNull(catalog);

            this.LibraryProjects = catalog.Projects.ToFrozenDictionary(project => project.Id);
        }

        /// <summary>
        /// Gets the standard library projects, by identifier.
        /// </summary>
        private FrozenDictionary<Guid, StandardLibraryProject> LibraryProjects { get; }

        /// <summary>
        /// Forbids a user any operation on a standard library project.
        /// </summary>
        /// <param name="actor">The <see cref="Actor"/> that attempts the operation.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operation">The <see cref="ProjectOperation"/> attempted.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the decision.</param>
        /// <returns>Success, or <see cref="ErrorType.Forbidden"/> when a user attempts an operation on a standard library project.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="actor"/> is <c>null</c>.</exception>
        public Task<ErrorOr<Success>> AuthorizeAsync(Actor actor, Guid projectId, ProjectOperation operation, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(actor);

            ErrorOr<Success> decision = actor.Kind != ActorKind.Host && this.LibraryProjects.TryGetValue(projectId, out var library)
                ? Error.Forbidden("project.readOnly", $"Project {projectId} holds the standard library '{library.Name}', which is read-only.")
                : Result.Success;

            return Task.FromResult(decision);
        }
    }
}
