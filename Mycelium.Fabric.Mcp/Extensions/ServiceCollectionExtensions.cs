// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Extensions
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Reflection;

    using Microsoft.Extensions.AI;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Abstractions;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.Mcp.Changes;
    using Mycelium.Fabric.Mcp.Documents;
    using ModelContextProtocol.Extensions.Apps;
    using ModelContextProtocol.Server;

    using Mycelium.Fabric.Mcp.Prompts;
    using Mycelium.Fabric.Mcp.Resources;
    using Mycelium.Fabric.Mcp.Services;
    using Mycelium.Fabric.Mcp.Tools;
    using Mycelium.Fabric.Mcp.TradeOff;
    using Mycelium.Fabric.Mcp.Validation;

    using SysML2.NET.Serializer.Json;

    // The package spells this namespace "SySML2", unlike its other namespaces.
    using SySML2.NET.REST;

    using IModelLibraryLoader = SysML2.NET.Serializer.Xmi.IModelLibraryLoader;
    using ModelLibraryLoader = SysML2.NET.Serializer.Xmi.ModelLibraryLoader;

    /// <summary>
    /// Extension methods that register the Mycelium Fabric MCP server in an <see cref="IServiceCollection"/>.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The <see cref="IServiceCollection"/> to register the services in.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers the MCP server, its tools and prompts, the JSON <see cref="Serializer"/> and <see cref="DeSerializer"/>
            /// unless the host has registered its own, the <see cref="StandardLibrary"/> read from the folder of the
            /// <see cref="StandardLibraryOptions"/>, one instance that is also the hosted service that loads it in the background
            /// from the start of the host, the <see cref="ModelChangeApplier"/>, the <see cref="CpSatTradeOffSolver"/>,
            /// an <see cref="InMemoryModelProvider"/> that loads the model from the given JSON file, a
            /// <see cref="JsonModelExporter"/> that writes the model to the export folder of the <see cref="ModelExportOptions"/>,
            /// a <see cref="DocumentReader"/> that reads the document folder of the <see cref="DocumentReaderOptions"/>, the
            /// <see cref="ConstructionOptions"/> that tell whether apply_changes returns the new issues of a batch, all read from
            /// the configuration of the host, a <see cref="ModelValidator"/> with the <see cref="IValidationRule"/>s of this
            /// assembly, and for the review of a batch by the user in a host that shows MCP Apps, a <see cref="PendingBatchStore"/>,
            /// an <see cref="AppHostDetector"/> and the <see cref="BatchReviewResource"/> that serves the view of a batch, and for the
            /// review of the requirements found in a document, a <see cref="RequirementProposalStore"/>. The input schema of
            /// apply_changes is the strict schema of <see cref="ModelChangeSchema"/>, and the <see cref="ToolArgumentChecker"/>
            /// checks the arguments of a tool against such a schema before the tool is called; then the
            /// <see cref="ModelRefresher"/> has the model read again when it comes from a server.
            /// </summary>
            /// <param name="modelPath">The <see cref="Uri"/> of the JSON file that contains the model.</param>
            /// <returns>
            /// The <see cref="IMcpServerBuilder"/> of the registered server, on which the host chooses the transport.
            /// </returns>
            /// <exception cref="ArgumentNullException">
            /// Thrown when <paramref name="services"/> or <paramref name="modelPath"/> is <c>null</c>.
            /// </exception>
            public IMcpServerBuilder AddFabricMcpServer(Uri modelPath)
            {
                ArgumentNullException.ThrowIfNull(services);
                ArgumentNullException.ThrowIfNull(modelPath);

                services.AddSingleton<IModelProvider>(serviceProvider =>
                {
                    var modelProvider = new InMemoryModelProvider(serviceProvider.GetRequiredService<IModelChangeApplier>(), serviceProvider.GetRequiredService<IDeSerializer>(), serviceProvider.GetRequiredService<IStandardLibrary>());
                    modelProvider.LoadModel(modelPath);
                    return modelProvider;
                });

                return RegisterServer(services, Path.GetDirectoryName(modelPath.LocalPath));
            }

            /// <summary>
            /// Registers the MCP server as <see cref="AddFabricMcpServer(IServiceCollection, Uri)"/> does, but on a project of a
            /// Systems Modeling API server instead of a file: the <see cref="ServerProjectOptions"/> of this project, the
            /// <see cref="PsmApiClient"/> of SysML2.NET that sends the requests, the <see cref="ServerProject"/> and an
            /// <see cref="InMemoryModelProvider"/> that reads the model of the head of the default branch of the project before
            /// each call of a tool and commits each applied batch to it. Since the server holds no standard library yet, the
            /// <see cref="ModelChangeApplier"/> copies the units into the project and refuses the other references to the library.
            /// The relative folders of the settings are read from the folder of the host.
            /// </summary>
            /// <param name="server">The address of the server, for example <c>https://fabric.example.com/</c>.</param>
            /// <param name="projectId">The <c>Id</c> of the project.</param>
            /// <returns>
            /// The <see cref="IMcpServerBuilder"/> of the registered server, on which the host chooses the transport.
            /// </returns>
            /// <exception cref="ArgumentNullException">
            /// Thrown when <paramref name="services"/> or <paramref name="server"/> is <c>null</c>.
            /// </exception>
            /// <exception cref="ArgumentException">
            /// Thrown when <paramref name="server"/> is not an absolute <see cref="Uri"/> or <paramref name="projectId"/> is empty.
            /// </exception>
            public IMcpServerBuilder AddFabricMcpServer(Uri server, Guid projectId)
            {
                ArgumentNullException.ThrowIfNull(services);
                ArgumentNullException.ThrowIfNull(server);

                if (!server.IsAbsoluteUri)
                {
                    throw new ArgumentException("The address of the server must be an absolute URI.", nameof(server));
                }

                if (projectId == Guid.Empty)
                {
                    throw new ArgumentException("The identifier of the project must not be empty.", nameof(projectId));
                }

                // The client sends its requests relative to this address, which must end with a slash.
                var serverAddress = new Uri($"{server.AbsoluteUri.TrimEnd('/')}/");

                services.AddOptions<ServerProjectOptions>().Configure(options =>
                {
                    options.Server = serverAddress;
                    options.Project = projectId;
                });

                services.AddHttpClient(ServerProject.HttpClientName, client => client.BaseAddress = serverAddress);

                services.AddSingleton<IPsmApiClient>(serviceProvider => new PsmApiClient(serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(ServerProject.HttpClientName),
                    serviceProvider.GetRequiredService<IDeSerializer>(), serviceProvider.GetRequiredService<ISerializer>(), serviceProvider.GetService<ILoggerFactory>()));

                services.AddSingleton<IServerProject, ServerProject>();

                // The server holds no standard library yet: a batch copies the units into the project and refuses the other
                // references to the library, which the server would refuse.
                services.AddSingleton<IModelChangeApplier>(serviceProvider => new ModelChangeApplier(serviceProvider.GetRequiredService<ISerializer>(), serviceProvider.GetRequiredService<IDeSerializer>(),
                    serviceProvider.GetRequiredService<IStandardLibrary>(), canReferenceLibrary: false));

                services.AddSingleton<IModelProvider>(serviceProvider => new InMemoryModelProvider(serviceProvider.GetRequiredService<IModelChangeApplier>(), serviceProvider.GetRequiredService<IDeSerializer>(),
                    serviceProvider.GetRequiredService<IStandardLibrary>(), serviceProvider.GetRequiredService<IServerProject>()));

                return RegisterServer(services, AppContext.BaseDirectory);
            }

            /// <summary>
            /// Registers, as a <typeparamref name="TService"/>, each class of an assembly that implements or inherits it, so
            /// that a new implementation, for example a new <see cref="IValidationRule"/>, is registered without another line.
            /// The abstract and generic classes are left out, and an implementation already registered is not added again.
            /// </summary>
            /// <typeparam name="TService">The type of the service, for example an interface.</typeparam>
            /// <param name="assembly">The <see cref="Assembly"/> to scan.</param>
            /// <param name="lifetime">The <see cref="ServiceLifetime"/> of the registrations.</param>
            /// <returns>The <see cref="IServiceCollection"/>, to chain the registrations.</returns>
            /// <exception cref="ArgumentNullException">
            /// Thrown when <paramref name="services"/> or <paramref name="assembly"/> is <c>null</c>.
            /// </exception>
            public IServiceCollection AddImplementations<TService>(Assembly assembly, ServiceLifetime lifetime)
            {
                ArgumentNullException.ThrowIfNull(services);
                ArgumentNullException.ThrowIfNull(assembly);

                var implementationTypes = assembly.GetTypes()
                    .Where(type => type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } && typeof(TService).IsAssignableFrom(type))
                    .OrderBy(type => type.FullName, StringComparer.Ordinal);

                foreach (var implementationType in implementationTypes)
                {
                    services.TryAddEnumerable(ServiceDescriptor.Describe(typeof(TService), implementationType, lifetime));
                }

                return services;
            }
        }

        /// <summary>
        /// Registers the services of the MCP server that do not depend on where the model is: everything but the
        /// <see cref="IModelProvider"/>, which the caller registers.
        /// </summary>
        /// <param name="services">The <see cref="IServiceCollection"/> to register the services in.</param>
        /// <param name="dataDirectory">The folder against which the relative folders of exports and documents are read.</param>
        /// <returns>The <see cref="IMcpServerBuilder"/> of the registered server.</returns>
        private static IMcpServerBuilder RegisterServer(IServiceCollection services, string dataDirectory)
        {
            services.TryAddSingleton<ISerializer, Serializer>();
            services.TryAddSingleton<IDeSerializer, DeSerializer>();

            services.AddOptions<StandardLibraryOptions>().BindConfiguration(StandardLibraryOptions.SectionName);
            services.TryAddSingleton<IModelLibraryLoader>(serviceProvider => new ModelLibraryLoader(serviceProvider.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance));

            services.AddSingleton(serviceProvider =>
            {
                var libraryOptions = serviceProvider.GetRequiredService<IOptions<StandardLibraryOptions>>().Value;
                var libraryDirectory = Path.GetFullPath(libraryOptions.LibraryDirectory ?? "StandardLibrary", AppContext.BaseDirectory);

                return new StandardLibrary(serviceProvider.GetRequiredService<IModelLibraryLoader>(), new Uri(libraryDirectory));
            });

            // The same instance is the library of the tools and the hosted service that loads it: a second instance would
            // load the library a second time.
            services.AddSingleton<IStandardLibrary>(serviceProvider => serviceProvider.GetRequiredService<StandardLibrary>());
            services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<StandardLibrary>());

            services.TryAddSingleton<IModelChangeApplier, ModelChangeApplier>();
            services.AddSingleton<ITradeOffSolver, CpSatTradeOffSolver>();

            services.AddOptions<ModelExportOptions>().BindConfiguration(ModelExportOptions.SectionName);
            services.AddOptions<ConstructionOptions>().BindConfiguration(ConstructionOptions.SectionName);

            services.AddSingleton<IModelExporter>(serviceProvider =>
            {
                var exportOptions = serviceProvider.GetRequiredService<IOptions<ModelExportOptions>>().Value;
                var exportDirectory = Path.GetFullPath(exportOptions.ExportDirectory ?? "exports", dataDirectory);

                return new JsonModelExporter(serviceProvider.GetRequiredService<ISerializer>(), new Uri(exportDirectory));
            });

            services.AddSingleton<IPendingBatchStore, PendingBatchStore>();
            services.AddSingleton<IConstructionPlanStore, ConstructionPlanStore>();
            services.AddSingleton<IRequirementProposalStore, RequirementProposalStore>();
            services.AddSingleton<IAppHostDetector, AppHostDetector>();

            services.AddImplementations<IValidationRule>(typeof(IValidationRule).Assembly, ServiceLifetime.Singleton);
            services.AddSingleton<IModelValidator, ModelValidator>();

            services.AddOptions<DocumentReaderOptions>().BindConfiguration(DocumentReaderOptions.SectionName);
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentParser, MarkdownDocumentParser>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentParser, CsvDocumentParser>());

            services.AddSingleton<IDocumentReader>(serviceProvider =>
            {
                var documentOptions = serviceProvider.GetRequiredService<IOptions<DocumentReaderOptions>>().Value;
                var documentDirectory = Path.GetFullPath(documentOptions.DocumentDirectory ?? "documents", dataDirectory);

                return new DocumentReader(new Uri(documentDirectory), serviceProvider.GetServices<IDocumentParser>());
            });

            // WithTools<T>() takes no options for the input schema: the tools of ConstructionTools are created as it creates
            // them, apply_changes with the strict schema of ModelChangeSchema.
            services.AddSingleton(serviceProvider => CreateConstructionTool(nameof(ConstructionTools.ApplyChanges), ModelChangeSchema.CreateOptions, serviceProvider));
            services.AddSingleton(serviceProvider => CreateConstructionTool(nameof(ConstructionTools.DecideBatch), schemaCreateOptions: null, serviceProvider));

            return services
                .AddMcpServer()
                .WithTools<NavigationTools>()
                .WithTools<BudgetTools>()
                .WithTools<RequirementTools>()
                .WithTools<ExportTools>()
                .WithTools<TradeOffTools>(TradeOffTools.StudySerializerOptions)
                .WithTools<ValidationTools>()
                .WithTools<DocumentTools>()
                .WithTools<RequirementExtractionTools>()
                .WithRequestFilters(filters =>
                {
                    filters.AddCallToolFilter(ToolArgumentChecker.CheckArguments);
                    filters.AddCallToolFilter(ModelRefresher.RefreshModel);
                })
                // A static class cannot be a type argument: the prompts are registered by their type.
                .WithPrompts([typeof(GenerationPrompts), typeof(RequirementPrompts)])
                .WithResources([typeof(BatchReviewResource), typeof(TradeOffResource), typeof(ModelHealthResource), typeof(RequirementExtractionResource)])
                // Last, so that the MCP Apps metadata of every tool registered above is written.
                .WithMcpApps();
        }

        /// <summary>
        /// Creates a tool of <see cref="ConstructionTools"/> as <c>WithTools&lt;T&gt;()</c> creates it, a new
        /// <see cref="ConstructionTools"/> answering each call, with the given options of its input schema.
        /// </summary>
        /// <param name="methodName">The name of the method of the tool, for example <c>ApplyChanges</c>.</param>
        /// <param name="schemaCreateOptions">The options of the input schema, or <c>null</c> for those of the SDK.</param>
        /// <param name="serviceProvider">The <see cref="IServiceProvider"/> of the server.</param>
        /// <returns>The <see cref="McpServerTool"/>.</returns>
        private static McpServerTool CreateConstructionTool(string methodName, AIJsonSchemaCreateOptions schemaCreateOptions, IServiceProvider serviceProvider)
        {
            return McpServerTool.Create(typeof(ConstructionTools).GetMethod(methodName), request => ActivatorUtilities.CreateInstance<ConstructionTools>(request.Services),
                new McpServerToolCreateOptions { Services = serviceProvider, SchemaCreateOptions = schemaCreateOptions });
        }
    }
}
