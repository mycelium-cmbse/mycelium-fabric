// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;

    using Microsoft.Extensions.DependencyInjection;

    /// <summary>
    /// Registers the Functional Data service layer: the managed-value provider that holds the acting user of a unit of work. The persistence layer's
    /// registration is <c>AddFunctionalDataAccess</c>, which registers nothing of the service layer.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers, as scoped, <see cref="ManagedValueProvider"/> under <see cref="IManagedValueProvider"/> and <see cref="IActingUserSetter"/>, both
            /// resolving the same instance of a scope, so that the acting user recorded in a scope is the one the services of that scope read.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is null.</exception>
            public IServiceCollection AddFunctionalDataServices()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddScoped<ManagedValueProvider>();
                services.AddScoped<IManagedValueProvider>(serviceProvider => serviceProvider.GetRequiredService<ManagedValueProvider>());
                services.AddScoped<IActingUserSetter>(serviceProvider => serviceProvider.GetRequiredService<ManagedValueProvider>());

                return services;
            }
        }
    }
}
