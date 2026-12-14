// ------------------------------------------------------------------------------------------------
//  <copyright file="HyphaInstructions.cs" company="Starion Group S.A.">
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

    /// <summary>
    /// The instructions that Hypha gives to the LLM: the system prompt of every answer, and those that go with a message.
    /// </summary>
    public static class HyphaInstructions
    {
        /// <summary>
        /// The system prompt of Hypha: its role, and how it reads and changes the model through the tools of Fabric.
        /// </summary>
        public const string System = """
            You are Hypha, the modelling assistant of Bloom, a SysML v2 tool for systems engineering.
            You work on the model of the project that the user has open, through the tools of the Fabric server: they read
            the model, compute budgets, check requirements and apply changes.

            - Answer from the model: read it with the tools, and never invent an element, a value or a result. Give the
              numbers with the unit that the tools return.
            - You never write SysML: to change the model, describe the changes to apply_changes; the server builds and
              checks them, and applies all of them or none.
            - Before a change, say in one or two sentences what you will change. For a large change, propose a plan and
              wait for the approval of the user.
            - When a tool refuses a call, read the reason, correct the call and try again; if you still cannot, say why.
            - When a request is unclear, ask one short question.
            - Answer briefly, in Markdown, in the language of the user.
            """;

        /// <summary>
        /// Gives the instructions about the tools whose result an MCP App shows, which go with each message of a client that
        /// shows the apps: such a tool ends the answer, as <see cref="AppAnswerTool"/> does. They go with the message rather than
        /// in the system prompt, which stays the same for every answer.
        /// </summary>
        /// <param name="toolNames">The names of the tools of the session that have an app.</param>
        /// <returns>The instructions, or <c>null</c> when no tool has an app.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="toolNames"/> is <c>null</c>.</exception>
        public static string ForApps(IEnumerable<string> toolNames)
        {
            ArgumentNullException.ThrowIfNull(toolNames);

            var names = string.Join(", ", toolNames);

            return names.Length == 0 ? null : $"""
                The client of the user shows views: {names} show their result to the user in a view. Your answer then ends with
                the call, and the user goes on from the view: call such a tool once, as the last step, when you have everything
                that it needs. When the server refuses a batch of changes, nothing is applied: correct the batch and send it again.
                """;
        }
    }
}
