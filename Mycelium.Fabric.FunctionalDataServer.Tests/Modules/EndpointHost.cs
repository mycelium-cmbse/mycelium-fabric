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

    using Carter;

    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.AspNetCore.TestHost;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [SetUpFixture]
    [NonParallelizable]
    public class EndpointHost
    {
        private static readonly Dictionary<Type, FakeLogger> Loggers = typeof(ApiBase).Assembly.GetTypes()
            .Where(type => typeof(ICarterModule).IsAssignableFrom(type) && !type.IsAbstract)
            .ToDictionary(type => type, type => (FakeLogger)Activator.CreateInstance(typeof(FakeLogger<>).MakeGenericType(type), new FakeLogCollector()));

        private static WebApplicationFactory<ApiBase> application;

        internal static HttpClient Client { get; private set; }

        internal static IReadOnlyCollection<Type> Modules => Loggers.Keys;

        internal static FakeLogger<TModule> Logger<TModule>()
        {
            return (FakeLogger<TModule>)Loggers[typeof(TModule)];
        }

        internal static void ResetLoggers()
        {
            foreach (var logger in Loggers.Values)
            {
                logger.Collector.Clear();
            }
        }

        [OneTimeSetUp]
        public void Start()
        {
            application = new FunctionalDataApplicationFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(RegisterLoggers));

            Client = application.CreateClient();
        }

        [OneTimeTearDown]
        public void Stop()
        {
            Client.Dispose();
            application.Dispose();
        }

        private static void RegisterLoggers(IServiceCollection services)
        {
            foreach (var (module, logger) in Loggers)
            {
                services.AddSingleton(typeof(ILogger<>).MakeGenericType(module), logger);
            }
        }
    }
}
