// ------------------------------------------------------------------------------------------------
//  <copyright file="KeycloakTestHost.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Identity.Integration
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Identity;
    using Mycelium.Fabric.Testing;

    using NUnit.Framework;

    [SetUpFixture]
    public class KeycloakTestHost
    {
        public const string Realm = "mycelium";

        private static readonly string ClientSecret = Guid.NewGuid().ToString("N");

        private KeycloakContainerHost containerHost;

        public static string BaseAddress { get; private set; }

        [OneTimeSetUp]
        public async Task StartAsync()
        {
            var realmFilePath = Path.Combine(TestContext.CurrentContext.TestDirectory, "docker", "keycloak", "mycelium-realm.json");

            this.containerHost = new KeycloakContainerHost(realmFilePath, new Dictionary<string, string> { ["FABRIC_FUNCTIONAL_DATA_CLIENT_SECRET"] = ClientSecret });

            await this.containerHost.StartAsync(CancellationToken.None);

            BaseAddress = this.containerHost.BaseAddress;
        }

        [OneTimeTearDown]
        public async Task StopAsync()
        {
            if (this.containerHost != null)
            {
                await this.containerHost.DisposeAsync();
            }
        }

        public static ServiceProvider CreateServiceProvider()
        {
            var settings = new Dictionary<string, string>
            {
                ["Keycloak:BaseAddress"] = BaseAddress,
                ["Keycloak:Realm"] = Realm,
                ["Keycloak:ClientId"] = "fabric-functional-data",
                ["Keycloak:ClientSecret"] = ClientSecret
            };

            var services = new ServiceCollection();

            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
            services.AddFunctionalDataIdentity();

            return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        }
    }
}
