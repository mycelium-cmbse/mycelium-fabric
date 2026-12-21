// ------------------------------------------------------------------------------------------------
//  <copyright file="UsersApi.cs" company="Starion Group S.A.">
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
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Routing;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Provides the Users routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// The route registration and the request handlers are generated. Each generated handler binds the
    /// request and calls the hand-written implementation of the operations interface of the tag, which
    /// serves it; <see cref="ApiBase" /> writes the response. The handler of an operation that the interface
    /// control document marks as internal is hand-written on the companion partial.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class UsersApi : ApiBase, ICarterModule
    {
        /// <summary>
        /// Invoked at startup to add routes to the HTTP pipeline
        /// </summary>
        /// <remarks>Implementations of <see cref="ICarterModule"/> should not inject constructor dependencies. All dependencies should be supplied in the route <see cref="RequestDelegate"/></remarks>
        /// <param name="app">An instance of <see cref="IEndpointRouteBuilder"/></param>
        public void AddRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/mycelium/users", GetUsers)
                .WithName("getUsers")
                .WithSummary("Get users")
                .WithTags("Users");

            app.MapPost("/mycelium/users", CreateUser)
                .WithName("createUser")
                .WithSummary("Create user")
                .WithTags("Users");

            app.MapGet("/mycelium/users/{userId:guid}", GetUser)
                .WithName("getUser")
                .WithSummary("Get user")
                .WithTags("Users");

            app.MapDelete("/mycelium/users/{userId:guid}", DeleteUser)
                .WithName("deleteUser")
                .WithSummary("Delete user")
                .WithTags("Users");

            app.MapPatch("/mycelium/users/{userId:guid}", UpdateUser)
                .WithName("updateUser")
                .WithSummary("Update user")
                .WithTags("Users");

            app.MapGet("/mycelium/users/{userId:guid}/projects", GetUserProjects)
                .WithName("getUserProjects")
                .WithSummary("Get user projects")
                .WithTags("Users");
        }

        /// <summary>
        /// Handles <c>GET /mycelium/users</c>, the <c>getUsers</c> operation: Get users.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operations">The operations of the Users tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetUsers(HttpContext context, [FromServices] IUsersOperations operations, ILogger<UsersApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getUsers", logger, 200,
                cancellationToken => operations.GetUsersAsync(includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/users</c>, the <c>createUser</c> operation: Create user.
        /// </summary>
        /// <remarks>
        /// The body holds the user, their personal organization, its policy and the user&apos;s administrator membership of it, linked by client-assigned identifiers, and is created in one transaction.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="things">The request body, bound as a list of <see cref="IThing" />.</param>
        /// <param name="operations">The operations of the Users tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task CreateUser(HttpContext context, ThingsBody<IThing> things, [FromServices] IUsersOperations operations, ILogger<UsersApi> logger)
        {
            return HandleAsync(context, "createUser", logger, 201, things.Content,
                (content, cancellationToken) => operations.CreateUserAsync(content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/users/{userId}</c>, the <c>getUser</c> operation: Get user.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="operations">The operations of the Users tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetUser(HttpContext context, Guid userId, [FromServices] IUsersOperations operations, ILogger<UsersApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getUser", logger, 200,
                cancellationToken => operations.GetUserAsync(userId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/users/{userId}</c>, the <c>deleteUser</c> operation: Delete user.
        /// </summary>
        /// <remarks>
        /// Removes the identity from Keycloak and marks the user Deleted, keeping the record for the things that reference it. Refused when the user is the last administrator of an organization.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="operations">The operations of the Users tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeleteUser(HttpContext context, Guid userId, [FromServices] IUsersOperations operations, ILogger<UsersApi> logger)
        {
            return HandleNoContentAsync(context, "deleteUser", logger, 204,
                cancellationToken => operations.DeleteUserAsync(userId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/users/{userId}</c>, the <c>updateUser</c> operation: Update user.
        /// </summary>
        /// <remarks>
        /// Limited to the user name, the preferences and the platform status, because Keycloak owns the mail and the identifier.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="user">The request body, bound as a patch of an existing <see cref="User" />.</param>
        /// <param name="operations">The operations of the Users tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateUser(HttpContext context, Guid userId, ThingPatchBody<User> user, [FromServices] IUsersOperations operations, ILogger<UsersApi> logger)
        {
            return HandleAsync(context, "updateUser", logger, 200, user.Content,
                (content, cancellationToken) => operations.UpdateUserAsync(userId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/users/{userId}/projects</c>, the <c>getUserProjects</c> operation: Get user projects.
        /// </summary>
        /// <remarks>
        /// The projects the user is a member of, which is narrower than what visibility would let them open.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="userId">The identifier of the user.</param>
        /// <param name="operations">The operations of the Users tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetUserProjects(HttpContext context, Guid userId, [FromServices] IUsersOperations operations, ILogger<UsersApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getUserProjects", logger, 200,
                cancellationToken => operations.GetUserProjectsAsync(userId, includeReferenced, includeComposed, cancellationToken));
        }
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
