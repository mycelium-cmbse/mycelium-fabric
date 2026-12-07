// ------------------------------------------------------------------------------------------------
//  <copyright file="FabricToolboxTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Tests.Hypha
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using ModelContextProtocol.Extensions.Apps;
    using ModelContextProtocol.Protocol;
    using ModelContextProtocol.Server;

    using Moq;

    using Mycelium.Fabric.Mcp.Resources;

    using Mycelium.Fabric.Agent.Hypha;
    using Mycelium.Fabric.Agent.Tests.TestHelpers;

    [TestFixture]
    public class FabricToolboxTestFixture
    {
        private static readonly string[] ToolsOfTheViews = ["decide_batch", "explore_trade_off", "import_requirements", "save_requirement_list"];

        [Test]
        public async Task VerifyOpenAsync()
        {
            var httpClientFactory = new Mock<IHttpClientFactory>();
            var loggerFactory = new Mock<ILoggerFactory>();
            var options = Options.Create(new HyphaOptions());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new FabricToolbox(null, options, loggerFactory.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new FabricToolbox(httpClientFactory.Object, null, loggerFactory.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new FabricToolbox(httpClientFactory.Object, options, null), Throws.TypeOf<ArgumentNullException>());
            }

            using var application = new AgentApplicationFactory();
            var registeredTools = application.Services.GetServices<McpServerTool>().Select(tool => tool.ProtocolTool.Name).ToList();

            var toolbox = application.Services.GetRequiredService<IFabricToolbox>();

            await using var session = await toolbox.OpenAsync(null, CancellationToken.None);

            var appResourceUris = new Dictionary<string, string>
            {
                ["apply_changes"] = BatchReviewResource.Uri,
                ["check_requirements"] = ModelHealthResource.Uri,
                ["propose_requirements"] = RequirementExtractionResource.Uri,
                ["solve_trade_off"] = TradeOffResource.Uri
            };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(registeredTools, Is.SupersetOf(ToolsOfTheViews));
                Assert.That(session.Tools.Select(tool => tool.Name), Is.EquivalentTo(registeredTools.Except(ToolsOfTheViews)));
                Assert.That(session.AppResourceUris, Is.EquivalentTo(appResourceUris));
                Assert.That(session.Tools.OfType<McpAppTool>().Select(tool => tool.Name), Is.EquivalentTo(appResourceUris.Keys));
            }

            // Without the MCP Apps capability the server applies a batch at once; with it, the batch waits for the user.
            var applied = await CallAsync(session, "apply_changes", NewPackage("AppliedPackage"));

            await using var appSession = await toolbox.OpenAsync(new McpUiClientCapabilities { MimeTypes = [McpApps.HtmlMimeType] }, CancellationToken.None);
            var waiting = await CallAsync(appSession, "apply_changes", NewPackage("WaitingPackage"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(applied?.ToString(), Does.Contain("\"applied\":true"));
                Assert.That(waiting?.ToString(), Does.Contain("waits for the decision of the user"));
                Assert.That((waiting as AIContent)?.RawRepresentation, Is.TypeOf<CallToolResult>().With.Property(nameof(CallToolResult.StructuredContent)).Not.Null);
                Assert.That(appSession.Tools.Select(tool => tool.Name), Is.EquivalentTo(session.Tools.Select(tool => tool.Name)));
            }
        }

        private static async Task<object> CallAsync(FabricToolSession session, string toolName, JsonElement changes)
        {
            var tool = session.Tools.OfType<AIFunction>().First(function => function.Name == toolName);

            return await tool.InvokeAsync(new AIFunctionArguments { ["changes"] = changes });
        }

        private static JsonElement NewPackage(string name) => JsonSerializer.SerializeToElement(new[] { new { payload = new { type = "Package", name } } });
    }
}
