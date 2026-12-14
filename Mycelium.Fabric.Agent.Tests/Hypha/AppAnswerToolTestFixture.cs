// ------------------------------------------------------------------------------------------------
//  <copyright file="AppAnswerToolTestFixture.cs" company="Starion Group S.A.">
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
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;

    using ModelContextProtocol;
    using ModelContextProtocol.Protocol;

    using Moq;
    using Moq.Protected;

    using Mycelium.Fabric.Agent.Hypha;
    using Mycelium.Fabric.Agent.Tests.TestHelpers;
    using Mycelium.Fabric.Mcp.Tools;

    [TestFixture]
    public class AppAnswerToolTestFixture
    {
        private const string InvokeCore = "InvokeCoreAsync";

        private static readonly Dictionary<string, string> AppResourceUris = new()
        {
            ["solve_trade_off"] = "ui://fabric/trade-off",
            ["apply_changes"] = "ui://fabric/review-batch"
        };

        [Test]
        public void VerifyForAnswer()
        {
            var search = new HostedWebSearchTool();
            var tools = AppAnswerTool.ForAnswer([MockTool("solve_trade_off", () => "done").Object, search], AppResourceUris);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => AppAnswerTool.ForAnswer(null, AppResourceUris), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => AppAnswerTool.ForAnswer([], null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(tools[0], Is.TypeOf<AppAnswerTool>().With.Property(nameof(AITool.Name)).EqualTo("solve_trade_off"));
                Assert.That(tools[1], Is.SameAs(search));
            }
        }

        [Test]
        public async Task VerifyInvokeAsync()
        {
            var inner = new Mock<IChatClient>();
            var calls = inner.SetupAnswers(
                Round(new FunctionCallContent("call-1", "sum_attribute")),
                Round(new FunctionCallContent("call-2", "solve_trade_off"), new FunctionCallContent("call-3", "sum_attribute")),
                ChatClientMockExtensions.Text("Never read."));

            using var client = new FunctionInvokingChatClient(inner.Object);
            var tradeOff = MockTool("solve_trade_off", () => new TextContent("Three combinations.") { RawRepresentation = new CallToolResult() });
            var sum = MockTool("sum_attribute", () => "done");
            var tools = AppAnswerTool.ForAnswer([tradeOff.Object, sum.Object], AppResourceUris);

            var answer = await client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Compare the options.")], new ChatOptions { Tools = tools }).ToListAsync();
            var results = answer.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Select(result => result.CallId).ToList();

            // The view ends the answer after its round: the call after it in the round keeps its result, and the LLM is not called again.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(results, Is.EqualTo(["call-1", "call-2", "call-3"]));
                Assert.That(calls, Has.Count.EqualTo(2));
                Assert.That(string.Concat(answer.Select(update => update.Text)), Is.Empty);
                VerifyCalls(tradeOff, Times.Once());
                VerifyCalls(sum, Times.Exactly(2));
            }

            // A failed call has no view: as the McpAppTool, the tool gives the whole result in JSON, and the LLM reads its error and goes on.
            var failingCalls = inner.SetupAnswers(Round(new FunctionCallContent("call-4", "solve_trade_off")), ChatClientMockExtensions.Text("The solver failed."));
            var failure = new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = "No option." }] };
            var failingTradeOff = MockTool("solve_trade_off", () => JsonSerializer.SerializeToElement(failure, McpJsonUtilities.DefaultOptions));

            var failedAnswer = await client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Compare the options.")], new ChatOptions { Tools = AppAnswerTool.ForAnswer([failingTradeOff.Object], AppResourceUris) }).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failingCalls, Has.Count.EqualTo(2));
                Assert.That(string.Concat(failedAnswer.Select(update => update.Text)), Is.EqualTo("The solver failed."));
                VerifyCalls(failingTradeOff, Times.Once());
            }

            // A batch that Fabric refuses shows its problems in its view, and the LLM corrects it: the answer ends with the
            // view of the corrected batch, which waits for the user.
            var batches = new Queue<BatchReviewStatus>([BatchReviewStatus.Refused, BatchReviewStatus.Pending]);
            var batchCalls = inner.SetupAnswers(
                Round(new FunctionCallContent("call-5", "apply_changes")),
                Round(new FunctionCallContent("call-6", "apply_changes")),
                ChatClientMockExtensions.Text("Never read."));
            var applyChanges = MockTool("apply_changes", () => Batch(batches.Dequeue()));

            var batchAnswer = await client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Add a battery.")], new ChatOptions { Tools = AppAnswerTool.ForAnswer([applyChanges.Object], AppResourceUris) }).ToListAsync();
            var batchResults = batchAnswer.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Select(result => result.CallId).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(batchResults, Is.EqualTo(["call-5", "call-6"]));
                Assert.That(batchCalls, Has.Count.EqualTo(2));
                Assert.That(batches, Is.Empty);
                Assert.That(string.Concat(batchAnswer.Select(update => update.Text)), Is.Empty);
                VerifyCalls(applyChanges, Times.Exactly(2));
            }

            // A call of a tool that does not exist runs no tool: the answer ends with the view before it, and leaves it without a result.
            var madeUpCalls = inner.SetupAnswers(
                Round(new FunctionCallContent("call-7", "solve_trade_off"), new FunctionCallContent("call-8", "made_up_tool")),
                ChatClientMockExtensions.Text("Never read."));
            var madeUpTradeOff = MockTool("solve_trade_off", () => new TextContent("Three combinations.") { RawRepresentation = new CallToolResult() });

            var madeUpAnswer = await client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Compare the options.")], new ChatOptions { Tools = AppAnswerTool.ForAnswer([madeUpTradeOff.Object], AppResourceUris) }).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(madeUpAnswer.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Select(result => result.CallId), Is.EqualTo(["call-7"]));
                Assert.That(madeUpCalls, Has.Count.EqualTo(1));
                Assert.That(string.Concat(madeUpAnswer.Select(update => update.Text)), Is.Empty);
                VerifyCalls(madeUpTradeOff, Times.Once());
            }
        }

        private static Mock<AIFunction> MockTool(string name, Func<object> result)
        {
            var tool = new Mock<AIFunction>();
            tool.SetupGet(function => function.Name).Returns(name);
            tool.Protected().Setup<ValueTask<object>>(InvokeCore, ItExpr.IsAny<AIFunctionArguments>(), ItExpr.IsAny<CancellationToken>()).Returns(() => ValueTask.FromResult(result()));

            return tool;
        }

        private static void VerifyCalls(Mock<AIFunction> tool, Times times)
        {
            tool.Protected().Verify<ValueTask<object>>(InvokeCore, times, ItExpr.IsAny<AIFunctionArguments>(), ItExpr.IsAny<CancellationToken>());
        }

        private static IReadOnlyList<ChatResponseUpdate> Round(params FunctionCallContent[] calls)
        {
            return [new ChatResponseUpdate(ChatRole.Assistant, [.. calls]) { MessageId = Guid.CreateVersion7().ToString() }];
        }

        private static TextContent Batch(BatchReviewStatus status)
        {
            var review = JsonSerializer.SerializeToElement(new BatchReview(status, "The message of the batch."), McpJsonUtilities.DefaultOptions);

            var toolResult = new CallToolResult { Content = [new TextContentBlock { Text = status.ToString() }], StructuredContent = review };

            return new TextContent(status.ToString()) { RawRepresentation = toolResult };
        }
    }
}
