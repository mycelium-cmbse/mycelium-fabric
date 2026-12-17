// ------------------------------------------------------------------------------------------------
//  <copyright file="ProgramTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests
{
    using System;
    using System.Linq;
    using System.Net;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Options;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Hosting;
    using Mycelium.Fabric.ConcurrentServer.Http;
    using Mycelium.Fabric.ConcurrentServer.Library;
    using Mycelium.Fabric.ConcurrentServer.Modules;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;

    using Npgsql;

    [TestFixture]
    public class ProgramTestFixture
    {
        [Test]
        public async Task VerifyMain()
        {
            using (var unconfiguredApplication = new WebApplicationFactory<ApiBase>())
            {
                Assert.That(() => unconfiguredApplication.Services, Throws.InstanceOf<InvalidOperationException>().With.Message.Contains(SqlSchemaMigrator.ConnectionStringName));
            }

            using (var configuredApplication = new FabricApplicationFactory())
            {
                using var misconfiguredApplication = configuredApplication.WithWebHostBuilder(builder =>
                    builder.UseSetting($"{PaginationOptions.SectionName}:{nameof(PaginationOptions.DefaultPageSize)}", "-1"));

                Assert.That(() => misconfiguredApplication.Services,
                    Throws.TypeOf<OptionsValidationException>().With.Message.Contains($"{PaginationOptions.SectionName}:{nameof(PaginationOptions.DefaultPageSize)}"));
            }

            using var application = new FabricApplicationFactory();
            using var scope = application.Services.CreateScope();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(application.Services.GetRequiredService<IHostEnvironment>().IsDevelopment(), Is.True);
                Assert.That(application.Services.GetService<NpgsqlDataSource>(), Is.Not.Null);
                Assert.That(application.Services.GetServices<IHostedService>().OfType<SqlSchemaInitializer>().ToList(), Has.Count.EqualTo(1));
                Assert.That(application.Services.GetServices<IHostedService>().OfType<StandardLibraryProvisioner>().ToList(), Has.Count.EqualTo(1));
                Assert.That(application.Services.GetService<IStandardLibraryReader>(), Is.Not.Null);                Assert.That(scope.ServiceProvider.GetService<IProjectService>(), Is.Not.Null);
                Assert.That(scope.ServiceProvider.GetService<IProjectDataVersioningService>(), Is.Not.Null);
                Assert.That(scope.ServiceProvider.GetService<IElementNavigationService>(), Is.Not.Null);
                Assert.That(scope.ServiceProvider.GetService<IQueryService>(), Is.Not.Null);
                Assert.That(scope.ServiceProvider.GetService<IProjectUsageService>(), Is.Not.Null);
                Assert.That(scope.ServiceProvider.GetService<IExternalRelationshipService>(), Is.Not.Null);
            }

            application.Migrator.Verify(migrator => migrator.MigrateAsync(It.IsAny<CancellationToken>()), Times.Once);

            using var client = application.CreateClient();
            using var health = await client.GetAsync("/healthz");

            Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }
}
