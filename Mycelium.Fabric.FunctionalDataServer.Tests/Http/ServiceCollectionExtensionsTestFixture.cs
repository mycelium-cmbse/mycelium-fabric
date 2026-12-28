// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Http
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using Carter;

    using Microsoft.AspNetCore.Authentication;
    using Microsoft.AspNetCore.Authentication.JwtBearer;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Authorization.Infrastructure;
    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceCollectionExtensionsTestFixture
    {
        [Test]
        public void VerifyAddFunctionalDataHttp()
        {
            Assert.That(() => ((IServiceCollection)null).AddFunctionalDataHttp(), Throws.TypeOf<ArgumentNullException>());

            var services = new ServiceCollection();

            Assert.That(services.AddFunctionalDataHttp(), Is.SameAs(services));

            var moduleTypes = typeof(ApiBase).Assembly.GetTypes().Where(type => typeof(ICarterModule).IsAssignableFrom(type) && !type.IsAbstract).ToList();

            using var serviceProvider = services.BuildServiceProvider();

            var authentication = serviceProvider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;

            var fallbackPolicy = serviceProvider.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;

            using (Assert.EnterMultipleScope())
            {
                // Carter's own negotiator is replaced, so a single negotiator writes every payload.
                Assert.That(services.Where(descriptor => descriptor.ServiceType == typeof(IResponseNegotiator)).Select(descriptor => descriptor.ImplementationType),
                    Is.EqualTo([typeof(JsonResponseNegotiator)]));

                Assert.That(services.Count(descriptor => descriptor.ServiceType == typeof(IExceptionHandler) && descriptor.ImplementationType == typeof(NegotiatedExceptionHandler)),
                    Is.EqualTo(1));

                // The bearerAuth scheme of the interface control document is the default, and the only one.
                Assert.That(authentication.DefaultScheme, Is.EqualTo(JwtBearerDefaults.AuthenticationScheme));
                Assert.That(authentication.Schemes.Select(scheme => scheme.HandlerType), Is.EqualTo([typeof(JwtBearerHandler)]));

                // Every route without a policy of its own requires a user the bearer scheme authenticates.
                Assert.That(fallbackPolicy.AuthenticationSchemes, Is.EqualTo([JwtBearerDefaults.AuthenticationScheme]));
                Assert.That(fallbackPolicy.Requirements.Select(requirement => requirement.GetType()), Is.EqualTo([typeof(DenyAnonymousAuthorizationRequirement)]));

                Assert.That(moduleTypes, Has.Count.EqualTo(7));
                Assert.That(moduleTypes, Is.SubsetOf(services.Where(descriptor => descriptor.ServiceType == typeof(ICarterModule)).Select(descriptor => descriptor.ImplementationType)));

                // The request body reader and the patcher are stateless singletons; the operations, which hold scoped services, are scoped.
                Assert.That(Registration<IRequestBodyReader>(services), Is.EqualTo((typeof(RequestBodyReader), ServiceLifetime.Singleton)));
                Assert.That(Registration<IThingPatcher>(services), Is.EqualTo((typeof(ThingPatcher), ServiceLifetime.Singleton)));
                Assert.That(Registration<IInvitationsOperations>(services), Is.EqualTo((typeof(InvitationsOperations), ServiceLifetime.Scoped)));
                Assert.That(Registration<IOrganizationsOperations>(services), Is.EqualTo((typeof(OrganizationsOperations), ServiceLifetime.Scoped)));
                Assert.That(Registration<IProjectsOperations>(services), Is.EqualTo((typeof(ProjectsOperations), ServiceLifetime.Scoped)));
                Assert.That(Registration<IReviewsOperations>(services), Is.EqualTo((typeof(ReviewsOperations), ServiceLifetime.Scoped)));
                Assert.That(Registration<ISessionOperations>(services), Is.EqualTo((typeof(SessionOperations), ServiceLifetime.Scoped)));
                Assert.That(Registration<IUsersOperations>(services), Is.EqualTo((typeof(UsersOperations), ServiceLifetime.Scoped)));
            }

            var settings = new Dictionary<string, string>
            {
                ["Authentication:Schemes:Bearer:Authority"] = "https://identity.test/realms/test-realm",
                ["Authentication:Schemes:Bearer:ValidIssuer"] = "https://issuer.test/realms/test-realm",
                ["Authentication:Schemes:Bearer:ValidAudiences:0"] = "test-audience"
            };

            var bearer = BearerOptions(settings);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bearer.Authority, Is.EqualTo("https://identity.test/realms/test-realm"));
                Assert.That(bearer.TokenValidationParameters.ValidateIssuer, Is.True);
                Assert.That(bearer.TokenValidationParameters.ValidIssuer, Is.EqualTo("https://issuer.test/realms/test-realm"));
                Assert.That(bearer.TokenValidationParameters.ValidateAudience, Is.True);
                Assert.That(bearer.TokenValidationParameters.ValidAudiences, Is.EqualTo(["test-audience"]));
                Assert.That(bearer.RequireHttpsMetadata, Is.True);
                Assert.That(bearer.MapInboundClaims, Is.False);
            }

            settings["Authentication:Schemes:Bearer:Authority"] = "http://identity.test/realms/test-realm";
            settings["Authentication:Schemes:Bearer:RequireHttpsMetadata"] = "false";

            bearer = BearerOptions(settings);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bearer.Authority, Is.EqualTo("http://identity.test/realms/test-realm"));
                Assert.That(bearer.RequireHttpsMetadata, Is.False);
            }
        }

        private static JwtBearerOptions BearerOptions(Dictionary<string, string> settings)
        {
            var services = new ServiceCollection();

            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
            services.AddFunctionalDataHttp();

            using var serviceProvider = services.BuildServiceProvider();

            return serviceProvider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);
        }

        private static (Type ImplementationType, ServiceLifetime Lifetime) Registration<TService>(ServiceCollection services)
        {
            var descriptor = services.Single(descriptor => descriptor.ServiceType == typeof(TService));

            return (descriptor.ImplementationType, descriptor.Lifetime);
        }
    }
}
