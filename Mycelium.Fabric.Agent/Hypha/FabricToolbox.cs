// ------------------------------------------------------------------------------------------------
//  <copyright file="FabricToolbox.cs" company="Starion Group S.A.">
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
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using ModelContextProtocol.Client;
    using ModelContextProtocol.Extensions.Apps;
    using ModelContextProtocol.Protocol;

    /// <summary>
    /// Gives the LLM the tools of the Fabric MCP server, through a client of the server over HTTP: the same way in as the
    /// views of Bloom. The tools that only the views may call, such as the decision on a batch, are kept from the LLM.
    /// </summary>
    public class FabricToolbox : IFabricToolbox
    {
        /// <summary>
        /// The name of the <see cref="HttpClient"/> that calls the Fabric MCP server.
        /// </summary>
        public const string HttpClientName = "FabricMcp";

        /// <summary>
        /// Who the client is, for the server.
        /// </summary>
        private static readonly Implementation ClientInfo = new() { Name = "Hypha", Version = "0.0.1" };

        /// <summary>
        /// The options of a client that does not show the apps.
        /// </summary>
        private static readonly McpClientOptions ClientOptions = new() { ClientInfo = ClientInfo };

        /// <summary>
        /// Initializes a new instance of the <see cref="FabricToolbox"/> class.
        /// </summary>
        /// <param name="httpClientFactory">The <see cref="IHttpClientFactory"/> that gives the <see cref="HttpClient"/> named <see cref="HttpClientName"/>.</param>
        /// <param name="options">The <see cref="HyphaOptions"/>, whose <see cref="HyphaOptions.McpEndpoint"/> is the address of the server.</param>
        /// <param name="loggerFactory">The <see cref="ILoggerFactory"/> of the client.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
        public FabricToolbox(IHttpClientFactory httpClientFactory, IOptions<HyphaOptions> options, ILoggerFactory loggerFactory)
        {
            ArgumentNullException.ThrowIfNull(httpClientFactory);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(loggerFactory);

            this.HttpClientFactory = httpClientFactory;
            this.Options = options.Value;
            this.LoggerFactory = loggerFactory;
        }

        /// <summary>
        /// Gets the <see cref="IHttpClientFactory"/> that gives the <see cref="HttpClient"/> of the client.
        /// </summary>
        private IHttpClientFactory HttpClientFactory { get; }

        /// <summary>
        /// Gets the <see cref="HyphaOptions"/>.
        /// </summary>
        private HyphaOptions Options { get; }

        /// <summary>
        /// Gets the <see cref="ILoggerFactory"/> of the client.
        /// </summary>
        private ILoggerFactory LoggerFactory { get; }

        /// <summary>
        /// Opens a session with the Fabric MCP server and lists the tools that the LLM may call, with the MCP Apps that show
        /// their results: a new session for each answer, so an answer never meets a session that the server has closed; the
        /// state of the model is on the server anyway. With an MCP Apps capability, the server acts as for a client that shows
        /// the apps: a batch of changes waits for the decision of the user, and the results carry the data of the views, which
        /// the <see cref="McpAppTool"/> of a tool with an app keeps from the LLM.
        /// </summary>
        /// <param name="appCapability">The MCP Apps capability that the session gives the server; <c>null</c> for a session without apps.</param>
        /// <param name="cancellationToken">Cancels the opening of the session.</param>
        /// <returns>The <see cref="FabricToolSession"/>, which the caller disposes once the answer is over.</returns>
        public async Task<FabricToolSession> OpenAsync(McpUiClientCapabilities appCapability, CancellationToken cancellationToken)
        {
            var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = this.Options.McpEndpoint, Name = "Fabric MCP" }, this.HttpClientFactory.CreateClient(HttpClientName), this.LoggerFactory, true);
            var client = await McpClient.CreateAsync(transport, CreateClientOptions(appCapability), this.LoggerFactory, cancellationToken);

            try
            {
                var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);
                var modelTools = tools.Select(tool => (Tool: tool, Ui: GetUi(tool))).Where(tool => IsForModel(tool.Ui)).ToList();
                var appResourceUris = modelTools.Where(tool => !string.IsNullOrWhiteSpace(tool.Ui?.ResourceUri)).ToDictionary(tool => tool.Tool.Name, tool => tool.Ui.ResourceUri);
                List<AITool> sessionTools = [.. modelTools.Select(tool => appResourceUris.ContainsKey(tool.Tool.Name) ? new McpAppTool(tool.Tool) : (AITool)tool.Tool)];

                return new FabricToolSession(client, sessionTools, appResourceUris);
            }
            catch
            {
                await client.DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// Creates the options of a client, with the MCP Apps extension among its capabilities when it shows the apps.
        /// </summary>
        /// <param name="appCapability">The MCP Apps capability of the client; <c>null</c> for a client without apps.</param>
        /// <returns>The <see cref="McpClientOptions"/>.</returns>
        private static McpClientOptions CreateClientOptions(McpUiClientCapabilities appCapability) => appCapability is null ? ClientOptions : new McpClientOptions
        {
            ClientInfo = ClientInfo,
            Capabilities = new ClientCapabilities
            {
                Extensions = new Dictionary<string, object> { [McpApps.ExtensionId] = JsonSerializer.SerializeToElement(appCapability, McpApps.SerializerOptions) }
            }
        };

        /// <summary>
        /// Reads the MCP Apps metadata of a tool: the app that shows its result and who may call it.
        /// </summary>
        /// <param name="tool">The tool, as the server describes it.</param>
        /// <returns>The <see cref="McpUiToolMeta"/>, or <c>null</c> for a tool without app.</returns>
        private static McpUiToolMeta GetUi(McpClientTool tool) => tool.ProtocolTool.Meta?["ui"]?.Deserialize<McpUiToolMeta>(McpApps.SerializerOptions);

        /// <summary>
        /// Tells whether the LLM may call a tool: a tool of an MCP App is visible to the LLM unless its visibility names only the views.
        /// </summary>
        /// <param name="ui">The MCP Apps metadata of the tool, or <c>null</c> for a tool without app.</param>
        /// <returns><c>true</c> when the LLM may call the tool.</returns>
        private static bool IsForModel(McpUiToolMeta ui)
        {
            var visibility = ui?.Visibility;

            return visibility is null || visibility.Count == 0 || visibility.Contains(McpUiToolVisibility.Model);
        }
    }
}
