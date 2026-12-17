// ------------------------------------------------------------------------------------------------
//  <copyright file="HyphaAgentTestFixture.cs" company="Starion Group S.A.">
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
    using System.Runtime.CompilerServices;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using ModelContextProtocol.Extensions.Apps;
    using ModelContextProtocol.Protocol;

    using Moq;

    using Mycelium.Fabric.Agent.Hypha;
    using Mycelium.Fabric.Agent.Tests.TestHelpers;
    using Mycelium.Fabric.Mcp.Resources;

    [TestFixture]
    public class HyphaAgentTestFixture
    {
        private const string SatelliteId = "5d06ef4d-4489-500c-e94f-a8cf563d3fc1";

        private const string Conversation = "user-1:project-1";

        private const string Context = "The user works in this context:\n- project: the satellite";

        private static readonly string LongText = string.Concat(Enumerable.Repeat("A long answer about the satellite. ", 20));

        private static readonly string[] AppToolNames = ["apply_changes", "check_requirements", "solve_trade_off", "propose_requirements"];

        [Test]
        public void VerifyConstructor()
        {
            var chatClient = new Mock<IChatClient>();
            var toolbox = new Mock<IFabricToolbox>();
            var options = Options.Create(new HyphaOptions());
            var loggerFactory = new Mock<ILoggerFactory>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new HyphaAgent(null, toolbox.Object, options, loggerFactory.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new HyphaAgent(chatClient.Object, null, options, loggerFactory.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new HyphaAgent(chatClient.Object, toolbox.Object, null, loggerFactory.Object), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new HyphaAgent(chatClient.Object, toolbox.Object, options, null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task VerifyRunAsync()
        {
            using var application = new AgentApplicationFactory();
            var calls = application.ChatClient.SetupAnswers(
                ChatClientMockExtensions.ToolCall("call-1", "sum_attribute", new Dictionary<string, object> { ["elementId"] = SatelliteId, ["attributeName"] = "mass" }),
                ChatClientMockExtensions.Text("The mass is ", "known."),
                ChatClientMockExtensions.Text("You are welcome."),
                ChatClientMockExtensions.Text("I am Hypha."),
                ChatClientMockExtensions.ToolCall("call-2", "check_requirements", []),
                ChatClientMockExtensions.Text("Some requirements are not satisfied."),
                ChatClientMockExtensions.ToolCall("call-3", "check_requirements", []),
                ChatClientMockExtensions.Text("The view shows them."),
                ChatClientMockExtensions.ToolCall("call-4", "check_requirements", new Dictionary<string, object> { ["offset"] = -1 }),
                ChatClientMockExtensions.Text("The check failed."));
            var agent = application.Services.GetRequiredService<IHyphaAgent>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => agent.RunAsync(" ", new ChatMessage(ChatRole.User, "Hello."), null, null, CancellationToken.None).ToListAsync().AsTask(), Throws.TypeOf<ArgumentException>());
                Assert.That(() => agent.RunAsync(Conversation, null, null, null, CancellationToken.None).ToListAsync().AsTask(), Throws.TypeOf<ArgumentNullException>());
                Assert.That(calls, Has.Count.EqualTo(0));
            }

            var answer = await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Give me the mass of the satellite."), Context, null, CancellationToken.None).ToListAsync();
            var results = answer.SelectMany(update => update.Contents).OfType<FunctionResultContent>().ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(string.Concat(answer.Select(update => update.Text)), Is.EqualTo("The mass is known."));
                Assert.That(results, Has.Count.EqualTo(1));
                Assert.That(results[0].CallId, Is.EqualTo("call-1"));
                Assert.That(results[0].Result?.ToString(), Does.Contain("total"));
                Assert.That(calls, Has.Count.EqualTo(2));
                Assert.That(Instructions(calls[0]), Is.EqualTo(HyphaInstructions.System));
                Assert.That(UserTexts(calls[0])[^1], Does.StartWith(Context).And.EndWith("Give me the mass of the satellite."));
                Assert.That(calls[0].Options.Tools.Select(tool => tool.Name), Does.Contain("sum_attribute").And.Not.Contain("decide_batch"));
                Assert.That(calls[1].Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().ToList(), Has.Count.EqualTo(1));
            }

            await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Thanks."), null, null, CancellationToken.None).ToListAsync();
            await agent.RunAsync("user-2:project-1", new ChatMessage(ChatRole.User, "Who are you?"), null, null, CancellationToken.None).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(UserTexts(calls[2]), Is.EqualTo([UserTexts(calls[0])[^1], "Thanks."]));
                Assert.That(Instructions(calls[2]), Is.EqualTo(HyphaInstructions.System));
                Assert.That(UserTexts(calls[3]), Is.EqualTo(["Who are you?"]));
            }

            // A tool with an MCP App: its app comes with its result for a client that shows the apps, and only for it. The view
            // ends the answer: the LLM writes about the result for a client without apps only.
            var withoutApps = await agent.RunAsync("user-3:project-1", new ChatMessage(ChatRole.User, "Check the requirements."), null, null, CancellationToken.None).ToListAsync();
            var appCapability = new McpUiClientCapabilities { MimeTypes = [McpApps.HtmlMimeType] };
            var withApps = await agent.RunAsync("user-4:project-1", new ChatMessage(ChatRole.User, "Check the requirements."), null, appCapability, CancellationToken.None).ToListAsync();
            var apps = withApps.SelectMany(update => update.Contents).OfType<McpAppContent>().ToList();
            var resultPart = withApps.Find(update => update.Contents.OfType<FunctionResultContent>().Any());
            var callsAfterTheView = calls.Count;

            await agent.RunAsync("user-4:project-1", new ChatMessage(ChatRole.User, "Which ones?"), null, appCapability, CancellationToken.None).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(answer.SelectMany(update => update.Contents).OfType<McpAppContent>(), Is.Empty);
                Assert.That(withoutApps.SelectMany(update => update.Contents).OfType<McpAppContent>(), Is.Empty);
                Assert.That(string.Concat(withoutApps.Select(update => update.Text)), Is.EqualTo("Some requirements are not satisfied."));
                Assert.That(apps, Has.Count.EqualTo(1));
                Assert.That(apps[0].CallId, Is.EqualTo("call-3"));
                Assert.That(apps[0].ResourceUri, Is.EqualTo(ModelHealthResource.Uri));
                Assert.That(apps[0].ToolInput, Is.Empty);
                Assert.That(apps[0].Result.Content[0], Is.TypeOf<TextContentBlock>().With.Property(nameof(TextContentBlock.Text)).Contains("satisfiedCount"));
                Assert.That(resultPart?.Contents, Does.Contain(apps[0]));
                Assert.That(string.Concat(withApps.Select(update => update.Text)), Is.Empty);
                Assert.That(callsAfterTheView, Is.EqualTo(7));
                Assert.That(UserTexts(calls[4]), Is.EqualTo(["Check the requirements."]));
                Assert.That(UserTexts(calls[6]), Is.EqualTo([$"{HyphaInstructions.ForApps(AppToolNames)}\n\nCheck the requirements."]));
                Assert.That(UserTexts(calls[7])[^1], Does.StartWith(HyphaInstructions.ForApps(AppToolNames)).And.EndWith("Which ones?"));
                Assert.That(new[] { calls[4], calls[6], calls[7] }.Select(Instructions), Has.All.EqualTo(HyphaInstructions.System));
                Assert.That(calls[7].Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Select(result => result.CallId), Is.EqualTo(["call-3"]));
                Assert.That(calls[7].Messages.SelectMany(message => message.Contents).OfType<McpAppContent>(), Is.Empty);
                Assert.That(agent.GetHistory("user-4:project-1").SelectMany(message => message.Contents).OfType<McpAppContent>(), Is.Empty);
            }

            // The conversation keeps the text that the LLM read, not the whole result that only the app needs.
            string[] checkedConversations = ["user-3:project-1", "user-4:project-1"];
            var keptResults = checkedConversations.SelectMany(agent.GetHistory).SelectMany(message => message.Contents).OfType<FunctionResultContent>().ToList();

            // A failed call of a tool with an app has no app: the LLM reads the error with its flag.
            var failed = await agent.RunAsync("user-5:project-1", new ChatMessage(ChatRole.User, "Check the requirements."), null, appCapability, CancellationToken.None).ToListAsync();
            var failedResult = failed.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(keptResults, Has.Count.EqualTo(2));
                Assert.That(keptResults.Select(result => result.Result), Has.All.TypeOf<TextContent>().With.Property(nameof(AIContent.RawRepresentation)).Null);
                Assert.That(failed.SelectMany(update => update.Contents).OfType<McpAppContent>(), Is.Empty);
                Assert.That(string.Concat(failed.Select(update => update.Text)), Is.EqualTo("The check failed."));
                Assert.That(failedResult.Result?.ToString(), Does.Contain("\"isError\":true").And.Contain("The offset must be 0 or greater."));
            }

            // A view ends the answer before the call of a tool that does not exist, which runs no tool: Hypha gives it the result
            // that the agent framework would give, so that the LLM reads a result for each call of the history.
            FunctionCallContent[] round = [new("call-5", "check_requirements", new Dictionary<string, object>()), new("call-6", "made_up_tool")];
            var roundCalls = application.ChatClient.SetupAnswers(
                [new ChatResponseUpdate(ChatRole.Assistant, [.. round]) { MessageId = Guid.CreateVersion7().ToString() }],
                ChatClientMockExtensions.Text("You are welcome."));

            var madeUp = await agent.RunAsync("user-6:project-1", new ChatMessage(ChatRole.User, "Check the requirements."), null, appCapability, CancellationToken.None).ToListAsync();
            await agent.RunAsync("user-6:project-1", new ChatMessage(ChatRole.User, "Thanks."), null, appCapability, CancellationToken.None).ToListAsync();
            var madeUpResult = madeUp.SelectMany(update => update.Contents).OfType<FunctionResultContent>().SingleOrDefault(result => result.CallId == "call-6");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(madeUp.SelectMany(update => update.Contents).OfType<McpAppContent>().Select(app => app.CallId), Is.EqualTo(["call-5"]));
                Assert.That(madeUpResult?.Result, Is.EqualTo("Error: Requested function \"made_up_tool\" not found."));
                Assert.That(string.Concat(madeUp.Select(update => update.Text)), Is.Empty);
                Assert.That(roundCalls, Has.Count.EqualTo(2));
                Assert.That(roundCalls[1].Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Select(result => result.CallId), Is.EqualTo(["call-5", "call-6"]));
                Assert.That(agent.GetHistory("user-6:project-1").SelectMany(message => message.Contents).OfType<FunctionResultContent>().Select(result => result.CallId), Is.EqualTo(["call-5", "call-6"]));
            }
        }

        [Test]
        public async Task VerifyGetHistory()
        {
            using var application = new AgentApplicationFactory();
            application.ChatClient.SetupAnswers(
                ChatClientMockExtensions.ToolCall("call-1", "sum_attribute", new Dictionary<string, object> { ["elementId"] = SatelliteId, ["attributeName"] = "mass" }),
                ChatClientMockExtensions.Text("The mass is known."));
            var agent = application.Services.GetRequiredService<IHyphaAgent>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(agent.GetHistory(null), Is.Empty);
                Assert.That(agent.GetHistory(Conversation), Is.Empty);
            }

            await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Give me the mass of the satellite."), Context, null, CancellationToken.None).ToListAsync();

            var history = agent.GetHistory(Conversation);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(history.Select(message => message.Role), Is.EqualTo([ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant]));
                Assert.That(history[0].Text, Is.EqualTo("Give me the mass of the satellite."));
                Assert.That(history[^1].Text, Is.EqualTo("The mass is known."));
                Assert.That(agent.GetHistory("user-2:project-1"), Is.Empty);
            }
        }

        [Test]
        public async Task RunAsync_WithALongConversation_SummarizesTheOlderMessagesForTheLlmOnly()
        {
            using var application = new AgentApplicationFactory(TimeSpan.FromMinutes(1), 2100);
            var calls = application.ChatClient.SetupAnswers([.. Enumerable.Range(0, 20).Select(_ => ChatClientMockExtensions.Text(LongText))]);

            application.ChatClient.Setup(client => client.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "The summary of the conversation.")));

            var agent = application.Services.GetRequiredService<IHyphaAgent>();

            await AskQuestions(agent, 20);

            var lastCallTexts = calls[^1].Messages.Select(message => message.Text).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(lastCallTexts, Does.Not.Contain("Question 0."));
                Assert.That(lastCallTexts, Does.Contain("Question 19."));
                Assert.That(string.Concat(lastCallTexts), Does.Contain("The summary of the conversation."));
                Assert.That(agent.GetHistory(Conversation), Has.Count.EqualTo(40));
                Assert.That(agent.GetHistory(Conversation)[0].Text, Is.EqualTo("Question 0."));
            }

            // The conversation exceeds its limit from the 13th question on: a summary leaves room for several messages.
            application.ChatClient.Verify(client => client.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()), Times.AtMost(3));
        }

        [Test]
        public async Task RunAsync_WithASummarySlowerThanTheSilenceTimeout_WaitsForTheSummary()
        {
            using var application = new AgentApplicationFactory(TimeSpan.FromMilliseconds(300), 2100);
            var calls = application.ChatClient.SetupAnswers([.. Enumerable.Range(0, 14).Select(_ => ChatClientMockExtensions.Text(LongText))]);

            application.ChatClient.Setup(client => client.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .Returns(async (IEnumerable<ChatMessage> _, ChatOptions _, CancellationToken cancellationToken) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);

                    return new ChatResponse(new ChatMessage(ChatRole.Assistant, "The summary of the conversation."));
                });

            await AskQuestions(application.Services.GetRequiredService<IHyphaAgent>(), 14);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(calls, Has.Count.EqualTo(14));
                Assert.That(string.Concat(calls[^1].Messages.Select(message => message.Text)), Does.Contain("The summary of the conversation."));
            }
        }

        [Test]
        public async Task RunAsync_WithACancelledSummary_KeepsTheOlderMessages()
        {
            using var application = new AgentApplicationFactory(TimeSpan.FromMinutes(1), 2100);
            var calls = application.ChatClient.SetupAnswers([.. Enumerable.Range(0, 13).Select(_ => ChatClientMockExtensions.Text(LongText))]);
            var summarizedTexts = new List<List<string>>();

            application.ChatClient.Setup(client => client.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .Returns(async (IEnumerable<ChatMessage> messages, ChatOptions _, CancellationToken cancellationToken) =>
                {
                    summarizedTexts.Add([.. messages.Select(message => message.Text)]);

                    if (summarizedTexts.Count == 1)
                    {
                        await Task.Delay(Timeout.Infinite, cancellationToken);
                    }

                    return new ChatResponse(new ChatMessage(ChatRole.Assistant, "The summary of the conversation."));
                });

            var agent = application.Services.GetRequiredService<IHyphaAgent>();

            await AskQuestions(agent, 12);

            // The user cancels the answer while the LLM summarizes the older messages.
            using var cancellation = new CancellationTokenSource();
            var cancelledAnswer = agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Cancelled question."), null, null, cancellation.Token).ToListAsync().AsTask();

            await WaitUntil(() => summarizedTexts.Count == 1);
            await cancellation.CancelAsync();

            Assert.That(() => cancelledAnswer, Throws.InstanceOf<OperationCanceledException>());

            await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Next question."), null, null, CancellationToken.None).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(calls, Has.Count.EqualTo(13));
                Assert.That(summarizedTexts, Has.Count.EqualTo(2));
                Assert.That(summarizedTexts[^1], Does.Contain("Question 0."));
                Assert.That(string.Concat(calls[^1].Messages.Select(message => message.Text)), Does.Contain("The summary of the conversation."));
            }
        }

        [Test]
        public async Task RunAsync_WithALlmSlowerToStartThanTheSilenceTimeout_WaitsForItsFirstPart()
        {
            var chatClient = new Mock<IChatClient>();
            var answers = new Queue<IReadOnlyList<ChatResponseUpdate>>([ChatClientMockExtensions.ToolCall("call-1", "tool", []), ChatClientMockExtensions.Text("The tool is done.")]);
            var toolbox = new Mock<IFabricToolbox>();
            var loggerFactory = new Mock<ILoggerFactory> { DefaultValue = DefaultValue.Mock };

            chatClient.Setup(client => client.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .Returns((IEnumerable<ChatMessage> _, ChatOptions _, CancellationToken cancellationToken) => StreamAfterASecond(answers.Dequeue(), cancellationToken));
            toolbox.Setup(box => box.OpenAsync(It.IsAny<McpUiClientCapabilities>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new FabricToolSession(null, [AIFunctionFactory.Create(() => "done", "tool")], new Dictionary<string, string>()));

            using var agent = new HyphaAgent(chatClient.Object, toolbox.Object, Options.Create(new HyphaOptions { SilenceTimeout = TimeSpan.FromMilliseconds(300) }), loggerFactory.Object);

            // The LLM reads the message, then the result of the tool, for longer than the silence timeout.
            var answer = await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Run the tool."), null, null, CancellationToken.None).ToListAsync();

            Assert.That(string.Concat(answer.Select(update => update.Text)), Is.EqualTo("The tool is done."));
        }

        [Test]
        public async Task RunAsync_WithASilentLlm_FailsAfterTheTimeout()
        {
            using var application = new AgentApplicationFactory(TimeSpan.FromSeconds(1), 32768) { FirstResponseTimeout = TimeSpan.FromSeconds(2) };
            var firstParts = new Queue<IReadOnlyList<ChatResponseUpdate>>([[], ChatClientMockExtensions.Text("I start.")]);

            application.ChatClient.Setup(client => client.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .Returns((IEnumerable<ChatMessage> _, ChatOptions _, CancellationToken cancellationToken) => Silent(firstParts.Dequeue(), cancellationToken));

            var agent = application.Services.GetRequiredService<IHyphaAgent>();

            // Silent from the start, then silent in the middle of its answer.
            Assert.That(() => agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Hello."), null, null, CancellationToken.None).ToListAsync().AsTask(), Throws.TypeOf<TimeoutException>().With.Message.Contains("for 2 s"));
            Assert.That(() => agent.RunAsync("user-2:project-1", new ChatMessage(ChatRole.User, "Hello."), null, null, CancellationToken.None).ToListAsync().AsTask(), Throws.TypeOf<TimeoutException>().With.Message.Contains("for 1 s"));

            var calls = application.ChatClient.SetupAnswers(ChatClientMockExtensions.Text("Hello."));

            var answer = await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Hello again."), null, null, CancellationToken.None).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(string.Concat(answer.Select(update => update.Text)), Is.EqualTo("Hello."));
                Assert.That(UserTexts(calls[0]), Is.EqualTo(["Hello.", "Hello again."]));
            }
        }

        [Test]
        public async Task RunAsync_WithTwoMessagesOfOneConversation_AnswersThemInTurn()
        {
            using var application = new AgentApplicationFactory();
            var callCount = 0;
            List<ChatMessage> secondCallMessages = null;

            application.ChatClient.Setup(client => client.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(), It.IsAny<CancellationToken>()))
                .Returns((IEnumerable<ChatMessage> messages, ChatOptions _, CancellationToken cancellationToken) =>
                {
                    if (Interlocked.Increment(ref callCount) == 1)
                    {
                        return Silent([], cancellationToken);
                    }

                    secondCallMessages = [.. messages];

                    return ChatClientMockExtensions.Stream(ChatClientMockExtensions.Text("Second answer."));
                });

            var agent = application.Services.GetRequiredService<IHyphaAgent>();
            using var firstCancellation = new CancellationTokenSource();

            var firstAnswer = agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "First question."), null, null, firstCancellation.Token).ToListAsync().AsTask();
            await WaitUntil(() => Volatile.Read(ref callCount) == 1);
            var secondAnswer = agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Second question."), null, null, CancellationToken.None).ToListAsync().AsTask();
            await Task.Delay(200);

            // The second message waits for the end of the first answer.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Volatile.Read(ref callCount), Is.EqualTo(1));
                Assert.That(secondAnswer.IsCompleted, Is.False);
            }

            // Sent at once: the first answer is cancelled, and the second message goes.
            await firstCancellation.CancelAsync();

            Assert.That(() => firstAnswer, Throws.InstanceOf<OperationCanceledException>());

            var answer = await secondAnswer;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(string.Concat(answer.Select(update => update.Text)), Is.EqualTo("Second answer."));
                Assert.That(callCount, Is.EqualTo(2));
                Assert.That(agent.GetHistory(Conversation).Select(message => message.Text), Is.EqualTo(["First question.", "Second question.", "Second answer."]));
                Assert.That(secondCallMessages.Where(message => message.Role != ChatRole.System).Select(message => message.Text), Is.EqualTo(["First question.", "(This answer stopped before its end, before any tool was called.)", "Second question."]));
            }
        }

        [Test]
        public async Task RunAsync_WithAToolSlowerThanTheSilenceTimeout_WaitsForTheTool()
        {
            var chatClient = new Mock<IChatClient>();
            var calls = chatClient.SetupAnswers(
                ChatClientMockExtensions.ToolCall("call-1", "slow_tool", []),
                ChatClientMockExtensions.Text("The tool is done."),
                ChatClientMockExtensions.ToolCall("call-2", "slow_tool", []),
                ChatClientMockExtensions.Text("Hello."));
            var slowTool = AIFunctionFactory.Create(async (CancellationToken cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);

                return "done";
            }, "slow_tool");
            var toolbox = new Mock<IFabricToolbox>();
            var loggerFactory = new Mock<ILoggerFactory> { DefaultValue = DefaultValue.Mock };

            toolbox.Setup(box => box.OpenAsync(It.IsAny<McpUiClientCapabilities>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new FabricToolSession(null, [slowTool], new Dictionary<string, string>()));

            using var agent = new HyphaAgent(chatClient.Object, toolbox.Object, Options.Create(new HyphaOptions { SilenceTimeout = TimeSpan.FromMilliseconds(300) }), loggerFactory.Object);

            // The tool runs for longer than the silence timeout: the answer waits for its result.
            var answer = await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Run the slow tool."), null, null, CancellationToken.None).ToListAsync();

            Assert.That(string.Concat(answer.Select(update => update.Text)), Is.EqualTo("The tool is done."));

            // Cut while the tool runs: the LLM is told that the tool may have run.
            using var cancellation = new CancellationTokenSource();
            var cutAnswer = agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Run it again."), null, null, cancellation.Token).ToListAsync().AsTask();

            await WaitUntil(() => calls.Count == 3);
            await Task.Delay(200);
            await cancellation.CancelAsync();

            Assert.That(() => cutAnswer, Throws.InstanceOf<OperationCanceledException>());

            // The MCP Apps capability of the client goes to the session of the answer.
            var appCapability = new McpUiClientCapabilities { MimeTypes = [McpApps.HtmlMimeType] };

            await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Hello."), null, appCapability, CancellationToken.None).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(calls, Has.Count.EqualTo(4));
                Assert.That(calls[3].Messages.Select(message => message.Text), Does.Contain("(This answer stopped before its end, while calling: slow_tool, whose result never came: it may have run.)"));
                toolbox.Verify(box => box.OpenAsync(It.IsAny<McpUiClientCapabilities>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
                toolbox.Verify(box => box.OpenAsync(null, It.IsAny<CancellationToken>()), Times.Exactly(2));
                toolbox.Verify(box => box.OpenAsync(appCapability, It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Test]
        public async Task RunAsync_WithAConversationIdleForTooLong_ForgetsIt()
        {
            using var application = new AgentApplicationFactory { ConversationIdleTimeout = TimeSpan.FromSeconds(1) };
            var calls = application.ChatClient.SetupAnswers(ChatClientMockExtensions.Text("First answer."), ChatClientMockExtensions.Text("Second answer."), ChatClientMockExtensions.Text("Third answer."));
            var agent = application.Services.GetRequiredService<IHyphaAgent>();

            await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "First question."), null, null, CancellationToken.None).ToListAsync();
            await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Second question."), null, null, CancellationToken.None).ToListAsync();

            // Used within the idle time: the conversation goes on.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(UserTexts(calls[1]), Is.EqualTo(["First question.", "Second question."]));
                Assert.That(agent.GetHistory(Conversation), Has.Count.EqualTo(4));
            }

            await Task.Delay(TimeSpan.FromSeconds(2));

            // Idle for longer: the conversation has left the memory, and the next message starts a new one.
            Assert.That(agent.GetHistory(Conversation), Is.Empty);

            await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, "Third question."), null, null, CancellationToken.None).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(UserTexts(calls[2]), Is.EqualTo(["Third question."]));
                Assert.That(agent.GetHistory(Conversation), Has.Count.EqualTo(2));
            }
        }

        private static async Task AskQuestions(IHyphaAgent agent, int count)
        {
            foreach (var index in Enumerable.Range(0, count))
            {
                await agent.RunAsync(Conversation, new ChatMessage(ChatRole.User, $"Question {index}."), null, null, CancellationToken.None).ToListAsync();
            }
        }

        private static string Instructions(ChatCall call)
        {
            return string.Join('\n', call.Messages.Where(message => message.Role == ChatRole.System).Select(message => message.Text).Append(call.Options?.Instructions).Where(text => !string.IsNullOrWhiteSpace(text)));
        }

        private static List<string> UserTexts(ChatCall call)
        {
            return [.. call.Messages.Where(message => message.Role == ChatRole.User).Select(message => message.Text)];
        }

        private static async IAsyncEnumerable<ChatResponseUpdate> Silent(IReadOnlyList<ChatResponseUpdate> firstParts, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var part in firstParts)
            {
                yield return part;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        private static async IAsyncEnumerable<ChatResponseUpdate> StreamAfterASecond(IReadOnlyList<ChatResponseUpdate> parts, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);

            foreach (var part in parts)
            {
                yield return part;
            }
        }

        private static async Task WaitUntil(Func<bool> condition)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            while (!condition())
            {
                await Task.Delay(10, timeout.Token);
            }
        }
    }
}
