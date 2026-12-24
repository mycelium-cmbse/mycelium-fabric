// ------------------------------------------------------------------------------------------------
//  <copyright file="EndpointHost.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Threading;

    using Carter;

    using ErrorOr;

    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.AspNetCore.TestHost;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [SetUpFixture]
    [NonParallelizable]
    public class EndpointHost
    {
        private static readonly Dictionary<Type, FakeLogger> Loggers = typeof(ApiBase).Assembly.GetTypes()
            .Where(type => typeof(ICarterModule).IsAssignableFrom(type) && !type.IsAbstract)
            .ToDictionary(type => type, type => (FakeLogger)Activator.CreateInstance(typeof(FakeLogger<>).MakeGenericType(type), new FakeLogCollector()));

        // The operations interface of every tag, which the generated handlers call, is served by a mock.
        private static readonly Dictionary<Type, Mock> OperationMocks = typeof(ApiBase).Assembly.GetTypes()
            .Where(type => type.IsInterface && type.Namespace == typeof(ApiBase).Namespace && type.Name.EndsWith("Operations", StringComparison.Ordinal))
            .ToDictionary(type => type, type => (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type)));

        private static WebApplicationFactory<ApiBase> application;

        /// <summary>
        /// Gets the client every module test sends through, carrying a valid bearer token so that requests pass the fallback authorization policy.
        /// </summary>
        internal static HttpClient Client { get; private set; }

        /// <summary>
        /// Gets a client carrying no bearer token of its own, for the requests the fallback authorization policy rejects.
        /// </summary>
        internal static HttpClient AnonymousClient { get; private set; }

        /// <summary>
        /// Gets the mock that the frame of every module records the acting user through, which returns success unless a test sets it up otherwise.
        /// </summary>
        internal static Mock<IActingUserResolver> ActingUserResolver { get; } = new();

        internal static IReadOnlyCollection<Type> Modules => Loggers.Keys;

        internal static IReadOnlyCollection<Type> OperationInterfaces => OperationMocks.Keys;

        internal static FakeLogger<TModule> Logger<TModule>()
        {
            return (FakeLogger<TModule>)Loggers[typeof(TModule)];
        }

        internal static Mock<TOperations> Operations<TOperations>() where TOperations : class
        {
            return (Mock<TOperations>)OperationMocks[typeof(TOperations)];
        }

        internal static void ResetLoggers()
        {
            foreach (var logger in Loggers.Values)
            {
                logger.Collector.Clear();
            }
        }

        internal static void ResetMocks()
        {
            foreach (var mock in OperationMocks.Values)
            {
                mock.Reset();
            }

            ActingUserResolver.Reset();
            ActingUserResolver.Setup(resolver => resolver.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success);
        }

        [OneTimeSetUp]
        public void Start()
        {
            ResetMocks();

            application = new FunctionalDataApplicationFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(RegisterDoubles));

            Client = application.CreateClient();
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FunctionalDataApplicationFactory.IssueToken(DateTime.UtcNow.AddHours(1)));

            AnonymousClient = application.CreateClient();
        }

        [OneTimeTearDown]
        public void Stop()
        {
            Client.Dispose();
            AnonymousClient.Dispose();
            application.Dispose();
        }

        private static void RegisterDoubles(IServiceCollection services)
        {
            foreach (var (module, logger) in Loggers)
            {
                services.AddSingleton(typeof(ILogger<>).MakeGenericType(module), logger);
            }

            foreach (var (operations, mock) in OperationMocks)
            {
                services.AddSingleton(operations, mock.Object);
            }

            services.AddSingleton(ActingUserResolver.Object);
        }
    }
}
