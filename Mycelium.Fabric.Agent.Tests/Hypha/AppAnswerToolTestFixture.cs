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

    using Mycelium.Fabric.Agent.Hypha;
    using Mycelium.Fabric.Agent.Tests.TestHelpers;
    using Mycelium.Fabric.Mcp.Tools;

    [TestFixture]
    public class AppAnswerToolTestFixture
    {
        private static readonly Dictionary<string, string> AppResourceUris = new()
        {
            ["solve_trade_off"] = "ui://fabric/trade-off",
            ["apply_changes"] = "ui://fabric/review-batch"
        };

        [Test]
        public void VerifyForAnswer()
        {
            var search = new HostedWebSearchTool();
            var tools = AppAnswerTool.ForAnswer([new FakeTool("solve_trade_off", () => "done"), search], AppResourceUris);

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
            var ranTools = new List<string>();
            var inner = new Mock<IChatClient>();
            var calls = inner.SetupAnswers(
                Round(new FunctionCallContent("call-1", "sum_attribute")),
                Round(new FunctionCallContent("call-2", "solve_trade_off"), new FunctionCallContent("call-3", "sum_attribute")),
                ChatClientMockExtensions.Text("Never read."));

            using var client = new FunctionInvokingChatClient(inner.Object);
            var tools = AppAnswerTool.ForAnswer([new FakeTool("solve_trade_off", () => Shown(ranTools)), new FakeTool("sum_attribute", () => Ran(ranTools, "sum_attribute"))], AppResourceUris);

            var answer = await client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Compare the options.")], new ChatOptions { Tools = tools }).ToListAsync();
            var results = answer.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Select(result => result.CallId).ToList();

            // The view ends the answer after its round: the call after it in the round keeps its result, and the LLM is not called again.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(ranTools, Is.EqualTo(["sum_attribute", "solve_trade_off", "sum_attribute"]));
                Assert.That(results, Is.EqualTo(["call-1", "call-2", "call-3"]));
                Assert.That(calls, Has.Count.EqualTo(2));
                Assert.That(string.Concat(answer.Select(update => update.Text)), Is.Empty);
            }

            // A failed call has no view: the LLM reads its error and goes on.
            var failingCalls = inner.SetupAnswers(Round(new FunctionCallContent("call-4", "solve_trade_off")), ChatClientMockExtensions.Text("The solver failed."));
            var failingTools = AppAnswerTool.ForAnswer([new FakeTool("solve_trade_off", () => new TextContent("No option.") { RawRepresentation = new CallToolResult { IsError = true } })], AppResourceUris);

            var failedAnswer = await client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Compare the options.")], new ChatOptions { Tools = failingTools }).ToListAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failingCalls, Has.Count.EqualTo(2));
                Assert.That(string.Concat(failedAnswer.Select(update => update.Text)), Is.EqualTo("The solver failed."));
            }

            // A batch that Fabric refuses shows its problems in its view, and the LLM corrects it: the answer ends with the
            // view of the corrected batch, which waits for the user.
            var batches = new Queue<BatchReviewStatus>([BatchReviewStatus.Refused, BatchReviewStatus.Pending]);
            var batchCalls = inner.SetupAnswers(
                Round(new FunctionCallContent("call-5", "apply_changes")),
                Round(new FunctionCallContent("call-6", "apply_changes")),
                ChatClientMockExtensions.Text("Never read."));
            var batchTools = AppAnswerTool.ForAnswer([new FakeTool("apply_changes", () => Batch(batches.Dequeue()))], AppResourceUris);

            var batchAnswer = await client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Add a battery.")], new ChatOptions { Tools = batchTools }).ToListAsync();
            var batchResults = batchAnswer.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Select(result => result.CallId).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(batchResults, Is.EqualTo(["call-5", "call-6"]));
                Assert.That(batchCalls, Has.Count.EqualTo(2));
                Assert.That(batches, Is.Empty);
                Assert.That(string.Concat(batchAnswer.Select(update => update.Text)), Is.Empty);
            }
        }

        private static IReadOnlyList<ChatResponseUpdate> Round(params FunctionCallContent[] calls)
        {
            return [new ChatResponseUpdate(ChatRole.Assistant, [.. calls]) { MessageId = Guid.CreateVersion7().ToString() }];
        }

        private static TextContent Shown(List<string> ranTools)
        {
            ranTools.Add("solve_trade_off");

            return new TextContent("Three combinations.") { RawRepresentation = new CallToolResult() };
        }

        private static TextContent Batch(BatchReviewStatus status)
        {
            var review = JsonSerializer.SerializeToElement(new BatchReview(status, "The message of the batch."), McpJsonUtilities.DefaultOptions);

            var toolResult = new CallToolResult { Content = [new TextContentBlock { Text = status.ToString() }], StructuredContent = review };

            return new TextContent(status.ToString()) { RawRepresentation = toolResult };
        }

        private static string Ran(List<string> ranTools, string toolName)
        {
            ranTools.Add(toolName);

            return "done";
        }

        private sealed class FakeTool(string name, Func<object> result) : AIFunction
        {
            public override string Name => name;

            protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken) => ValueTask.FromResult(result());
        }
    }
}
