// ------------------------------------------------------------------------------------------------
//  <copyright file="AppAnswerTool.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Hypha
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;

    using ModelContextProtocol.Protocol;

    using Mycelium.Fabric.Agent.Extensions;

    /// <summary>
    /// A tool of Fabric in an answer for a client that shows the MCP Apps. There, the view of a tool is the answer: the user reads
    /// the result in the view, and the LLM does not call more tools or write about it. The answer ends after the last call that
    /// runs a tool of the answer in the round of calls in which a tool with an app gave its result, so that each call of that
    /// round keeps its result, as the API of the LLM demands: ending at the call of the tool with an app would leave the next
    /// calls of the round without a result. A call of a tool that does not exist runs no tool: the agent framework gives it its
    /// result, but not after the end of the answer, and <see cref="HyphaAgent"/> then gives it.
    /// A batch that Fabric refuses does not end the answer: the user has nothing to decide, and the LLM corrects the batch.
    /// </summary>
    public sealed class AppAnswerTool : DelegatingAIFunction
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="AppAnswerTool"/> class.
        /// </summary>
        /// <param name="tool">The tool of Fabric.</param>
        /// <param name="hasApp">Whether an MCP App shows the result of the tool.</param>
        /// <param name="answer">The answer, shared by the tools of the answer.</param>
        private AppAnswerTool(AIFunction tool, bool hasApp, AnswerState answer) : base(tool)
        {
            this.HasApp = hasApp;
            this.Answer = answer;
        }

        /// <summary>
        /// Gets a value indicating whether an MCP App shows the result of the tool.
        /// </summary>
        private bool HasApp { get; }

        /// <summary>
        /// Gets the answer, shared by the tools of the answer.
        /// </summary>
        private AnswerState Answer { get; }

        /// <summary>
        /// Gives the tools of one answer for a client that shows the MCP Apps.
        /// </summary>
        /// <param name="tools">The tools of the session with the Fabric MCP server.</param>
        /// <param name="appResourceUris">The URI of the app of each tool that has one, by the name of the tool.</param>
        /// <returns>The tools, each of which ends the answer after the round of calls in which a view got its result.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
        public static IList<AITool> ForAnswer(IEnumerable<AITool> tools, IReadOnlyDictionary<string, string> appResourceUris)
        {
            ArgumentNullException.ThrowIfNull(tools);
            ArgumentNullException.ThrowIfNull(appResourceUris);

            var answerTools = tools.ToList();
            var answer = new AnswerState(answerTools.OfType<AIFunction>().Select(function => function.Name));

            return [.. answerTools.Select(tool => tool is AIFunction function ? new AppAnswerTool(function, appResourceUris.ContainsKey(function.Name), answer) : tool)];
        }

        /// <summary>
        /// Calls the tool, then ends the answer when no other tool of the answer runs after this call in a round in which a view
        /// got its result.
        /// </summary>
        /// <param name="arguments">The arguments of the call, given by the LLM.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The result of the tool.</returns>
        protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            // The calls of a round run one after the other, each with its place in the round.
            var context = FunctionInvokingChatClient.CurrentContext;

            try
            {
                var result = await base.InvokeCoreAsync(arguments, cancellationToken);

                // The McpAppTool of a tool with an app keeps the whole result for the view; a failed call gives its result in JSON,
                // with no view, and the LLM reads its error and goes on. So does a batch that Fabric refuses: its view shows the
                // problems, which the LLM corrects.
                if (this.HasApp && context is not null && result is AIContent { RawRepresentation: CallToolResult toolResult } && !toolResult.IsRefusedBatch())
                {
                    this.Answer.RoundWithView = context.Iteration;
                }

                return result;
            }
            finally
            {
                if (context is not null && this.Answer.RoundWithView == context.Iteration && !this.Answer.HasToolCallAfter(context))
                {
                    context.Terminate = true;
                }
            }
        }

        /// <summary>
        /// What the tools of an answer share.
        /// </summary>
        /// <param name="toolNames">The names of the tools of the answer, those that run through an <see cref="AppAnswerTool"/>.</param>
        private sealed class AnswerState(IEnumerable<string> toolNames)
        {
            /// <summary>
            /// Gets or sets the round of calls in which a view got its result, or <c>null</c> while none has.
            /// </summary>
            public int? RoundWithView { get; set; }

            /// <summary>
            /// Gets the names of the tools of the answer.
            /// </summary>
            private HashSet<string> ToolNames { get; } = [.. toolNames];

            /// <summary>
            /// Tells whether a call of a tool of the answer comes after a call in its round. The other calls run no tool, such as
            /// the calls of a tool that does not exist, to which the agent framework gives their result itself.
            /// </summary>
            /// <param name="context">The context of the call.</param>
            /// <returns><c>true</c> when a later call of the round runs a tool of the answer.</returns>
            public bool HasToolCallAfter(FunctionInvocationContext context)
            {
                // The calls of the round are the last calls of the messages, which get their results once the round is over.
                var calls = context.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>().ToList();
                var place = calls.FindLastIndex(call => call.CallId == context.CallContent.CallId);

                return calls.Skip(place + 1).Any(call => this.ToolNames.Contains(call.Name));
            }
        }
    }
}
