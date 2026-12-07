// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Http
{
    using System;

    using Carter;

    using Microsoft.AspNetCore.Authentication.JwtBearer;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;

    /// <summary>
    /// Registers the HTTP surface of the Functional Data Service: the Carter modules, the response negotiation, the exception handling and the JWT bearer
    /// authentication.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers the Carter modules of this assembly, replaces Carter's default response negotiation with the <see cref="JsonResponseNegotiator"/>, so that
            /// every payload is written as interface control document JSON, registers the <see cref="NegotiatedExceptionHandler"/> and registers the
            /// <c>bearerAuth</c> security scheme of the interface control document as the default JWT bearer authentication scheme.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is null.</exception>
            /// <remarks>
            /// The <see cref="JsonResponseNegotiator"/> writes through the Mycelium JSON serializer that <c>AddFunctionalDataAccess</c> registers.
            /// <para>
            /// The bearer scheme binds the <c>Authentication:Schemes:Bearer</c> configuration section (<c>Authority</c>, <c>ValidAudiences</c>,
            /// <c>ValidIssuer</c>), naming the identity provider the deployment is configured against. Only the <c>checkAccess</c> gate authenticates a
            /// request: the interface control document places authentication at the edge, so no other route requires it.
            /// </para>
            /// </remarks>
            public IServiceCollection AddFunctionalDataHttp()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddCarter();
                services.RemoveAll<IResponseNegotiator>();
                services.AddSingleton<IResponseNegotiator, JsonResponseNegotiator>();
                services.AddExceptionHandler<NegotiatedExceptionHandler>();
                services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

                return services;
            }
        }
    }
}
