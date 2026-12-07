// ------------------------------------------------------------------------------------------------
//  <copyright file="McpAppToolTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Tests.Hypha
{
    using System;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.DependencyInjection;

    using ModelContextProtocol.Extensions.Apps;
    using ModelContextProtocol.Protocol;

    using Mycelium.Fabric.Agent.Hypha;
    using Mycelium.Fabric.Agent.Tests.TestHelpers;

    [TestFixture]
    public class McpAppToolTestFixture
    {
        [Test]
        public async Task VerifyInvokeAsync()
        {
            Assert.That(() => new McpAppTool(null), Throws.TypeOf<ArgumentNullException>());

            using var application = new AgentApplicationFactory();
            var toolbox = application.Services.GetRequiredService<IFabricToolbox>();

            await using var session = await toolbox.OpenAsync(new McpUiClientCapabilities { MimeTypes = [McpApps.HtmlMimeType] }, CancellationToken.None);
            var applyChanges = session.Tools.OfType<McpAppTool>().First(tool => tool.Name == "apply_changes");
            var changes = JsonSerializer.SerializeToElement(new[] { new { payload = new { type = "Package", name = "WaitingPackage" } } });

            var result = await applyChanges.InvokeAsync(new AIFunctionArguments { ["changes"] = changes });
            var textContent = result as TextContent;
            var toolResult = textContent?.RawRepresentation as CallToolResult;
            var token = toolResult?.StructuredContent?.GetProperty("preview").GetProperty("token").GetString();

            // The LLM reads the text that the server writes for it; the token that decides on the batch stays with the view.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(applyChanges.JsonSchema.GetRawText(), Does.Contain("\"changes\""));
                Assert.That(applyChanges.Description, Does.StartWith("Applies a batch of changes to the model"));
                Assert.That(textContent?.Text, Does.Contain("waits for the decision of the user"));
                Assert.That(token, Is.Not.Null.And.Not.Empty);
                Assert.That(JsonSerializer.Serialize(result, AIJsonUtilities.DefaultOptions), Does.Not.Contain(token));
            }

            // A failed call has no view: the LLM reads the whole result, with its error flag, as for a tool without app.
            var checkRequirements = session.Tools.OfType<McpAppTool>().First(tool => tool.Name == "check_requirements");
            var failure = await checkRequirements.InvokeAsync(new AIFunctionArguments { ["offset"] = -1 });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failure, Is.TypeOf<JsonElement>());
                Assert.That(failure is JsonElement { ValueKind: JsonValueKind.Object } element && element.GetProperty("isError").GetBoolean(), Is.True);
                Assert.That(failure?.ToString(), Does.Contain("The offset must be 0 or greater."));
            }
        }
    }
}
