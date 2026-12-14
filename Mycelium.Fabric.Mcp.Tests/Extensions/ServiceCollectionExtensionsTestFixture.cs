// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Tests.Extensions
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;

    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Options;

    using ModelContextProtocol.Extensions.Apps;
    using ModelContextProtocol.Protocol;
    using ModelContextProtocol.Server;

    using Moq;

    using Mycelium.Fabric.Mcp.Changes;
    using Mycelium.Fabric.Mcp.Documents;
    using Mycelium.Fabric.Mcp.Extensions;
    using Mycelium.Fabric.Mcp.Services;
    using Mycelium.Fabric.Mcp.Tests.TestHelpers;
    using Mycelium.Fabric.Mcp.Tools;
    using Mycelium.Fabric.Mcp.TradeOff;
    using Mycelium.Fabric.Mcp.Validation;
    using Mycelium.Fabric.Mcp.Validation.Rules;

    using SysML2.NET.Serializer.Json;

    using SySML2.NET.REST;

    using IModelLibraryLoader = SysML2.NET.Serializer.Xmi.IModelLibraryLoader;
    using ModelLibraryLoader = SysML2.NET.Serializer.Xmi.ModelLibraryLoader;

    /// <summary>
    /// Suite of tests for the <see cref="ServiceCollectionExtensions"/> class.
    /// </summary>
    [TestFixture]
    public class ServiceCollectionExtensionsTestFixture
    {
        private Uri satelliteModelPath;

        [SetUp]
        public void SetUp()
        {
            this.satelliteModelPath = new Uri(Path.Combine(TestContext.CurrentContext.TestDirectory, "Data", "Satellite.json"));
        }

        [Test]
        public void VerifyAddFabricMcpServer()
        {
            var services = new ServiceCollection();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => ((IServiceCollection)null).AddFabricMcpServer(this.satelliteModelPath), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => services.AddFabricMcpServer(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(services, Has.Count.EqualTo(0));
            }

            var serverBuilder = services.AddFabricMcpServer(this.satelliteModelPath);
            Type[] documentParserTypes = [typeof(MarkdownDocumentParser), typeof(CsvDocumentParser)];
            IDocumentParser[] documentParsers = [new MarkdownDocumentParser(), new CsvDocumentParser()];
            string[] supportedExtensions = [".csv", ".markdown", ".md", ".txt"];

            var serializerRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(ISerializer)).ToList();
            var deSerializerRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IDeSerializer)).ToList();
            var changeApplierRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IModelChangeApplier)).ToList();
            var modelProviderRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IModelProvider)).ToList();
            var exportOptionsRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<ModelExportOptions>)).ToList();
            var constructionOptionsRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<ConstructionOptions>)).ToList();
            var exporterRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IModelExporter)).ToList();
            var solverRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(ITradeOffSolver)).ToList();
            var ruleRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IValidationRule)).ToList();
            var validatorRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IModelValidator)).ToList();
            var documentOptionsRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<DocumentReaderOptions>)).ToList();
            var documentParserRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IDocumentParser)).ToList();
            var documentReaderRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IDocumentReader)).ToList();
            var toolRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(McpServerTool)).ToList();
            var promptRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(McpServerPrompt)).ToList();
            var resourceRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(McpServerResource)).ToList();
            var pendingBatchStoreRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IPendingBatchStore)).ToList();
            var planStoreRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IConstructionPlanStore)).ToList();
            var proposalStoreRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IRequirementProposalStore)).ToList();
            var appHostDetectorRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IAppHostDetector)).ToList();
            var libraryOptionsRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IConfigureOptions<StandardLibraryOptions>)).ToList();
            var libraryLoaderRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IModelLibraryLoader)).ToList();
            var standardLibraryRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(StandardLibrary)).ToList();
            var libraryRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IStandardLibrary)).ToList();
            var hostedServiceRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService)).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(serverBuilder, Is.Not.Null);
                Assert.That(serializerRegistrations, Has.Count.EqualTo(1));
                Assert.That(serializerRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(serializerRegistrations[0].ImplementationType, Is.EqualTo(typeof(Serializer)));
                Assert.That(deSerializerRegistrations, Has.Count.EqualTo(1));
                Assert.That(deSerializerRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(deSerializerRegistrations[0].ImplementationType, Is.EqualTo(typeof(DeSerializer)));
                Assert.That(changeApplierRegistrations, Has.Count.EqualTo(1));
                Assert.That(changeApplierRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(changeApplierRegistrations[0].ImplementationType, Is.EqualTo(typeof(ModelChangeApplier)));
                Assert.That(modelProviderRegistrations, Has.Count.EqualTo(1));
                Assert.That(modelProviderRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(exportOptionsRegistrations, Has.Count.EqualTo(1));
                Assert.That(constructionOptionsRegistrations, Has.Count.EqualTo(1));
                Assert.That(exporterRegistrations, Has.Count.EqualTo(1));
                Assert.That(exporterRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(solverRegistrations, Has.Count.EqualTo(1));
                Assert.That(solverRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(solverRegistrations[0].ImplementationType, Is.EqualTo(typeof(CpSatTradeOffSolver)));
                Assert.That(ruleRegistrations, Has.Count.EqualTo(9));
                Assert.That(ruleRegistrations.Select(descriptor => descriptor.Lifetime), Is.All.EqualTo(ServiceLifetime.Singleton));
                Assert.That(ruleRegistrations.Select(descriptor => descriptor.ImplementationType), Is.Unique);
                Assert.That(validatorRegistrations, Has.Count.EqualTo(1));
                Assert.That(validatorRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(validatorRegistrations[0].ImplementationType, Is.EqualTo(typeof(ModelValidator)));
                Assert.That(documentOptionsRegistrations, Has.Count.EqualTo(1));
                Assert.That(documentParserRegistrations.Select(descriptor => descriptor.ImplementationType), Is.EqualTo(documentParserTypes));
                Assert.That(documentParserRegistrations.Select(descriptor => descriptor.Lifetime), Has.All.EqualTo(ServiceLifetime.Singleton));
                Assert.That(documentReaderRegistrations, Has.Count.EqualTo(1));
                Assert.That(documentReaderRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(toolRegistrations, Has.Count.EqualTo(18));
                Assert.That(promptRegistrations, Has.Count.EqualTo(2));
                Assert.That(resourceRegistrations, Has.Count.EqualTo(4));
                Assert.That(pendingBatchStoreRegistrations, Has.Count.EqualTo(1));
                Assert.That(pendingBatchStoreRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(pendingBatchStoreRegistrations[0].ImplementationType, Is.EqualTo(typeof(PendingBatchStore)));
                Assert.That(planStoreRegistrations, Has.Count.EqualTo(1));
                Assert.That(planStoreRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(planStoreRegistrations[0].ImplementationType, Is.EqualTo(typeof(ConstructionPlanStore)));
                Assert.That(proposalStoreRegistrations, Has.Count.EqualTo(1));
                Assert.That(proposalStoreRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(proposalStoreRegistrations[0].ImplementationType, Is.EqualTo(typeof(RequirementProposalStore)));
                Assert.That(appHostDetectorRegistrations, Has.Count.EqualTo(1));
                Assert.That(appHostDetectorRegistrations[0].ImplementationType, Is.EqualTo(typeof(AppHostDetector)));
                Assert.That(libraryOptionsRegistrations, Has.Count.EqualTo(1));
                Assert.That(libraryLoaderRegistrations, Has.Count.EqualTo(1));
                Assert.That(libraryLoaderRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(standardLibraryRegistrations, Has.Count.EqualTo(1));
                Assert.That(standardLibraryRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(libraryRegistrations, Has.Count.EqualTo(1));
                Assert.That(libraryRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
                Assert.That(hostedServiceRegistrations, Has.Count.EqualTo(1));
                Assert.That(hostedServiceRegistrations[0].Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
            }

            var dataDirectory = Path.Combine(TestContext.CurrentContext.TestDirectory, "Data");
            var absoluteExportDirectory = Path.Combine(Path.GetTempPath(), "mycelium-exports");
            var absoluteDocumentDirectory = Path.Combine(Path.GetTempPath(), "mycelium-documents");
            var absoluteLibraryDirectory = Path.Combine(Path.GetTempPath(), "mycelium-library");

            var serviceProvider = new Mock<IServiceProvider>();
            serviceProvider.Setup(provider => provider.GetService(typeof(IModelChangeApplier))).Returns(new Mock<IModelChangeApplier>().Object);
            serviceProvider.Setup(provider => provider.GetService(typeof(IDeSerializer))).Returns(new DeSerializer());
            serviceProvider.Setup(provider => provider.GetService(typeof(ISerializer))).Returns(new Mock<ISerializer>().Object);
            serviceProvider.Setup(provider => provider.GetService(typeof(IEnumerable<IDocumentParser>))).Returns(documentParsers);
            serviceProvider.Setup(provider => provider.GetService(typeof(IStandardLibrary))).Returns(StandardLibraryHelper.Empty);
            serviceProvider.Setup(provider => provider.GetService(typeof(IModelLibraryLoader))).Returns(new Mock<IModelLibraryLoader>().Object);

            serviceProvider.SetupSequence(provider => provider.GetService(typeof(IOptions<StandardLibraryOptions>)))
                .Returns(Options.Create(new StandardLibraryOptions()))
                .Returns(Options.Create(new StandardLibraryOptions { LibraryDirectory = "Libraries" }))
                .Returns(Options.Create(new StandardLibraryOptions { LibraryDirectory = absoluteLibraryDirectory }));

            serviceProvider.SetupSequence(provider => provider.GetService(typeof(IOptions<ModelExportOptions>)))
                .Returns(Options.Create(new ModelExportOptions()))
                .Returns(Options.Create(new ModelExportOptions { ExportDirectory = "Exports" }))
                .Returns(Options.Create(new ModelExportOptions { ExportDirectory = absoluteExportDirectory }));

            serviceProvider.SetupSequence(provider => provider.GetService(typeof(IOptions<DocumentReaderOptions>)))
                .Returns(Options.Create(new DocumentReaderOptions()))
                .Returns(Options.Create(new DocumentReaderOptions { DocumentDirectory = "Specifications" }))
                .Returns(Options.Create(new DocumentReaderOptions { DocumentDirectory = absoluteDocumentDirectory }));

            var modelProvider = modelProviderRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var defaultExporter = exporterRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var relativeExporter = (JsonModelExporter)exporterRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var absoluteExporter = (JsonModelExporter)exporterRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var defaultReader = documentReaderRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var relativeReader = (DocumentReader)documentReaderRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var absoluteReader = (DocumentReader)documentReaderRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var libraryLoader = libraryLoaderRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var defaultLibrary = (StandardLibrary)standardLibraryRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var relativeLibrary = (StandardLibrary)standardLibraryRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var absoluteLibrary = (StandardLibrary)standardLibraryRegistrations[0].ImplementationFactory(serviceProvider.Object);

            // The library that the tools read is the hosted service that loads it: one instance, loaded once.
            serviceProvider.Setup(provider => provider.GetService(typeof(StandardLibrary))).Returns(absoluteLibrary);
            var library = libraryRegistrations[0].ImplementationFactory(serviceProvider.Object);
            var hostedService = hostedServiceRegistrations[0].ImplementationFactory(serviceProvider.Object);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(library, Is.SameAs(absoluteLibrary));
                Assert.That(hostedService, Is.SameAs(absoluteLibrary));
                Assert.That(libraryLoader, Is.InstanceOf<ModelLibraryLoader>());
                Assert.That(defaultLibrary.LibraryDirectory.LocalPath, Is.EqualTo(Path.Combine(AppContext.BaseDirectory, "StandardLibrary")));
                Assert.That(relativeLibrary.LibraryDirectory.LocalPath, Is.EqualTo(Path.Combine(AppContext.BaseDirectory, "Libraries")));
                Assert.That(absoluteLibrary.LibraryDirectory.LocalPath, Is.EqualTo(absoluteLibraryDirectory));
                Assert.That(modelProvider, Is.InstanceOf<InMemoryModelProvider>());
                Assert.That(((IModelProvider)modelProvider).Elements, Has.Count.EqualTo(548));
                Assert.That(defaultExporter, Is.InstanceOf<JsonModelExporter>());
                Assert.That(((JsonModelExporter)defaultExporter).ExportDirectory.LocalPath, Is.EqualTo(Path.Combine(dataDirectory, "exports")));
                Assert.That(relativeExporter.ExportDirectory.LocalPath, Is.EqualTo(Path.Combine(dataDirectory, "Exports")));
                Assert.That(absoluteExporter.ExportDirectory.LocalPath, Is.EqualTo(absoluteExportDirectory));
                Assert.That(defaultReader, Is.InstanceOf<DocumentReader>());
                Assert.That(((DocumentReader)defaultReader).DocumentDirectory.LocalPath, Is.EqualTo(Path.Combine(dataDirectory, "documents")));
                Assert.That(relativeReader.DocumentDirectory.LocalPath, Is.EqualTo(Path.Combine(dataDirectory, "Specifications")));
                Assert.That(absoluteReader.DocumentDirectory.LocalPath, Is.EqualTo(absoluteDocumentDirectory));
                Assert.That(absoluteReader.SupportedExtensions, Is.EqualTo(supportedExtensions));

                serviceProvider.Verify(provider => provider.GetService(typeof(IModelChangeApplier)), Times.Once);
                serviceProvider.Verify(provider => provider.GetService(typeof(IDeSerializer)), Times.Once);
                serviceProvider.Verify(provider => provider.GetService(typeof(ISerializer)), Times.Exactly(3));
                serviceProvider.Verify(provider => provider.GetService(typeof(IOptions<DocumentReaderOptions>)), Times.Exactly(3));
                serviceProvider.Verify(provider => provider.GetService(typeof(IEnumerable<IDocumentParser>)), Times.Exactly(3));
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string>
                {
                    ["FabricMcp:ExportDirectory"] = absoluteExportDirectory,
                    ["FabricMcp:DocumentDirectory"] = absoluteDocumentDirectory
                })
                .Build();

            serviceProvider.Setup(provider => provider.GetService(typeof(IConfiguration))).Returns(configuration);

            var exportOptions = new ModelExportOptions();
            ((IConfigureOptions<ModelExportOptions>)exportOptionsRegistrations[0].ImplementationFactory(serviceProvider.Object)).Configure(exportOptions);

            var documentOptions = new DocumentReaderOptions();
            ((IConfigureOptions<DocumentReaderOptions>)documentOptionsRegistrations[0].ImplementationFactory(serviceProvider.Object)).Configure(documentOptions);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(exportOptions.ExportDirectory, Is.EqualTo(absoluteExportDirectory));
                Assert.That(documentOptions.DocumentDirectory, Is.EqualTo(absoluteDocumentDirectory));
            }

            // apply_changes publishes the strict schema, decide_batch the schema of the SDK, both keep the attribute of their view,
            // and the arguments are checked before a call.
            var tools = toolRegistrations.Select(descriptor => (McpServerTool)descriptor.ImplementationFactory(serviceProvider.Object)).ToList();
            var applyChanges = tools.Single(tool => tool.ProtocolTool.Name == "apply_changes");
            var decideBatch = tools.Single(tool => tool.ProtocolTool.Name == "decide_batch");

            var serverOptions = new McpServerOptions();

            foreach (var configureOptions in services.Select(descriptor => descriptor.ImplementationInstance).OfType<IConfigureOptions<McpServerOptions>>())
            {
                configureOptions.Configure(serverOptions);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(tools.Select(tool => tool.ProtocolTool.Name), Is.Unique);
                Assert.That(applyChanges.ProtocolTool.InputSchema.GetProperty("additionalProperties").ValueKind, Is.EqualTo(JsonValueKind.False));
                Assert.That(applyChanges.ProtocolTool.Annotations.DestructiveHint, Is.True);
                Assert.That(applyChanges.Metadata.OfType<McpAppUiAttribute>(), Is.Not.Empty);
                Assert.That(decideBatch.ProtocolTool.InputSchema.TryGetProperty("additionalProperties", out _), Is.False);
                Assert.That(decideBatch.ProtocolTool.OutputSchema, Is.Not.Null);
                Assert.That(decideBatch.Metadata.OfType<McpAppUiAttribute>(), Is.Not.Empty);
                Assert.That(serverOptions.Filters.Request.CallToolFilters,
                    Is.EqualTo(new McpRequestFilter<CallToolRequestParams, CallToolResult>[] { ToolArgumentChecker.CheckArguments, ModelRefresher.RefreshModel }));
            }
        }

        [Test]
        public void VerifyAddFabricMcpServerOnProject()
        {
            var projectId = Guid.Parse("0193b8a2-5f4e-7c1d-9a3b-2e6f8d4c1a70");
            var services = new ServiceCollection();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => ((IServiceCollection)null).AddFabricMcpServer(new Uri("https://fabric.example.com/"), projectId), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => services.AddFabricMcpServer(null, projectId), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => services.AddFabricMcpServer(new Uri("fabric", UriKind.Relative), projectId), Throws.TypeOf<ArgumentException>());
                Assert.That(() => services.AddFabricMcpServer(new Uri("https://fabric.example.com/"), Guid.Empty), Throws.TypeOf<ArgumentException>());
                Assert.That(services, Has.Count.EqualTo(0));
            }

            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            services.AddLogging();

            // The address is completed with the slash that the client needs.
            var serverBuilder = services.AddFabricMcpServer(new Uri("https://fabric.example.com/api"), projectId);

            using var serviceProvider = services.BuildServiceProvider();

            var options = serviceProvider.GetRequiredService<IOptions<ServerProjectOptions>>().Value;
            var httpClient = serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(ServerProject.HttpClientName);
            var modelProvider = serviceProvider.GetRequiredService<IModelProvider>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(serverBuilder, Is.Not.Null);
                Assert.That(options.Server, Is.EqualTo(new Uri("https://fabric.example.com/api/")));
                Assert.That(options.Project, Is.EqualTo(projectId));
                Assert.That(httpClient.BaseAddress, Is.EqualTo(options.Server));
                Assert.That(serviceProvider.GetRequiredService<IPsmApiClient>(), Is.InstanceOf<PsmApiClient>());
                Assert.That(serviceProvider.GetRequiredService<IServerProject>(), Is.InstanceOf<ServerProject>());
                Assert.That(services.Count(descriptor => descriptor.ServiceType == typeof(IModelProvider)), Is.EqualTo(1));
                Assert.That(services.Count(descriptor => descriptor.ServiceType == typeof(IModelChangeApplier)), Is.EqualTo(1));
                Assert.That(serviceProvider.GetRequiredService<IModelChangeApplier>(), Is.InstanceOf<ModelChangeApplier>());
                Assert.That(modelProvider, Is.InstanceOf<InMemoryModelProvider>());

                // The model is read at the first call of a tool, not at the start.
                Assert.That(modelProvider.Elements, Is.Empty);
            }
        }

        [Test]
        public void VerifyAddImplementations()
        {
            var services = new ServiceCollection();
            var assembly = typeof(IValidationRule).Assembly;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => ((IServiceCollection)null).AddImplementations<IValidationRule>(assembly, ServiceLifetime.Singleton), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => services.AddImplementations<IValidationRule>(null, ServiceLifetime.Singleton), Throws.TypeOf<ArgumentNullException>());
            }

            // A second scan does not register the rules again, and an assembly without rule registers nothing.
            var result = services.AddImplementations<IValidationRule>(assembly, ServiceLifetime.Scoped);
            services.AddImplementations<IValidationRule>(assembly, ServiceLifetime.Scoped);
            services.AddImplementations<IValidationRule>(typeof(string).Assembly, ServiceLifetime.Scoped);

            var implementationTypes = services.Select(descriptor => descriptor.ImplementationType).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result, Is.SameAs(services));
                Assert.That(services, Has.Count.EqualTo(9));
                Assert.That(services.Select(descriptor => descriptor.ServiceType), Is.All.EqualTo(typeof(IValidationRule)));
                Assert.That(services.Select(descriptor => descriptor.Lifetime), Is.All.EqualTo(ServiceLifetime.Scoped));
                Assert.That(implementationTypes, Is.Unique);
                Assert.That(implementationTypes, Has.Member(typeof(BrokenReferenceRule)).And.Member(typeof(RequirementWithoutIdRule)));
                Assert.That(implementationTypes, Has.No.Member(typeof(BaseRule)).And.No.Member(typeof(RequirementRule)));
            }
        }
    }
}
