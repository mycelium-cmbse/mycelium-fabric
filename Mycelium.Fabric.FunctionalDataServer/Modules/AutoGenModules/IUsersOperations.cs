// ------------------------------------------------------------------------------------------------
//  <copyright file="IUsersOperations.cs" company="Starion Group S.A.">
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
    /// Defines the operations of the Users tag of the interface control document of
    /// the Mycelium Functional Data Service, which the generated handlers of
    /// <see cref="UsersApi" /> call and a hand-written class implements.
    /// </summary>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public interface IUsersOperations
    {
        /// <summary>
        /// Get users.
        /// </summary>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The users, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetUsersAsync(bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Create user.
        /// </summary>
        /// <remarks>
        /// The body holds the user, their personal organization, its policy and the user&apos;s administrator membership of it, linked by client-assigned identifiers, and is created in one transaction.
        /// </remarks>
        /// <param name="things">The <see cref="IThing" /> elements that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The created user, organization, policy and membership. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateUserAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken);

        /// <summary>
        /// Get user.
        /// </summary>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The user, followed by the Things it includes when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetUserAsync(Guid userId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Delete user.
        /// </summary>
        /// <remarks>
        /// Removes the identity from Keycloak and marks the user Deleted, keeping the record for the things that reference it. Refused when the user is the last administrator of an organization.
        /// </remarks>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> DeleteUserAsync(Guid userId, CancellationToken cancellationToken);

        /// <summary>
        /// Update user.
        /// </summary>
        /// <remarks>
        /// Limited to the user name, the preferences and the platform status, because Keycloak owns the mail and the identifier.
        /// </remarks>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="user">The patch of the <see cref="User" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The user, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateUserAsync(Guid userId, ThingPatch<User> user, CancellationToken cancellationToken);

        /// <summary>
        /// Get user projects.
        /// </summary>
        /// <remarks>
        /// The projects the user is a member of, which is narrower than what visibility would let them open.
        /// </remarks>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The functional projects, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetUserProjectsAsync(Guid userId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
