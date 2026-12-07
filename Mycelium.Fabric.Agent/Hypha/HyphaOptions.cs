// ------------------------------------------------------------------------------------------------
//  <copyright file="HyphaOptions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Hypha
{
    using System;

    /// <summary>
    /// The settings of Hypha, the assistant of Bloom, read from the <c>Hypha</c> section of the configuration and checked at
    /// the start of the host.
    /// </summary>
    public class HyphaOptions
    {
        /// <summary>
        /// The name of the section of the configuration that holds these settings.
        /// </summary>
        public const string SectionName = "Hypha";

        /// <summary>
        /// Gets or sets the base address of the OpenAI-compatible API of the LLM, such as the <c>/v1</c> address of llama.cpp. Required.
        /// </summary>
        public Uri Endpoint { get; set; }

        /// <summary>
        /// Gets or sets the name of the model that the API serves. Required.
        /// </summary>
        public string Model { get; set; }

        /// <summary>
        /// Gets or sets the key of the API, or <c>null</c> when the API asks for none, as a local llama.cpp.
        /// </summary>
        public string ApiKey { get; set; }

        /// <summary>
        /// Gets or sets the size, in tokens, of the context window of the model, larger than <see cref="ReservedTokens"/>: the
        /// older messages of a conversation are summarized once the conversation fills what <see cref="ReservedTokens"/> leaves of it.
        /// </summary>
        public int ContextSize { get; set; } = 32768;

        /// <summary>
        /// Gets or sets the tokens of the context window kept for the instructions, the description of the tools (about
        /// 15,000 tokens for the tools of Fabric) and the answer.
        /// </summary>
        public int ReservedTokens { get; set; } = 20000;

        /// <summary>
        /// Gets or sets how long the LLM may take to start writing, at the start of an answer and after the result of a tool,
        /// before the answer fails: it first reads the conversation and may summarize it, which takes minutes without a GPU.
        /// </summary>
        public TimeSpan FirstResponseTimeout { get; set; } = TimeSpan.FromMinutes(30);

        /// <summary>
        /// Gets or sets how long the LLM may stay silent once it has started writing, before the answer fails; the time that a
        /// tool of Fabric takes to run does not count.
        /// </summary>
        public TimeSpan SilenceTimeout { get; set; } = TimeSpan.FromMinutes(2);

        /// <summary>
        /// Gets or sets how long a conversation stays in memory with no message and no reading of its history; it then leaves
        /// the memory, and its next message starts a new conversation.
        /// </summary>
        public TimeSpan ConversationIdleTimeout { get; set; } = TimeSpan.FromHours(8);

        /// <summary>
        /// Gets or sets the address of the Fabric MCP server whose tools the assistant calls. Required.
        /// </summary>
        public Uri McpEndpoint { get; set; }
    }
}
