// ------------------------------------------------------------------------------------------------
//  <copyright file="McpAppContent.cs" company="Starion Group S.A.">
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

    using Microsoft.Extensions.AI;

    using ModelContextProtocol.Protocol;

    /// <summary>
    /// The MCP App that shows the result of a call of a tool, with what the app needs: the input and the result of the tool.
    /// Hypha adds it to the part of the answer that holds the result, for the client of Hypha only: it never goes to the LLM
    /// nor to the history of the conversation.
    /// </summary>
    public sealed class McpAppContent : AIContent
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="McpAppContent"/> class.
        /// </summary>
        /// <param name="callId">The identifier of the call of the tool.</param>
        /// <param name="resourceUri">The URI of the app, such as <c>ui://fabric/review-batch.html</c>.</param>
        /// <param name="toolInput">The arguments of the call; <c>null</c> when the call has none.</param>
        /// <param name="result">The result of the tool, as the MCP server gave it.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="callId"/> or <paramref name="resourceUri"/> is <c>null</c> or blank.</exception>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="result"/> is <c>null</c>.</exception>
        public McpAppContent(string callId, string resourceUri, IDictionary<string, object> toolInput, CallToolResult result)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(callId);
            ArgumentException.ThrowIfNullOrWhiteSpace(resourceUri);
            ArgumentNullException.ThrowIfNull(result);

            this.CallId = callId;
            this.ResourceUri = resourceUri;
            this.ToolInput = toolInput ?? new Dictionary<string, object>();
            this.Result = result;
        }

        /// <summary>
        /// Gets the identifier of the call of the tool.
        /// </summary>
        public string CallId { get; }

        /// <summary>
        /// Gets the URI of the app.
        /// </summary>
        public string ResourceUri { get; }

        /// <summary>
        /// Gets the result of the tool, as the MCP server gave it.
        /// </summary>
        public CallToolResult Result { get; }

        /// <summary>
        /// Gets the arguments of the call, empty when the call has none.
        /// </summary>
        public IDictionary<string, object> ToolInput { get; }
    }
}
