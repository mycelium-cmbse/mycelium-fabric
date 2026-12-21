// ------------------------------------------------------------------------------------------------
//  <copyright file="SessionApi.cs" company="Starion Group S.A.">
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
    /// Provides the Session routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// The route registration and the request handlers are generated. Each generated handler binds the
    /// request and calls the hand-written implementation of the operations interface of the tag, which
    /// serves it; <see cref="ApiBase" /> writes the response. The handler of an operation that the interface
    /// control document marks as internal is hand-written on the companion partial.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class SessionApi : ApiBase, ICarterModule
    {
        /// <summary>
        /// Invoked at startup to add routes to the HTTP pipeline
        /// </summary>
        /// <remarks>Implementations of <see cref="ICarterModule"/> should not inject constructor dependencies. All dependencies should be supplied in the route <see cref="RequestDelegate"/></remarks>
        /// <param name="app">An instance of <see cref="IEndpointRouteBuilder"/></param>
        public void AddRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/mycelium/session", GetSession)
                .WithName("getSession")
                .WithSummary("Get session")
                .WithTags("Session");
        }

        /// <summary>
        /// Handles <c>GET /mycelium/session</c>, the <c>getSession</c> operation: Get session.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operations">The operations of the Session tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetSession(HttpContext context, [FromServices] ISessionOperations operations, ILogger<SessionApi> logger)
        {
            return HandleAsync(context, "getSession", logger, 200,
                cancellationToken => operations.GetSessionAsync(cancellationToken));
        }
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
