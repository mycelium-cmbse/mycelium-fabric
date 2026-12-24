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
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;

    /// <summary>
    /// Registers the HTTP surface of the Functional Data Service: the Carter modules, the response negotiation, the exception handling, the JWT bearer
    /// authentication and the authorization policy requiring it, the request body reading and patching, and the operations the modules call.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers the Carter modules of this assembly, replaces Carter's default response negotiation with the <see cref="JsonResponseNegotiator"/>, so that
            /// every payload is written as interface control document JSON, registers the <see cref="NegotiatedExceptionHandler"/> and registers the
            /// <c>bearerAuth</c> security scheme of the interface control document as the default JWT bearer authentication scheme, with a fallback
            /// authorization policy requiring a user it authenticates. Registers, as singletons since they are stateless, <see cref="RequestBodyReader"/>
            /// under <see cref="IRequestBodyReader"/> and <see cref="ThingPatcher"/> under <see cref="IThingPatcher"/>; and, as scoped since they hold
            /// scoped services, the operations class of each tag under its <c>I&lt;Tag&gt;Operations</c> interface.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is null.</exception>
            /// <remarks>
            /// The <see cref="JsonResponseNegotiator"/> writes through the Mycelium JSON serializer that <c>AddFunctionalDataAccess</c> registers.
            /// <para>
            /// The bearer scheme binds the <c>Authentication:Schemes:Bearer</c> configuration section (<c>Authority</c>, <c>ValidAudiences</c>,
            /// <c>ValidIssuer</c>), naming the identity provider the deployment is configured against. The interface control document (Mycelium Functional
            /// Data Service ICD 0.4.2) requires the token to be validated by this service on every request, so the fallback policy applies to every route
            /// that declares no policy of its own — all of them — and the framework answers <c>401</c> to a request without a valid token before any
            /// handler runs. The principal keeps the claim types of the token, so that <see cref="ApiBase"/> reads its subject under <c>sub</c>.
            /// </para>
            /// </remarks>
            public IServiceCollection AddFunctionalDataHttp()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddCarter();
                services.RemoveAll<IResponseNegotiator>();
                services.AddSingleton<IResponseNegotiator, JsonResponseNegotiator>();
                services.AddExceptionHandler<NegotiatedExceptionHandler>();
                services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options => options.MapInboundClaims = false);

                services.AddAuthorizationBuilder()
                    .SetFallbackPolicy(new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser().Build());

                services.AddSingleton<IRequestBodyReader, RequestBodyReader>();
                services.AddSingleton<IThingPatcher, ThingPatcher>();
                services.AddScoped<IInvitationsOperations, InvitationsOperations>();
                services.AddScoped<IOrganizationsOperations, OrganizationsOperations>();
                services.AddScoped<IProjectsOperations, ProjectsOperations>();
                services.AddScoped<IReviewsOperations, ReviewsOperations>();
                services.AddScoped<ISessionOperations, SessionOperations>();
                services.AddScoped<IUsersOperations, UsersOperations>();

                return services;
            }
        }
    }
}
