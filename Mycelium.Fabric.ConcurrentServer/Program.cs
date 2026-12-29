// ------------------------------------------------------------------------------------------------
//  <copyright file="Program.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer
{
    using System;
    using System.Data.Common;
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.AspNetCore.WebUtilities;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.ConcurrentServer.Extensions;
    using Mycelium.Fabric.ConcurrentServer.Hosting;
    using Mycelium.Fabric.ConcurrentServer.Http;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    using Npgsql;

    /// <summary>
    /// Entry class of this application
    /// </summary>
    public static class Program
    {
        /// <summary>
        /// Entry method of this application
        /// </summary>
        /// <param name="args">The launch arguments</param>
        /// <exception cref="InvalidOperationException">The connection string to the SysML v2 database is not configured.</exception>
        /// <exception cref="OptionsValidationException">
        /// The <see cref="PaginationOptions"/>, the <see cref="HeadPartitionReclaimerOptions"/>, the <see cref="ProjectDataVersioningOptions"/>, the
        /// <see cref="ElementGraphOptions"/> or the <c>ReverseProxy:KnownNetwork</c> are not valid when the host starts.
        /// </exception>
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddLogging();
            builder.Services.AddExceptionHandler<NegotiatedExceptionHandler>();
            builder.Services.AddRequiredServices().AddCoreDataAccess().AddCoreDataServices().AddElementGraphs().AddPimServices().AddStandardLibraries()
                .AddReverseProxyOptions(builder.Configuration);
            builder.Services.AddHealthChecks();

            builder.Services.AddOptions<PaginationOptions>().BindConfiguration(PaginationOptions.SectionName).ValidateOnStart();
            builder.Services.AddSingleton<IValidateOptions<PaginationOptions>, PaginationOptionsValidator>();
            builder.Services.AddOptions<HeadPartitionReclaimerOptions>().BindConfiguration(HeadPartitionReclaimerOptions.SectionName).ValidateOnStart();
            builder.Services.AddSingleton<IValidateOptions<HeadPartitionReclaimerOptions>, HeadPartitionReclaimerOptionsValidator>();            builder.Services.AddOptions<ProjectDataVersioningOptions>().BindConfiguration(ProjectDataVersioningOptions.SectionName).ValidateOnStart();
            builder.Services.AddSingleton<IValidateOptions<ProjectDataVersioningOptions>, ProjectDataVersioningOptionsValidator>();
            builder.Services.AddOptions<ElementGraphOptions>().BindConfiguration(ElementGraphOptions.SectionName).ValidateOnStart();
            builder.Services.AddSingleton<IValidateOptions<ElementGraphOptions>, ElementGraphOptionsValidator>();

            var schemaConnectionString = builder.Configuration.GetConnectionString(SqlSchemaMigrator.ConnectionStringName);

            if (string.IsNullOrWhiteSpace(schemaConnectionString))
            {
                throw new InvalidOperationException($"The '{SqlSchemaMigrator.ConnectionStringName}' connection string is required.");
            }

            // The history arms of the head reads inflate estimated costs past the JIT thresholds, and compiling then dominates each commit.
            var connection = new NpgsqlConnectionStringBuilder(schemaConnectionString);
            connection.Options = $"-c jit=off {connection.Options}".TrimEnd();

            var dataSource = NpgsqlDataSource.Create(connection.ConnectionString);

            builder.Services.AddSingleton(dataSource);
            builder.Services.AddSingleton<DbDataSource>(dataSource);
            builder.Services.AddSingleton<ISqlSchemaMigrator, SqlSchemaMigrator>();
            builder.Services.AddHostedService<SqlSchemaInitializer>();
            builder.Services.AddHostedService<HeadPartitionReclaimer>();
            builder.Services.AddHostedService<ElementGraphCacheCompactor>();
            builder.Services.AddHostedService<StandardLibraryProvisioner>();

            var app = builder.Build();

            app.UseForwardedHeaders();
            app.UseExceptionHandler(_ => { });
            app.UseStatusCodePages(NegotiateStatusCodeAsync);
            app.UseRouting();
            app.UseMiddleware<ProjectScopeMiddleware>();
            app.MapHealthChecks("/healthz").WithName("healthz");
            app.MapCarter();

            app.Run();
        }

        /// <summary>
        /// Gives a bodiless error response raised outside the handlers, such as an unmatched route, the OpenAPI <c>Error</c> model.
        /// </summary>
        /// <param name="context">The <see cref="StatusCodeContext"/> of the response.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        private static Task NegotiateStatusCodeAsync(StatusCodeContext context)
        {
            var response = context.HttpContext.Response;
            var request = context.HttpContext.Request;

            return response.NegotiateErrorAsync(response.StatusCode, $"{ReasonPhrases.GetReasonPhrase(response.StatusCode)}: {request.Method} {request.Path}");
        }
    }
}
