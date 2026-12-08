// ------------------------------------------------------------------------------------------------
//  <copyright file="UsersApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Http;

    /// <summary>
    /// Hand-coded request handlers for the Users routes registered by the generated companion partial.
    /// </summary>
    /// <remarks>
    /// Binds the operations of the <c>Users</c> tag of the Mycelium Functional Data Service ICD 0.4.2 to their routes. The interface control document
    /// describes the tag as: The mirror of a Keycloak identity, which is readable here but owned there.
    /// <para>
    /// No operation is implemented yet: each handler logs its invocation and answers <c>500</c> until the Functional Data services behind it exist.
    /// </para>
    /// </remarks>
    public partial class UsersApi : ApiBase
    {
        /// <summary>
        /// Handles <c>GET /mycelium/users</c>: <c>getUsers</c>, “Get users” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetUsers(HttpContext context, ILogger<UsersApi> logger)
        {
            const string operationId = "getUsers";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>POST /mycelium/users</c>: <c>createUser</c>, “Create user” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: The body holds the user, their personal organization, its policy and the user's administrator
        /// membership of it, linked by client-assigned identifiers, and is created in one transaction.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task CreateUser(HttpContext context, ILogger<UsersApi> logger)
        {
            const string operationId = "createUser";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>GET /mycelium/users/{userId}</c>: <c>getUser</c>, “Get user” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetUser(HttpContext context, Guid userId, ILogger<UsersApi> logger)
        {
            const string operationId = "getUser";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(UserInvokedLogTemplate, operationId, userId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/users/{userId}</c>: <c>deleteUser</c>, “Delete user” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Removes the identity from Keycloak and marks the user Deleted, keeping the record for the things
        /// that reference it. Refused when the user is the last administrator of an organization.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task DeleteUser(HttpContext context, Guid userId, ILogger<UsersApi> logger)
        {
            const string operationId = "deleteUser";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(UserInvokedLogTemplate, operationId, userId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/users/{userId}</c>: <c>updateUser</c>, “Update user” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: Limited to the user name, the preferences and the platform status, because Keycloak owns the
        /// mail and the identifier.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task UpdateUser(HttpContext context, Guid userId, ILogger<UsersApi> logger)
        {
            const string operationId = "updateUser";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(UserInvokedLogTemplate, operationId, userId);
            }

            return NotYetImplemented(context, operationId);
        }

        /// <summary>
        /// Handles <c>GET /mycelium/users/{userId}/projects</c>: <c>getUserProjects</c>, “Get user projects” (Mycelium Functional Data Service ICD
        /// 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document specifies: The projects the user is a member of, which is narrower than what visibility would let them
        /// open.
        /// <para>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetUserProjects(HttpContext context, Guid userId, ILogger<UsersApi> logger)
        {
            const string operationId = "getUserProjects";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(UserInvokedLogTemplate, operationId, userId);
            }

            return NotYetImplemented(context, operationId);
        }
    }
}
