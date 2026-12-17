// ------------------------------------------------------------------------------------------------
//  <copyright file="HyphaApiTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Tests.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.Logging;

    using Moq;

    using Mycelium.Fabric.Agent.Modules;
    using Mycelium.Fabric.Agent.Tests.TestHelpers;
    using Mycelium.Fabric.Mcp.Resources;

    [TestFixture]
    public class HyphaApiTestFixture
    {
        private const string SatelliteId = "5d06ef4d-4489-500c-e94f-a8cf563d3fc1";

        private const string Conversation = "user-1:project-1";

        private static readonly object ShowsApps = new { mcpApps = new { mimeTypes = new[] { "text/html;profile=mcp-app" } } };

        private static readonly object ShowsPlainHtml = new { mcpApps = new { mimeTypes = new[] { "text/html" } } };

        [Test]
        public void VerifyAddRoutes()
        {
            Assert.That(() => new HyphaApi().AddRoutes(null), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyRunAgent()
        {
            using var application = new AgentApplicationFactory();
            using var client = application.CreateClient();

            using var notJson = await client.PostAsync(HyphaApi.RunRoute, new StringContent("not json", Encoding.UTF8, "application/json"));
            using var withoutThread = await PostRunAsync(client, " ", "run-1", "Hello.");
            using var withoutMessage = await PostRunAsync(client, Conversation, "run-1", null);
            using var withoutMessages = await client.PostAsync(HyphaApi.RunRoute, new StringContent("""{"threadId":"thread-1","runId":"run-1"}""", Encoding.UTF8, "application/json"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notJson.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(await withoutThread.Content.ReadAsStringAsync(), Is.EqualTo("The run has no threadId."));
                Assert.That(await withoutMessage.Content.ReadAsStringAsync(), Is.EqualTo("The run has no message of the user."));
                Assert.That(withoutMessages.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(await withoutMessages.Content.ReadAsStringAsync(), Is.EqualTo("The run has no message of the user."));
                Assert.That(application.ApiLogger.LatestRecord.Level, Is.EqualTo(LogLevel.Warning));
            }

            application.ChatClient.SetupAnswers(
                ChatClientMockExtensions.ToolCall("call-1", "sum_attribute", new Dictionary<string, object> { ["elementId"] = SatelliteId, ["attributeName"] = "mass" }),
                ChatClientMockExtensions.Text("The mass is ", "known."));

            using var answered = await PostRunAsync(client, Conversation, "run-2", "Give me the mass of the satellite.");
            var events = await ReadEventsAsync(answered);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(answered.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/event-stream"));
                Assert.That(events[0], Is.EqualTo("RUN_STARTED"));
                Assert.That(events[^1], Is.EqualTo("RUN_FINISHED"));
                Assert.That(events, Does.Contain("TOOL_CALL_START").And.Contain("TOOL_CALL_RESULT").And.Contain("TEXT_MESSAGE_CONTENT"));
                Assert.That(events.IndexOf("TOOL_CALL_RESULT"), Is.LessThan(events.IndexOf("TEXT_MESSAGE_CONTENT")));
                Assert.That(events, Does.Not.Contain("ACTIVITY_SNAPSHOT"));
                Assert.That(application.ApiLogger.LatestRecord.Level, Is.EqualTo(LogLevel.Information));
                Assert.That(application.ApiLogger.LatestRecord.Message, Does.Contain("run-2"));
            }

            application.ChatClient.SetupAnswers(
                ChatClientMockExtensions.ToolCall("call-2", "check_requirements", new Dictionary<string, object> { ["status"] = "NotSatisfied" }),
                ChatClientMockExtensions.Text("Two requirements are not satisfied."));

            using var withApp = await PostRunAsync(client, Conversation, "run-3", "Which requirements are not satisfied?", ShowsApps);
            var appEvents = await ReadEventDocumentsAsync(withApp);
            var appEventTypes = appEvents.Select(document => document.RootElement.GetProperty("type").GetString()).ToList();
            var resultIndex = appEventTypes.IndexOf("TOOL_CALL_RESULT");
            var activity = appEvents[resultIndex + 1].RootElement;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(appEventTypes.Count(type => type == "ACTIVITY_SNAPSHOT"), Is.EqualTo(1));
                Assert.That(activity.GetProperty("type").GetString(), Is.EqualTo("ACTIVITY_SNAPSHOT"));
                Assert.That(activity.GetProperty("activityType").GetString(), Is.EqualTo(HyphaApi.McpAppsActivityType));
                Assert.That(activity.GetProperty("replace").GetBoolean(), Is.True);
                Assert.That(activity.GetProperty("content").GetProperty("resourceUri").GetString(), Is.EqualTo(ModelHealthResource.Uri));
                Assert.That(activity.GetProperty("content").GetProperty("toolInput").GetProperty("status").GetString(), Is.EqualTo("NotSatisfied"));
                Assert.That(activity.GetProperty("content").GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString(), Does.Contain("notSatisfiedCount"));
                Assert.That(activity.GetProperty("content").GetProperty("serverId").GetString(), Is.EqualTo("fabric"));
                Assert.That(appEventTypes[^1], Is.EqualTo("RUN_FINISHED"));
            }

            application.ChatClient.Setup(chatClient => chatClient.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .Throws(new HttpRequestException("No connection could be made to the LLM."));

            using var failed = await PostRunAsync(client, Conversation, "run-4", "Hello.");
            var failedEvents = await ReadEventsAsync(failed);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failedEvents[^1], Is.EqualTo("RUN_ERROR"));
                Assert.That(await LastEventMessageAsync(failed), Does.Contain("No connection could be made to the LLM."));
                Assert.That(application.ApiLogger.Collector.GetSnapshot().Select(record => record.Level), Does.Contain(LogLevel.Error));
            }
        }

        [Test]
        public async Task RunAgent_WithAClientThatShowsTheApps_LetsTheUserDecideOnTheBatch()
        {
            using var application = new AgentApplicationFactory();
            using var client = application.CreateClient();

            var calls = application.ChatClient.SetupAnswers(
                ChatClientMockExtensions.ToolCall("call-1", "apply_changes", new Dictionary<string, object> { ["changes"] = NewPackage("WaitingPackage") }),
                ChatClientMockExtensions.ToolCall("call-2", "apply_changes", new Dictionary<string, object> { ["changes"] = NewPackage("AppliedPackage") }),
                ChatClientMockExtensions.Text("The batch is applied."),
                ChatClientMockExtensions.ToolCall("call-3", "apply_changes", new Dictionary<string, object> { ["changes"] = NewPackage("AlsoAppliedPackage") }),
                ChatClientMockExtensions.Text("This batch is applied too."));

            // The client shows the apps: the batch waits, and its app holds the preview with the token that decides on it. The
            // view ends the answer: the LLM reads the result with the next message.
            using var waiting = await PostRunAsync(client, Conversation, "run-1", "Add a package.", ShowsApps);
            var waitingResult = await ReadAppResultAsync(waiting);
            var preview = waitingResult.GetProperty("structuredContent").GetProperty("preview");
            var token = preview.GetProperty("token").GetString();
            var callsAfterTheView = calls.Count;

            await using var view = await application.CreateMcpClientAsync();
            var decision = await view.CallToolAsync("decide_batch", new Dictionary<string, object>
            {
                ["batchId"] = preview.GetProperty("batchId").GetString(),
                ["token"] = token,
                ["apply"] = true
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(waitingResult.GetProperty("structuredContent").GetProperty("status").GetString(), Is.EqualTo("Pending"));
                Assert.That(waitingResult.GetProperty("content")[0].GetProperty("text").GetString(), Does.Contain("waits for the decision of the user"));
                Assert.That(callsAfterTheView, Is.EqualTo(1));
                Assert.That(decision.StructuredContent?.GetProperty("status").GetString(), Is.EqualTo("Applied"));
            }

            // A capability that is not one, or that does not name the HTML apps as the server asks, is left out with a warning
            // that names the run but not what the client sent: as for a client without apps, the batch is applied at once and no
            // app comes.
            using var applied = await PostRunAsync(client, Conversation, "run-2", "Add another package.", new { mcpApps = "yes" });
            var appliedEvents = await ReadEventsAsync(applied);
            var resultForLlm = calls[1].Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Single();
            var resultsForLlm = calls[2].Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().ToList();

            using var alsoApplied = await PostRunAsync(client, Conversation, "run-3", "Add a third package.", ShowsPlainHtml);
            var alsoAppliedEvents = await ReadEventsAsync(alsoApplied);
            var alsoResultsForLlm = calls[4].Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().ToList();
            var warnings = application.ApiLogger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Warning).Select(record => record.Message).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(resultForLlm.CallId, Is.EqualTo("call-1"));
                Assert.That(JsonSerializer.Serialize(resultForLlm.Result, AIJsonUtilities.DefaultOptions), Does.Contain("waits for the decision of the user").And.Not.Contain(token));
                Assert.That(appliedEvents, Does.Contain("TOOL_CALL_RESULT").And.Not.Contain("ACTIVITY_SNAPSHOT"));
                Assert.That(resultsForLlm[^1].Result?.ToString(), Does.Contain("\"applied\":true"));
                Assert.That(alsoAppliedEvents, Does.Contain("TOOL_CALL_RESULT").And.Not.Contain("ACTIVITY_SNAPSHOT"));
                Assert.That(alsoResultsForLlm[^1].Result?.ToString(), Does.Contain("\"applied\":true"));
                Assert.That(warnings, Has.Count.EqualTo(2));
                Assert.That(warnings[0], Does.Contain("run-2").And.Not.Contain("yes"));
                Assert.That(warnings[1], Does.Contain("run-3"));
            }
        }

        [Test]
        public async Task VerifyGetThread()
        {
            using var application = new AgentApplicationFactory();
            using var client = application.CreateClient();
            var threadRoute = HyphaApi.ThreadRoute.Replace("{threadId}", Uri.EscapeDataString(Conversation), StringComparison.Ordinal);

            Assert.That(await client.GetStringAsync(threadRoute), Is.EqualTo("[]"));

            application.ChatClient.SetupAnswers(ChatClientMockExtensions.Text("I am Hypha."));

            using var answered = await PostRunAsync(client, Conversation, "run-1", "Who are you?");
            await ReadEventsAsync(answered);

            using var thread = JsonDocument.Parse(await client.GetStringAsync(threadRoute));
            var messages = thread.RootElement.EnumerateArray().ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(messages.Select(message => message.GetProperty("role").GetString()), Is.EqualTo(["user", "assistant"]));
                Assert.That(messages[^1].GetProperty("content").GetString(), Is.EqualTo("I am Hypha."));
            }

            var reasonedAnswer = Guid.NewGuid().ToString();
            List<ChatResponseUpdate> reasoningThenText =
            [
                new ChatResponseUpdate(ChatRole.Assistant, [new TextReasoningContent("The user asks ")]) { MessageId = reasonedAnswer },
                new ChatResponseUpdate(ChatRole.Assistant, [new TextReasoningContent("for the mass.")]) { MessageId = reasonedAnswer },
                new ChatResponseUpdate(ChatRole.Assistant, "125.8 kg.") { MessageId = reasonedAnswer }
            ];
            application.ChatClient.SetupAnswers(reasoningThenText);

            using var reasoned = await PostRunAsync(client, Conversation, "run-2", "Give me the mass.");
            var reasonedEvents = await ReadEventsAsync(reasoned);

            using var reasonedThread = JsonDocument.Parse(await client.GetStringAsync(threadRoute));
            var reasonedMessages = reasonedThread.RootElement.EnumerateArray().ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reasonedEvents, Does.Contain("REASONING_MESSAGE_CONTENT"));
                Assert.That(reasonedMessages.Select(message => message.GetProperty("role").GetString()), Is.EqualTo(["user", "assistant", "user", "reasoning", "assistant"]));
                Assert.That(reasonedMessages[3].GetProperty("content").GetString(), Is.EqualTo("The user asks for the mass."));
                Assert.That(reasonedMessages[4].GetProperty("content").GetString(), Is.EqualTo("125.8 kg."));
            }
        }

        private static Task<HttpResponseMessage> PostRunAsync(HttpClient client, string threadId, string runId, string text, object forwardedProps = null)
        {
            object[] messages = text is null ? [] : [new { id = "message-1", role = "user", content = text }];
            var input = new
            {
                threadId,
                runId,
                messages,
                tools = Array.Empty<object>(),
                context = new[] { new { description = "project", value = "the satellite" } },
                state = new { },
                forwardedProps = forwardedProps ?? new { }
            };

            return client.PostAsync(HyphaApi.RunRoute, new StringContent(JsonSerializer.Serialize(input), Encoding.UTF8, "application/json"));
        }

        private static async Task<JsonElement> ReadAppResultAsync(HttpResponseMessage response)
        {
            var events = await ReadEventDocumentsAsync(response);
            var activity = events.Single(document => document.RootElement.GetProperty("type").GetString() == "ACTIVITY_SNAPSHOT");

            return activity.RootElement.GetProperty("content").GetProperty("result");
        }

        private static JsonElement NewPackage(string name) => JsonSerializer.SerializeToElement(new[] { new { payload = new { type = "Package", name } } });

        private static async Task<List<string>> ReadEventsAsync(HttpResponseMessage response)
        {
            var events = await ReadEventDocumentsAsync(response);

            return [.. events.Select(document => document.RootElement.GetProperty("type").GetString())];
        }

        private static async Task<string> LastEventMessageAsync(HttpResponseMessage response)
        {
            var events = await ReadEventDocumentsAsync(response);

            return events[^1].RootElement.GetProperty("message").GetString();
        }

        private static async Task<List<JsonDocument>> ReadEventDocumentsAsync(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync();

            return [.. body.Split('\n').Where(line => line.StartsWith("data:", StringComparison.Ordinal)).Select(line => JsonDocument.Parse(line["data:".Length..]))];
        }
    }
}
