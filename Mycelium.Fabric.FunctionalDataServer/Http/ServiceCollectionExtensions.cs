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

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;

    /// <summary>
    /// Registers the HTTP surface of the Functional Data Service: the Carter modules, the response negotiation and the exception handling.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers the Carter modules of this assembly, replaces Carter's default response negotiation with the <see cref="JsonResponseNegotiator"/>, so that
            /// every payload is written as interface control document JSON, and registers the <see cref="NegotiatedExceptionHandler"/>.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is null.</exception>
            /// <remarks>
            /// The <see cref="JsonResponseNegotiator"/> writes through the Mycelium JSON serializer that <c>AddFunctionalDataAccess</c> registers.
            /// </remarks>
            public IServiceCollection AddFunctionalDataHttp()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddCarter();
                services.RemoveAll<IResponseNegotiator>();
                services.AddSingleton<IResponseNegotiator, JsonResponseNegotiator>();
                services.AddExceptionHandler<NegotiatedExceptionHandler>();

                return services;
            }
        }
    }
}
