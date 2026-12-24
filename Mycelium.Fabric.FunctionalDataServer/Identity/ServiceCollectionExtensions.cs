// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Identity
{
    using System;
    using System.Net.Http;

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Registers the identity provider access of the Functional Data Service: its settings, its named HTTP client and its client.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Binds <see cref="KeycloakOptions"/> to the <see cref="KeycloakOptions.SectionName"/> section of the configuration, registers the HTTP client
            /// named <see cref="KeycloakIdentityProviderClient.HttpClientName"/>, addressed and timed out as those settings say, and registers
            /// <see cref="KeycloakIdentityProviderClient"/> under <see cref="IIdentityProviderClient"/>, as a singleton since it touches no database and keeps
            /// the access token.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is null.</exception>
            public IServiceCollection AddFunctionalDataIdentity()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddOptions<KeycloakOptions>().BindConfiguration(KeycloakOptions.SectionName);
                services.AddHttpClient(KeycloakIdentityProviderClient.HttpClientName, ConfigureHttpClient);
                services.AddSingleton<IIdentityProviderClient, KeycloakIdentityProviderClient>();

                return services;
            }
        }

        /// <summary>
        /// Gives an HTTP client the address and the time-out of the <see cref="KeycloakOptions"/>.
        /// </summary>
        /// <param name="serviceProvider">The <see cref="IServiceProvider"/> that gives the <see cref="KeycloakOptions"/>.</param>
        /// <param name="httpClient">The <see cref="HttpClient"/> to configure.</param>
        private static void ConfigureHttpClient(IServiceProvider serviceProvider, HttpClient httpClient)
        {
            var options = serviceProvider.GetRequiredService<IOptions<KeycloakOptions>>().Value;

            // Without the closing slash, a relative request path replaces the last segment of the address.
            httpClient.BaseAddress = new Uri($"{options.BaseAddress.TrimEnd('/')}/");
            httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        }
    }
}
