// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Extensions
{
    using System;
    using System.ClientModel;
    using System.ClientModel.Primitives;
    using System.IO;
    using System.Threading;

    using Carter;

    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;
    using Microsoft.Extensions.Options;

    using ModelContextProtocol.Server;

    using Mycelium.Fabric.Agent.Hypha;
    using Mycelium.Fabric.Mcp.Extensions;

    using OpenAI;

    /// <summary>
    /// Registers the services of the Fabric Agent host in an <see cref="IServiceCollection"/>.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// The key of the setting that gives the JSON file of the model that the MCP server serves.
        /// </summary>
        public const string ModelPathKey = "FabricMcp:ModelPath";

        /// <summary>
        /// The key of the setting that gives the address of the Systems Modeling API server whose project the MCP server serves,
        /// instead of a file.
        /// </summary>
        public const string ServerKey = "FabricMcp:Server";

        /// <summary>
        /// The key of the setting that gives the identifier of the project of the <see cref="ServerKey"/> setting.
        /// </summary>
        public const string ProjectKey = "FabricMcp:Project";

        /// <param name="services">The <see cref="IServiceCollection"/> to register the services in.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers the Fabric MCP server over Streamable HTTP, on the project of the <see cref="ServerKey"/> and
            /// <see cref="ProjectKey"/> settings when they are given, otherwise with the model of the <see cref="ModelPathKey"/> setting, and
            /// Hypha: the <see cref="HyphaOptions"/> of the <c>Hypha</c> section, checked at the start of the host, the
            /// <see cref="IChatClient"/> of the OpenAI-compatible API of the LLM unless the host has registered its own, the
            /// <see cref="FabricToolbox"/> with its <see cref="System.Net.Http.HttpClient"/>, the <see cref="HyphaAgent"/> and the
            /// Carter module of its routes.
            /// </summary>
            /// <param name="configuration">The <see cref="IConfiguration"/> of the host.</param>
            /// <param name="contentRootPath">The folder against which a relative path of the model is resolved.</param>
            /// <returns>The <see cref="IServiceCollection"/>, for chaining.</returns>
            /// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configuration"/> is <c>null</c>.</exception>
            /// <exception cref="InvalidOperationException">
            /// Thrown when neither the <see cref="ServerKey"/> setting nor the <see cref="ModelPathKey"/> setting is given, or when
            /// the <see cref="ServerKey"/> setting is not an absolute address or comes without a valid <see cref="ProjectKey"/>.
            /// </exception>
            public IServiceCollection AddFabricAgent(IConfiguration configuration, string contentRootPath)
            {
                ArgumentNullException.ThrowIfNull(services);
                ArgumentNullException.ThrowIfNull(configuration);

                // Stateful: each MCP session keeps the capabilities of its client (MCP Apps or not), which the tools read.
                AddMcpServer(services, configuration, contentRootPath).WithHttpTransport(options => options.Stateless = false);

                services.AddOptions<HyphaOptions>()
                    .Bind(configuration.GetSection(HyphaOptions.SectionName))
                    .Validate(options => options.Endpoint is not null, Required(nameof(HyphaOptions.Endpoint)))
                    .Validate(options => !string.IsNullOrWhiteSpace(options.Model), Required(nameof(HyphaOptions.Model)))
                    .Validate(options => options.McpEndpoint is not null, Required(nameof(HyphaOptions.McpEndpoint)))
                    .Validate(options => options.ContextSize > options.ReservedTokens, $"The setting {HyphaOptions.SectionName}:{nameof(HyphaOptions.ContextSize)} must be larger than {HyphaOptions.SectionName}:{nameof(HyphaOptions.ReservedTokens)}.")
                    .Validate(options => options.FirstResponseTimeout > TimeSpan.Zero && options.SilenceTimeout > TimeSpan.Zero && options.ConversationIdleTimeout > TimeSpan.Zero,
                        $"The settings {HyphaOptions.SectionName}:{nameof(HyphaOptions.FirstResponseTimeout)}, {HyphaOptions.SectionName}:{nameof(HyphaOptions.SilenceTimeout)} and {HyphaOptions.SectionName}:{nameof(HyphaOptions.ConversationIdleTimeout)} must be positive.")
                    .ValidateOnStart();

                services.TryAddSingleton(CreateChatClient);
                services.AddHttpClient(FabricToolbox.HttpClientName);
                services.AddSingleton<IFabricToolbox, FabricToolbox>();
                services.AddSingleton<IHyphaAgent, HyphaAgent>();
                services.AddCarter();

                return services;
            }
        }

        /// <summary>
        /// Registers the Fabric MCP server on the project of the <see cref="ServerKey"/> and <see cref="ProjectKey"/> settings
        /// when the server is given, otherwise on the model file of the <see cref="ModelPathKey"/> setting.
        /// </summary>
        /// <param name="services">The <see cref="IServiceCollection"/> to register the services in.</param>
        /// <param name="configuration">The <see cref="IConfiguration"/> of the host.</param>
        /// <param name="contentRootPath">The folder against which a relative path of the model is resolved.</param>
        /// <returns>The <see cref="IMcpServerBuilder"/> of the registered server.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the settings do not give a server and a project, or a model file.</exception>
        private static IMcpServerBuilder AddMcpServer(IServiceCollection services, IConfiguration configuration, string contentRootPath)
        {
            var server = configuration[ServerKey];

            if (!string.IsNullOrWhiteSpace(server))
            {
                if (!Uri.TryCreate(server, UriKind.Absolute, out var serverAddress) || !Guid.TryParse(configuration[ProjectKey], out var projectId) || projectId == Guid.Empty)
                {
                    throw new InvalidOperationException($"The '{ServerKey}' setting must be an absolute address, and the '{ProjectKey}' setting the identifier of a project of this server.");
                }

                return services.AddFabricMcpServer(serverAddress, projectId);
            }

            var modelPath = configuration[ModelPathKey];

            if (string.IsNullOrWhiteSpace(modelPath))
            {
                throw new InvalidOperationException($"The '{ModelPathKey}' setting, or the '{ServerKey}' and '{ProjectKey}' settings, are required.");
            }

            return services.AddFabricMcpServer(new Uri(Path.GetFullPath(modelPath, contentRootPath ?? AppContext.BaseDirectory)));
        }

        /// <summary>
        /// Creates the <see cref="IChatClient"/> of the OpenAI-compatible API of the LLM, with no retry and no time limit: a
        /// local LLM may take minutes to read a long prompt, and the <see cref="HyphaAgent"/> applies its own time limits.
        /// </summary>
        /// <param name="serviceProvider">The <see cref="IServiceProvider"/> that gives the <see cref="HyphaOptions"/>.</param>
        /// <returns>The <see cref="IChatClient"/>.</returns>
        private static IChatClient CreateChatClient(IServiceProvider serviceProvider)
        {
            var options = serviceProvider.GetRequiredService<IOptions<HyphaOptions>>().Value;
            var clientOptions = new OpenAIClientOptions { Endpoint = options.Endpoint, NetworkTimeout = Timeout.InfiniteTimeSpan, RetryPolicy = new ClientRetryPolicy(0) };

            // A local LLM asks for no key, but the OpenAI client needs one.
            var key = string.IsNullOrWhiteSpace(options.ApiKey) ? "none" : options.ApiKey;

            return new OpenAIClient(new ApiKeyCredential(key), clientOptions).GetChatClient(options.Model).AsIChatClient();
        }

        /// <summary>
        /// Writes the failure of a setting of Hypha that is missing.
        /// </summary>
        /// <param name="settingName">The name of the setting in its section.</param>
        /// <returns>The failure, which names the setting.</returns>
        private static string Required(string settingName) => $"The setting {HyphaOptions.SectionName}:{settingName} is required.";
    }
}
