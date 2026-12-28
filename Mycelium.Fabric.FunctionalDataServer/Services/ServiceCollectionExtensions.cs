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

    using FluentValidation;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.Common.DependencyInjection;
    using Mycelium.SDK.Validation;

    /// <summary>
    /// Registers the Functional Data service layer: the managed-value provider, the change processor, the containment chain validator, the
    /// acting-user resolver, the generated services, their provider and the validators.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers, as scoped, <see cref="ManagedValueProvider"/> under <see cref="IManagedValueProvider"/> and <see cref="IActingUserSetter"/>, both
            /// returning the instance of the scope, <see cref="ThingServiceProvider"/> under <see cref="IThingServiceProvider"/>,
            /// <see cref="ThingChangeProcessor"/> under <see cref="IThingChangeProcessor"/>, <see cref="ContainmentChainValidator"/> under
            /// <see cref="IContainmentChainValidator"/>, <see cref="ActingUserResolver"/> under <see cref="IActingUserResolver"/>, and, through the generated
            /// <see cref="ThingServiceCollectionExtensions"/>.<c>AddThingServices</c>, the service of each concrete class once, returned as the instance of
            /// the scope under its <c>I&lt;ConcreteClass&gt;Service</c> and its <see cref="IThingService{TThing}"/>; registers, as
            /// singletons, the stateless validators of the <c>Mycelium.SDK.Validation</c> assembly, each under its <see cref="IValidator{T}"/> interface.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is null.</exception>
            /// <exception cref="InvalidOperationException">Two validators would be registered under the same interface.</exception>
            public IServiceCollection AddFunctionalDataServices()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddScoped<ManagedValueProvider>();
                services.AddScoped<IManagedValueProvider>(serviceProvider => serviceProvider.GetRequiredService<ManagedValueProvider>());
                services.AddScoped<IActingUserSetter>(serviceProvider => serviceProvider.GetRequiredService<ManagedValueProvider>());
                services.AddScoped<IThingServiceProvider, ThingServiceProvider>();
                services.AddScoped<IThingChangeProcessor, ThingChangeProcessor>();
                services.AddScoped<IContainmentChainValidator, ContainmentChainValidator>();
                services.AddScoped<IActingUserResolver, ActingUserResolver>();

                return services.AddThingServices()
                    .AddImplementationsOf<IValidator>(ServiceLifetime.Singleton, typeof(ThingValidator<>).Assembly);
            }
        }
    }
}
