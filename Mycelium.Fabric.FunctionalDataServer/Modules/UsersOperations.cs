// ------------------------------------------------------------------------------------------------
//  <copyright file="UsersOperations.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Serves the operations of the Users tag of the interface control document through the service layer. The reads of the users and the update
    /// of a user are implemented; the creation and the deletion of a user and the read of the projects of a user answer
    /// <see cref="OperationErrors.NotImplemented"/>.
    /// </summary>
    public sealed class UsersOperations : OperationsBase, IUsersOperations
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="UsersOperations"/> class.
        /// </summary>
        /// <param name="userService">The service of the users.</param>
        /// <param name="thingPatcher">The <see cref="IThingPatcher"/> that applies the patch of an update.</param>
        /// <exception cref="ArgumentNullException"><paramref name="userService"/> or <paramref name="thingPatcher"/> is null.</exception>
        public UsersOperations(IUserService userService, IThingPatcher thingPatcher)
        {
            this.UserService = userService ?? throw new ArgumentNullException(nameof(userService));
            this.ThingPatcher = thingPatcher ?? throw new ArgumentNullException(nameof(thingPatcher));
        }

        /// <summary>
        /// Gets the service of the users.
        /// </summary>
        private IUserService UserService { get; }

        /// <summary>
        /// Gets the <see cref="IThingPatcher"/> that applies the patch of an update.
        /// </summary>
        private IThingPatcher ThingPatcher { get; }

        /// <summary>
        /// Reads every user through the user service.
        /// </summary>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The users, followed by the Things they include; or the errors of the read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetUsersAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return this.UserService.ReadAllAsync(CreateQueryParameter(includeReferenced, includeComposed), cancellationToken);
        }

        /// <summary>
        /// Creates a user; not implemented yet.
        /// </summary>
        /// <param name="things">The objects the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateUserAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }

        /// <summary>
        /// Reads one user through the user service.
        /// </summary>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The user, followed by the Things it includes; a not-found error; or the errors of the read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetUserAsync(Guid userId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return this.UserService.ReadByIdAsync(userId, CreateQueryParameter(includeReferenced, includeComposed), cancellationToken);
        }

        /// <summary>
        /// Deletes one user; not implemented yet.
        /// </summary>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<Deleted>> DeleteUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<Deleted>();
        }

        /// <summary>
        /// Updates one user with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="user">The patch of the user the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The updated user; a not-found error; or the errors of the patch or of the update.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="user"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateUserAsync(Guid userId, ThingPatch<User> user, CancellationToken cancellationToken)
        {
            return PatchAsync(this.UserService, this.ThingPatcher, userId, user, cancellationToken);
        }

        /// <summary>
        /// Reads the projects of one user; not implemented yet.
        /// </summary>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The <see cref="OperationErrors.NotImplemented"/> error.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetUserProjectsAsync(Guid userId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return NotImplementedAsync<IReadOnlyList<IThing>>();
        }
    }
}
