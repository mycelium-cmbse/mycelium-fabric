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
    using System.CodeDom.Compiler;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Routing;

    /// <summary>
    /// Provides the Users routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// Only the route registration is generated. Each route is mapped onto a hand-written static handler of
    /// the same name declared on the companion partial. A Carter module carries no dependencies of its own:
    /// the handler receives whatever services it needs from dependency injection through minimal-API
    /// parameter binding, and reads query parameters from the request.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class UsersApi : ICarterModule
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
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
