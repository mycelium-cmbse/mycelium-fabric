// ------------------------------------------------------------------------------------------------
//  <copyright file="FabricToolSession.cs" company="Starion Group S.A.">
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
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;

    /// <summary>
    /// A session with the Fabric MCP server, the tools of the server that the LLM may call during one answer, and the MCP
    /// Apps that show the results of some of them.
    /// </summary>
    public sealed class FabricToolSession : IAsyncDisposable
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="FabricToolSession"/> class.
        /// </summary>
        /// <param name="client">The session with the server, closed with this instance; <c>null</c> when there is none to close.</param>
        /// <param name="tools">The tools that the LLM may call.</param>
        /// <param name="appResourceUris">The URI of the app of each of these tools that has one, by the name of the tool.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="tools"/> or <paramref name="appResourceUris"/> is <c>null</c>.</exception>
        public FabricToolSession(IAsyncDisposable client, IList<AITool> tools, IReadOnlyDictionary<string, string> appResourceUris)
        {
            ArgumentNullException.ThrowIfNull(tools);
            ArgumentNullException.ThrowIfNull(appResourceUris);

            this.Client = client;
            this.Tools = tools;
            this.AppResourceUris = appResourceUris;
        }

        /// <summary>
        /// Gets the URI of the MCP App that shows the result of a tool, by the name of the tool, for the tools that have one.
        /// </summary>
        public IReadOnlyDictionary<string, string> AppResourceUris { get; }

        /// <summary>
        /// Gets the tools that the LLM may call, each of which calls the server.
        /// </summary>
        public IList<AITool> Tools { get; }

        /// <summary>
        /// Gets the session with the server.
        /// </summary>
        private IAsyncDisposable Client { get; }

        /// <summary>
        /// Closes the session with the server.
        /// </summary>
        /// <returns>A <see cref="ValueTask"/> that completes once the session is closed.</returns>
        public ValueTask DisposeAsync() => this.Client?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
}
