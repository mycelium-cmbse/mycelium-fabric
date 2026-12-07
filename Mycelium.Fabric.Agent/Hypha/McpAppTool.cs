// ------------------------------------------------------------------------------------------------
//  <copyright file="McpAppTool.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Hypha
{
    using System;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;

    using ModelContextProtocol;
    using ModelContextProtocol.Client;

    using Mycelium.Fabric.Agent.Extensions;

    /// <summary>
    /// A tool of the Fabric MCP server whose result an MCP App shows: the LLM reads only the text of its result, which the server
    /// writes for the AI assistant, while the whole result, with the data of the view, goes with the text for the app.
    /// </summary>
    public sealed class McpAppTool : DelegatingAIFunction
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="McpAppTool"/> class.
        /// </summary>
        /// <param name="tool">The tool of the server, which keeps its name, description and schema.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="tool"/> is <c>null</c>.</exception>
        public McpAppTool(McpClientTool tool) : base(tool)
        {
            this.Tool = tool;
        }

        /// <summary>
        /// Gets the tool of the server.
        /// </summary>
        private McpClientTool Tool { get; }

        /// <summary>
        /// Calls the tool on the server and gives the text of its result, with the whole result as its raw representation. A failed
        /// call has no view: the LLM reads its whole result in JSON, with its <c>isError</c> flag, as for a tool without app.
        /// </summary>
        /// <param name="arguments">The arguments of the call, given by the LLM.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>
        /// The <see cref="TextContent"/> that the LLM reads, whose raw representation is the whole <c>CallToolResult</c>; for a
        /// failed call, the <see cref="JsonElement"/> of the result.
        /// </returns>
        protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            var result = await this.Tool.CallAsync(arguments, cancellationToken: cancellationToken);

            return result.IsError == true ? JsonSerializer.SerializeToElement(result, McpJsonUtilities.DefaultOptions) : result.ToModelContent();
        }
    }
}
