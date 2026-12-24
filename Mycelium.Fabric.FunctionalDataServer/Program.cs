// ------------------------------------------------------------------------------------------------
//  <copyright file="Program.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer
{
    using System;
    using System.Diagnostics.CodeAnalysis;
    using System.Linq;
    using System.Runtime.ExceptionServices;
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.AspNetCore.WebUtilities;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Identity;
    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;

    using Npgsql;

    /// <summary>
    /// Hosts the Functional Data microservice and its awaited database initialization.
    /// </summary>
    [ExcludeFromCodeCoverage]
    public static class Program
    {
        /// <summary>
        /// Builds the host, initializes the Functional Data database and runs the host until shutdown.
        /// </summary>
        /// <param name="args">The command-line configuration arguments.</param>
        /// <returns>A task that completes when the host stops.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// The connection string is missing, blank or malformed, a required Keycloak setting is missing or blank, or host construction or database
        /// initialization fails.
        /// </exception>
        /// <exception cref="OperationCanceledException">Startup or execution is canceled.</exception>
        public static async Task Main(string[] args)
        {
            using var host = CreateHost(args);

            await host.RunAsync();
        }

        /// <summary>
        /// Builds, without starting it, the web host with the data source, the awaited database initialization, the Functional Data access and service registrations,
        /// the HTTP surface and the identity provider access, then resolves the data source from a scope of the built host so that a rejected connection string is
        /// logged and stops startup, and checks the required Keycloak settings, of which a missing or blank one is logged and stops startup as well.
        /// Once both checks pass, the request pipeline is configured: negotiated error answers, routing, authentication and authorization, and
        /// the Carter modules. A request the authorization policy rejects is answered without a body, which the status code pages fill with the
        /// interface control document <c>Error</c> model.
        /// </summary>
        /// <param name="args">The command-line configuration arguments.</param>
        /// <returns>The built host.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// The connection string is missing, blank or malformed, a required Keycloak setting is missing or blank, or host construction fails.
        /// </exception>
        internal static WebApplication CreateHost(string[] args)
        {
            ArgumentNullException.ThrowIfNull(args);

            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddSingleton(serviceProvider => CreateDataSource(serviceProvider.GetRequiredService<IConfiguration>()));
            builder.Services.AddSingleton<IFunctionalDataInitializer, FunctionalDataInitializer>();
            builder.Services.AddHostedService<FunctionalDataInitializationService>();
            builder.Services.AddFunctionalDataAccess();
            builder.Services.AddFunctionalDataServices();
            builder.Services.AddFunctionalDataHttp();
            builder.Services.AddFunctionalDataIdentity();

            var host = builder.Build();

            var rejection = ResolveDataSource(host);

            if (rejection != null)
            {
                // The host is disposed as the rethrown rejection leaves this scope.
                using IHost rejectedHost = host;

                rejection.Throw();
            }

            var settingRejection = CheckKeycloakSettings(host);

            if (settingRejection != null)
            {
                using IHost rejectedHost = host;

                throw settingRejection;
            }

            host.UseExceptionHandler(_ => { });
            host.UseStatusCodePages(NegotiateStatusCodeAsync);
            host.UseRouting();
            host.UseAuthentication();
            host.UseAuthorization();
            host.MapCarter();

            return host;
        }

        /// <summary>
        /// Gives a bodiless error response raised outside the handlers, such as an unmatched route, the interface control document <c>Error</c> model.
        /// </summary>
        /// <param name="context">The <see cref="StatusCodeContext"/> of the response.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        private static Task NegotiateStatusCodeAsync(StatusCodeContext context)
        {
            var response = context.HttpContext.Response;
            var request = context.HttpContext.Request;

            return response.NegotiateErrorAsync(response.StatusCode, $"{ReasonPhrases.GetReasonPhrase(response.StatusCode)}: {request.Method} {request.Path}");
        }

        /// <summary>
        /// Resolves the data source from a scope of the built host and logs, through the host's logger, a connection string the data source rejects.
        /// </summary>
        /// <param name="host">The built host, not yet started.</param>
        /// <returns>
        /// <see langword="null"/> when the data source resolves; otherwise the captured rejection, to be rethrown unchanged once the host is disposed.
        /// </returns>
        private static ExceptionDispatchInfo ResolveDataSource(WebApplication host)
        {
            using var scope = host.Services.CreateScope();

            try
            {
                scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();

                return null;
            }
            catch (InvalidOperationException exception)
            {
                var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Program));

                logger.LogError(exception, "The Functional Data server cannot start because its connection string was rejected.");

                return ExceptionDispatchInfo.Capture(exception);
            }
        }

        /// <summary>
        /// Resolves <see cref="KeycloakOptions"/> from a scope of the built host, checks that its required settings are given and logs, through the host's logger,
        /// the first one that is missing or blank.
        /// </summary>
        /// <param name="host">The built host, not yet started.</param>
        /// <returns>
        /// <see langword="null"/> when every required setting is given; otherwise the rejection, which names the setting and never its value, to be thrown.
        /// </returns>
        private static InvalidOperationException CheckKeycloakSettings(WebApplication host)
        {
            using var scope = host.Services.CreateScope();

            var options = scope.ServiceProvider.GetRequiredService<IOptions<KeycloakOptions>>().Value;

            (string Name, string Value)[] requiredSettings =
            [
                (nameof(KeycloakOptions.BaseAddress), options.BaseAddress),
                (nameof(KeycloakOptions.Realm), options.Realm),
                (nameof(KeycloakOptions.ClientId), options.ClientId),
                (nameof(KeycloakOptions.ClientSecret), options.ClientSecret)
            ];

            var rejectedSetting = requiredSettings.Where(setting => string.IsNullOrWhiteSpace(setting.Value))
                .Select(setting => $"{KeycloakOptions.SectionName}:{setting.Name}")
                .FirstOrDefault();

            if (rejectedSetting == null)
            {
                return null;
            }

            var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Program));

            if (logger.IsEnabled(LogLevel.Error))
            {
                logger.LogError("The Functional Data server cannot start because its {Setting} setting is missing or blank", rejectedSetting);
            }

            return new InvalidOperationException($"The '{rejectedSetting}' setting is required.");
        }

        /// <summary>
        /// Creates the data source of the Functional Data database from the connection string in the host's configuration.
        /// </summary>
        /// <param name="configuration">The host's configuration.</param>
        /// <returns>The data source, which the host's container owns and disposes with the host.</returns>
        /// <exception cref="InvalidOperationException">
        /// The connection string is missing or blank, or it is malformed, in which case the Npgsql exception is the inner exception.
        /// </exception>
        private static NpgsqlDataSource CreateDataSource(IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString(FunctionalDataInitializer.ConnectionStringName);

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException($"The '{FunctionalDataInitializer.ConnectionStringName}' connection string is required.");
            }

            try
            {
                return NpgsqlDataSource.Create(connectionString);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException($"The '{FunctionalDataInitializer.ConnectionStringName}' connection string is malformed.", exception);
            }
        }
    }
}
