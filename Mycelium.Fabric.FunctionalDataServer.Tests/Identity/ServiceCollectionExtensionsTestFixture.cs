// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Identity
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;

    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Identity;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceCollectionExtensionsTestFixture
    {
        [Test]
        public void VerifyAddFunctionalDataIdentity()
        {
            Assert.That(() => Mycelium.Fabric.FunctionalDataServer.Identity.ServiceCollectionExtensions.AddFunctionalDataIdentity(null),
                Throws.ArgumentNullException);

            var settings = new Dictionary<string, string>
            {
                ["Keycloak:BaseAddress"] = "http://keycloak.test/prefix",
                ["Keycloak:Realm"] = "test-realm",
                ["Keycloak:ClientId"] = "test-client",
                ["Keycloak:ClientSecret"] = "dummy-client-secret"
            };

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var services = new ServiceCollection();

            services.AddSingleton<IConfiguration>(configuration);

            Assert.That(services.AddFunctionalDataIdentity(), Is.SameAs(services));

            using (var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }))
            {
                var identityProviderClient = provider.GetRequiredService<IIdentityProviderClient>();
                var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(KeycloakIdentityProviderClient.HttpClientName);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(identityProviderClient, Is.TypeOf<KeycloakIdentityProviderClient>());
                    Assert.That(services.Single(descriptor => descriptor.ServiceType == typeof(IIdentityProviderClient)).Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                    Assert.That(httpClient.BaseAddress, Is.EqualTo(new Uri("http://keycloak.test/prefix/")));
                    Assert.That(httpClient.Timeout, Is.EqualTo(TimeSpan.FromSeconds(10)));
                }
            }

            configuration["Keycloak:BaseAddress"] = "http://keycloak.test/";
            configuration["Keycloak:TimeoutSeconds"] = "3";

            using (var provider = services.BuildServiceProvider())
            {
                var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(KeycloakIdentityProviderClient.HttpClientName);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(httpClient.BaseAddress, Is.EqualTo(new Uri("http://keycloak.test/")));
                    Assert.That(httpClient.Timeout, Is.EqualTo(TimeSpan.FromSeconds(3)));
                }
            }
        }
    }
}
