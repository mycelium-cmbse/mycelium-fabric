// ------------------------------------------------------------------------------------------------
//  <copyright file="ProgramTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Tests
{
    using System;
    using System.Linq;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;

    using ModelContextProtocol.Client;
    using ModelContextProtocol.Protocol;
    using ModelContextProtocol.Server;

    using Mycelium.Fabric.Agent.Extensions;
    using Mycelium.Fabric.Agent.Hypha;
    using Mycelium.Fabric.Agent.Tests.TestHelpers;
    using Mycelium.Fabric.Mcp.Resources;

    [TestFixture]
    public class ProgramTestFixture
    {
        private static readonly string[] SettingFailures =
        [
            "The setting Hypha:Endpoint is required.",
            "The setting Hypha:Model is required.",
            "The setting Hypha:McpEndpoint is required.",
            "The setting Hypha:ContextSize must be larger than Hypha:ReservedTokens.",
            "The settings Hypha:FirstResponseTimeout, Hypha:SilenceTimeout and Hypha:ConversationIdleTimeout must be positive."
        ];

        [Test]
        public async Task VerifyMain()
        {
            using (var unconfiguredApplication = new WebApplicationFactory<HyphaOptions>())
            {
                Assert.That(() => unconfiguredApplication.Services, Throws.InstanceOf<InvalidOperationException>().With.Message.Contains(ServiceCollectionExtensions.ModelPathKey));
            }

            using (var wronglyConfiguredApplication = new AgentApplicationFactory())
            {
                using var applicationWithWrongSettings = wronglyConfiguredApplication.WithWebHostBuilder(builder => builder
                    .UseSetting("Hypha:Endpoint", string.Empty)
                    .UseSetting("Hypha:Model", " ")
                    .UseSetting("Hypha:McpEndpoint", string.Empty)
                    .UseSetting("Hypha:ContextSize", "100")
                    .UseSetting("Hypha:SilenceTimeout", "00:00:00"));

                // Every wrong setting is told at start, at once.
                Assert.That(() => applicationWithWrongSettings.Services, Throws.TypeOf<OptionsValidationException>().With.Property(nameof(OptionsValidationException.Failures)).EquivalentTo(SettingFailures));
            }

            using var application = new AgentApplicationFactory();
            await using var client = await application.CreateMcpClientAsync();

            var tools = await client.ListToolsAsync();
            var resources = await client.ListResourcesAsync();
            var registeredTools = application.Services.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool.Name).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(registeredTools, Does.Contain("sum_attribute").And.Contain("apply_changes"));
                Assert.That(tools.Select(tool => tool.Name), Is.EquivalentTo(registeredTools));
                Assert.That(resources.Select(resource => resource.Uri), Is.EquivalentTo([BatchReviewResource.Uri, TradeOffResource.Uri, ModelHealthResource.Uri, RequirementExtractionResource.Uri]));
            }
        }

        [Test]
        public async Task VerifyMainOnServerProject()
        {
            using var factory = new AgentApplicationFactory();

            using (var applicationWithoutProject = factory.WithWebHostBuilder(builder => builder
                       .UseSetting(ServiceCollectionExtensions.ServerKey, "https://fabric.example.com/")
                       .UseSetting(ServiceCollectionExtensions.ProjectKey, "satellite")))
            {
                // The server is preferred to the model file, and needs a project.
                Assert.That(() => applicationWithoutProject.Services, Throws.TypeOf<InvalidOperationException>().With.Message.Contains(ServiceCollectionExtensions.ProjectKey));
            }

            // Nothing listens on the discard port: the server cannot be reached.
            using var application = factory.WithWebHostBuilder(builder => builder
                .UseSetting(ServiceCollectionExtensions.ServerKey, "http://127.0.0.1:9/")
                .UseSetting(ServiceCollectionExtensions.ProjectKey, "0193b8a2-5f4e-7c1d-9a3b-2e6f8d4c1a70"));

            var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(application.Server.BaseAddress, Program.McpRoute) }, application.CreateClient(), ownsHttpClient: true);
            await using var client = await McpClient.CreateAsync(transport);

            var tools = await client.ListToolsAsync();
            var result = await client.CallToolAsync("get_model_overview");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(tools, Is.Not.Empty);
                Assert.That(result.IsError, Is.True);
                Assert.That(((TextContentBlock)result.Content[0]).Text, Does.Contain("The server http://127.0.0.1:9/ cannot be reached"));
            }
        }
    }
}
