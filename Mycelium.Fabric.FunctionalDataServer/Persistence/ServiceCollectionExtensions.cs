// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;

    using FluentValidation;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.Common.DependencyInjection;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.Serializer.Json;
    using Mycelium.SDK.Validation;

    /// <summary>
    /// Registers Functional Data access: the JSON serializers, the generated data access objects, their provider, the generic read repository, the
    /// managed-value provider, the transaction handler, the generated validators, the generated services and their provider.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers, as singletons, the stateless JSON <see cref="ISerializer"/> and <see cref="IDeSerializer"/> injected into the data access objects,
            /// and every generated validator of the <c>Mycelium.SDK.Validation</c> assembly under its <see cref="IValidator{T}"/> interface, which are
            /// stateless and touch no database; registers, as scoped so that no scope shares database access with another, every <see cref="IBaseDao"/>
            /// implementation of this assembly under its <see cref="IDao{TDto}"/> interface, <see cref="DaoProvider"/> under <see cref="IDaoProvider"/>,
            /// <see cref="ThingRepository"/> under <see cref="IThingRepository"/>, <see cref="ManagedValueProvider"/> under
            /// <see cref="IManagedValueProvider"/> and <see cref="IActingUserSetter"/>, both resolving the same instance of a scope, so that the acting
            /// user recorded in a scope is the one its data access objects read, <see cref="DatabaseHandler"/> under <see cref="IDatabaseHandler"/>,
            /// every <see cref="IThingService"/> implementation of this assembly under its <c>I&lt;ConcreteClass&gt;Service</c> interface, and
            /// <see cref="ThingServiceProvider"/> under <see cref="IThingServiceProvider"/>.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is null.</exception>
            /// <exception cref="InvalidOperationException">
            /// Two data access objects, two services or two validators implement the same interface.
            /// </exception>
            public IServiceCollection AddFunctionalDataAccess()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddSingleton<ISerializer, Serializer>();
                services.AddSingleton<IDeSerializer, DeSerializer>();
                services.AddScoped<IDaoProvider, DaoProvider>();
                services.AddScoped<IThingRepository, ThingRepository>();
                services.AddScoped<ManagedValueProvider>();
                services.AddScoped<IManagedValueProvider>(serviceProvider => serviceProvider.GetRequiredService<ManagedValueProvider>());
                services.AddScoped<IActingUserSetter>(serviceProvider => serviceProvider.GetRequiredService<ManagedValueProvider>());
                services.AddScoped<IDatabaseHandler, DatabaseHandler>();
                services.AddScoped<IThingServiceProvider, ThingServiceProvider>();

                return services.AddImplementationsOf<IBaseDao>(ServiceLifetime.Scoped)
                    .AddImplementationsOf<IThingService>(ServiceLifetime.Scoped)
                    .AddImplementationsOf<IValidator>(ServiceLifetime.Singleton, typeof(ThingValidator<>).Assembly);
            }
        }
    }
}
