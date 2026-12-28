// ------------------------------------------------------------------------------------------------
//  <copyright file="ProgramTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests
{
    using System;
    using System.Linq;

    using Carter;

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Hosting;

    using Mycelium.Fabric.FunctionalDataServer.Identity;
    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;

    using Npgsql;

    using NUnit.Framework;

    [TestFixture]
    public class ProgramTestFixture
    {
        private const string Secret = "sensitive-test-value";

        private const string ConnectionStringArgument = $"--ConnectionStrings:{FunctionalDataInitializer.ConnectionStringName}=";

        private const string ValidConnectionString = $"{ConnectionStringArgument}Host=localhost;Port=1;Database=mycelium_functional_data;Password={Secret}";

        private static readonly string[] RequiredKeycloakSettings = ["Keycloak:BaseAddress", "Keycloak:Realm", "Keycloak:ClientId", "Keycloak:ClientSecret"];

        [Test]
        public void VerifyCreateHost()
        {
            Assert.That(() => Program.CreateHost(null), Throws.ArgumentNullException);

            string[] blankValues = [string.Empty, " "];

            foreach (var blankConnectionString in blankValues)
            {
                Assert.That(() => Program.CreateHost([ConnectionStringArgument + blankConnectionString]),
                    Throws.TypeOf<InvalidOperationException>().With.Message.Contains($"'{FunctionalDataInitializer.ConnectionStringName}' connection string"));
            }

            Assert.That(() => Program.CreateHost([$"{ConnectionStringArgument}Host=localhost;Password={Secret};UnknownOption=value"]),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains($"'{FunctionalDataInitializer.ConnectionStringName}' connection string is malformed")
                    .And.InnerException.InstanceOf<ArgumentException>().And.InnerException.Message.Not.Contains(Secret));

            foreach (var rejectedSetting in RequiredKeycloakSettings)
            {
                string[] otherArguments = [ValidConnectionString, .. RequiredKeycloakSettings.Where(setting => setting != rejectedSetting).Select(KeycloakArgument)];

                Assert.That(() => Program.CreateHost(otherArguments),
                    Throws.TypeOf<InvalidOperationException>().With.Message.Contains($"'{rejectedSetting}'").And.Message.Not.Contains(Secret));

                foreach (var blankValue in blankValues)
                {
                    Assert.That(() => Program.CreateHost([.. otherArguments, $"--{rejectedSetting}={blankValue}"]),
                        Throws.TypeOf<InvalidOperationException>().With.Message.Contains($"'{rejectedSetting}'").And.Message.Not.Contains(Secret));
                }
            }

            NpgsqlDataSource dataSource;

            using (var host = Program.CreateHost([ValidConnectionString, .. RequiredKeycloakSettings.Select(KeycloakArgument)]))
            {
                dataSource = host.Services.GetService<NpgsqlDataSource>();

                using var scope = host.Services.CreateScope();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(dataSource, Is.Not.Null);
                    Assert.That(host.Services.GetService<IFunctionalDataInitializer>(), Is.TypeOf<FunctionalDataInitializer>());
                    Assert.That(host.Services.GetServices<IHostedService>().OfType<FunctionalDataInitializationService>().ToList(), Has.Count.EqualTo(1));
                    Assert.That(scope.ServiceProvider.GetService<IDao<IUser>>(), Is.TypeOf<UserDao>());
                    Assert.That(scope.ServiceProvider.GetService<IActingUserSetter>(), Is.TypeOf<ManagedValueProvider>());
                    Assert.That(host.Services.GetService<IResponseNegotiator>(), Is.TypeOf<JsonResponseNegotiator>());
                    Assert.That(host.Services.GetServices<ICarterModule>().ToList(), Has.Count.EqualTo(7));
                    Assert.That(scope.ServiceProvider.GetService<IOrganizationsOperations>(), Is.TypeOf<OrganizationsOperations>());
                    Assert.That(host.Services.GetService<IIdentityProviderClient>(), Is.TypeOf<KeycloakIdentityProviderClient>());
                }
            }

            Assert.That(dataSource.OpenConnection, Throws.TypeOf<ObjectDisposedException>());
        }

        private static string KeycloakArgument(string setting)
        {
            return $"--{setting}={Secret}";
        }
    }
}
