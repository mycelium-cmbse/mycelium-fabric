// ------------------------------------------------------------------------------------------------
//  <copyright file="Program.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.AppHost
{
    using System.Diagnostics.CodeAnalysis;

    using Aspire.Hosting;
    using Aspire.Hosting.ApplicationModel;

    using Microsoft.Extensions.Configuration;

    /// <summary>
    /// Defines and runs the services required by Mycelium Fabric.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public static class Program
    {
        /// <summary>
        /// The name of the Keycloak realm that the realm file declares.
        /// </summary>
        private const string RealmName = "mycelium";

        /// <summary>
        /// The identifier of the confidential client of the Functional Data Server, which is also the audience of the tokens it accepts.
        /// </summary>
        private const string FunctionalDataClientId = "fabric-functional-data";

        /// <summary>
        /// Builds the local Aspire resource model and runs the application until host shutdown.
        /// </summary>
        /// <param name="args">The command-line arguments forwarded to the Aspire application builder.</param>
        /// <exception cref="System.ArgumentNullException">
        /// <paramref name="args"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="DistributedApplicationException">
        /// The Aspire operation or resource model configuration is invalid.
        /// </exception>
        /// <exception cref="System.InvalidOperationException">
        /// The host cannot be constructed from its configuration and registered services.
        /// </exception>
        /// <exception cref="System.AggregateException">
        /// The asynchronous application run fails and its exception is propagated by the synchronous host runner.
        /// </exception>
        public static void Main(string[] args)
        {
            var builder = DistributedApplication.CreateBuilder(args);
            var volumeName = builder.Configuration["FunctionalData:VolumeName"] ?? "mycelium-fabric-functionaldata-pg18";

            var postgres = builder.AddPostgres("postgres").WithImageTag("18.6").WithDataVolume(volumeName);

            var functionalData = postgres.AddDatabase("functionaldata", "mycelium_functional_data");

            var concurrentServerVolumeName = builder.Configuration["ConcurrentServerData:VolumeName"] ?? "mycelium-fabric-concurrent_server-pg18";

            var concurrentServerPostgres = builder.AddPostgres("concurrent-server-postgres")
                .WithImageTag("18.6")
                .WithArgs("-c", "max_locks_per_transaction=4096")
                .WithDataVolume(concurrentServerVolumeName);

            var concurrentServerData = concurrentServerPostgres.AddDatabase("concurrentserverdata", "mycelium_concurrent_server");

            builder.AddProject<Projects.Mycelium_Fabric_ConcurrentServer>("concurrent-server")
                .WithHttpEndpoint()
                .WithReference(concurrentServerData)
                .WaitFor(concurrentServerData, WaitBehavior.WaitOnResourceUnavailable);

            // Keycloak substitutes the value textually into a JSON string of the realm file: it must hold no special character.
            var keycloakClientSecret = builder.AddParameter(
                "keycloak-functional-data-client-secret",
                new GenerateParameterDefault { MinLength = 32, Special = false },
                secret: true,
                persist: true);

            var keycloakPort = builder.Configuration.GetValue("Keycloak:Port", 8080);
            var keycloakVolumeName = builder.Configuration["Keycloak:VolumeName"] ?? "mycelium-fabric-keycloak";

            var keycloak = builder.AddKeycloak("keycloak", keycloakPort)
                .WithImageTag("26.8.4")
                .WithoutHttpsCertificate()
                .WithDataVolume(keycloakVolumeName)
                .WithRealmImport("../docker/keycloak/mycelium-realm.json")
                .WithContainerFiles("/opt/keycloak/themes", "../docker/keycloak/themes")
                .WithEnvironment("FABRIC_FUNCTIONAL_DATA_CLIENT_SECRET", keycloakClientSecret);

            builder.AddProject<Projects.Mycelium_Fabric_FunctionalDataServer>("functional-data-server")
                .WithHttpEndpoint()
                .WithReference(functionalData)
                .WithKeycloakSettings(keycloak, keycloakClientSecret)
                .WaitFor(functionalData, WaitBehavior.WaitOnResourceUnavailable)
                .WaitFor(keycloak, WaitBehavior.WaitOnResourceUnavailable);

            // The model of the Fabric MCP server is a JSON file until the MCP server reads the Concurrent Server: without one,
            // the agent is left out, so that it does not show as failed to those who do not work on it.
            var agentModelPath = builder.Configuration["FabricAgent:ModelPath"];

            if (!string.IsNullOrWhiteSpace(agentModelPath))
            {
                var fabricAgent = builder.AddProject<Projects.Mycelium_Fabric_Agent>("fabric-agent").WithEnvironment("FabricMcp__ModelPath", agentModelPath);

                fabricAgent.WithEnvironment("Hypha__McpEndpoint", ReferenceExpression.Create($"{fabricAgent.GetEndpoint("http")}/mcp"));
            }

            builder.Build().Run();
        }

        /// <param name="project">The project that receives the settings.</param>
        extension(IResourceBuilder<ProjectResource> project)
        {
            /// <summary>
            /// Delivers the identity settings and the bearer token settings of the Keycloak realm to a project.
            /// </summary>
            /// <param name="keycloak">The Keycloak resource whose address the settings name.</param>
            /// <param name="clientSecret">The secret of the confidential client the project signs in as.</param>
            /// <returns>The project, for chaining.</returns>
            private IResourceBuilder<ProjectResource> WithKeycloakSettings(IResourceBuilder<KeycloakResource> keycloak, IResourceBuilder<ParameterResource> clientSecret)
            {
                var keycloakEndpoint = keycloak.GetEndpoint("http");
                var realmAddress = ReferenceExpression.Create($"{keycloakEndpoint}/realms/{RealmName}");

                return project
                    .WithEnvironment("Keycloak__BaseAddress", keycloakEndpoint)
                    .WithEnvironment("Keycloak__Realm", RealmName)
                    .WithEnvironment("Keycloak__ClientId", FunctionalDataClientId)
                    .WithEnvironment("Keycloak__ClientSecret", clientSecret)
                    .WithEnvironment("Authentication__Schemes__Bearer__Authority", realmAddress)
                    .WithEnvironment("Authentication__Schemes__Bearer__ValidIssuer", realmAddress)
                    .WithEnvironment("Authentication__Schemes__Bearer__ValidAudiences__0", FunctionalDataClientId)
                    .WithEnvironment("Authentication__Schemes__Bearer__RequireHttpsMetadata", "false");
            }
        }
    }
}
