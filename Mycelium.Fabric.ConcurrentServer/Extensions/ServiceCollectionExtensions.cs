// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Extensions
{
    using System;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.HttpOverrides;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.Common.DependencyInjection;
    using Mycelium.Fabric.ConcurrentServer.Library;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Core;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Serialization;
    using Mycelium.Fabric.ConcurrentServer.Services;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.SDK.Library;

    using SysML2.NET.Serializer.Json;

    using ZiggyCreatures.Caching.Fusion;

    using IModelLibraryLoader = SysML2.NET.Serializer.Xmi.IModelLibraryLoader;
    using ModelLibraryLoader = SysML2.NET.Serializer.Xmi.ModelLibraryLoader;

    /// <summary>
    /// Registers the services of the concurrent server with the dependency injection container.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <param name="services">The service collection the registrations are added to.</param>
        extension(IServiceCollection services)
        {
            /// <summary>
            /// Registers the SQL <see cref="IDataStoreTransactionFactory"/>, and per request the <see cref="IDatabaseHandler"/>, the
            /// <see cref="IDataDao"/> of every metaclass and API data record with the providers that resolve them, and every repository.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is <c>null</c>.</exception>
            /// <remarks>
            /// The <c>DbDataSource</c> of the SysML v2 database and the SysML2.NET JSON serializers are registered elsewhere.
            /// </remarks>
            public IServiceCollection AddCoreDataAccess()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddSingleton<IDataStoreTransactionFactory, SqlTransactionFactory>();
                services.AddScoped<IDatabaseHandler, DatabaseHandler>();
                services.AddImplementationsOf<IElementDao>();
                services.AddScoped<IElementDaoProvider, ElementDaoProvider>();
                services.AddEnumerableImplementationsOf<IApiDataDao>();
                services.AddScoped<IDataDaoProvider, DataDaoProvider>();
                services.AddScoped<IDataPayloadReader, DataPayloadReader>();
                services.AddImplementationsOf<IBaseRepository>();

                return services;
            }

            /// <summary>
            /// Registers the <see cref="IChangeExpander"/> and <see cref="IChangeValidator"/>, the <see cref="ICoreDataServiceProvider"/> they
            /// dispatch through, the <see cref="ICoreDataService{TElement}"/> of every metaclass, and every <see cref="IElementEffect"/> and <see cref="IElementRule"/>.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is <c>null</c>.</exception>
            /// <remarks>
            /// Every <see cref="IElementEffect"/> and <see cref="IElementRule"/> of this assembly is found by scan and registered as a singleton, like
            /// the services that hold it.
            /// </remarks>
            public IServiceCollection AddCoreDataServices()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddSingleton(typeof(ICoreDataService<>), typeof(CoreDataService<>));
                services.AddEnumerableImplementationsOf<IElementEffect>(ServiceLifetime.Singleton);
                services.AddEnumerableImplementationsOf<IElementRule>(ServiceLifetime.Singleton);
                services.AddSingleton<ICoreDataServiceProvider, CoreDataServiceProvider>();
                services.AddSingleton<IChangeExpander, ChangeExpander>();
                services.AddSingleton<IChangeValidator, ChangeValidator>();
                services.AddSingleton<IReferenceCatalog, ReferenceCatalog>();

                return services;
            }

            /// <summary>
            /// Registers the <see cref="IFusionCache"/> of the element graphs over the size-limited <see cref="IElementGraphMemoryCache"/>, the
            /// <see cref="ILibraryGraphRegistry"/> of the standard library graphs, and the per-request <see cref="IElementGraphProvider"/> that reads through them.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is <c>null</c>.</exception>
            /// <remarks>
            /// A cache with a size limit refuses an entry without a size, so every default entry, the tag entries included, is given one.
            /// </remarks>
            public IServiceCollection AddElementGraphs()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddSingleton<IElementGraphMemoryCache, ElementGraphMemoryCache>();
                services.AddSingleton<ILibraryGraphRegistry, LibraryGraphRegistry>();

                services.AddFusionCache(LibraryGraphRegistry.CacheName).AsKeyedServiceByCacheName();

                services.AddFusionCache(ElementGraphProvider.CacheName)
                    .WithMemoryCache(serviceProvider => serviceProvider.GetRequiredService<IElementGraphMemoryCache>())
                    .WithOptions((serviceProvider, options) =>
                    {
                        options.DefaultEntryOptions = new FusionCacheEntryOptions(serviceProvider.GetRequiredService<IOptions<ElementGraphOptions>>().Value.Duration) { Size = 1 };
                        options.TagsDefaultEntryOptions.Size = 1;
                    })
                    .AsKeyedServiceByCacheName();

                services.AddScoped<IElementGraphProvider, ElementGraphProvider>();

                return services;
            }

            /// <summary>
            /// Registers per request every PIM service of Systems Modeling API and Services 1.0 §7.2, which the API modules resolve, with the
            /// <see cref="IPermissionService"/> they consult, its <see cref="IActorScope"/>, every <see cref="IPermissionPolicy"/> as a singleton, and the
            /// <see cref="IStandardLibraryCatalog"/> of the read-only library projects.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is <c>null</c>.</exception>
            public IServiceCollection AddPimServices()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddImplementationsOf<IBaseService>();
                services.AddScoped<IActorScope, ActorScope>();
                services.AddScoped<IPermissionService, PermissionService>();
                services.AddEnumerableImplementationsOf<IPermissionPolicy>(ServiceLifetime.Singleton);
                services.AddSingleton<IStandardLibraryCatalog, StandardLibraryCatalog>();

                return services;
            }

            /// <summary>
            /// Registers the Carter modules, the SysML2.NET JSON serializers with the request body readers built on them,
            /// <see cref="JsonResponseNegotiator"/> as the only response negotiator, and the per-request <see cref="IProjectScope"/>.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <remarks>
            /// The negotiators Carter registers itself are removed, since its default one writes any <c>*json</c> media type without the SysML2.NET serializers.
            /// </remarks>
            public IServiceCollection AddRequiredServices()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddSingleton<ISerializer, Serializer>();
                services.AddSingleton<IDeSerializer, DeSerializer>();
                services.AddSingleton<IRequestBodyDeserializer, JsonRequestBodyDeserializer>();
                services.AddSingleton<IRequestBodyReader, RequestBodyReader>();
                services.AddScoped<IProjectScope, ProjectScope>();

                services.AddCarter();
                services.RemoveAll<IResponseNegotiator>();
                services.AddSingleton<IResponseNegotiator, JsonResponseNegotiator>();

                return services;
            }

            /// <summary>
            /// Trusts the <c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c> headers of a single proxy hop from the optional
            /// <c>ReverseProxy:KnownNetwork</c> CIDR network, validated at start-up.
            /// </summary>
            /// <param name="configuration">The application configuration holding the trusted network.</param>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection or the configuration is <c>null</c>.</exception>
            public IServiceCollection AddReverseProxyOptions(IConfiguration configuration)
            {
                ArgumentNullException.ThrowIfNull(services);
                ArgumentNullException.ThrowIfNull(configuration);

                var knownNetworkValue = configuration["ReverseProxy:KnownNetwork"];
                var isKnownNetworkValid = System.Net.IPNetwork.TryParse(knownNetworkValue, out var knownNetwork);

                services.AddOptions<ForwardedHeadersOptions>()
                    .Configure(options =>
                    {
                        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                        options.RequireHeaderSymmetry = true;

                        if (isKnownNetworkValid)
                        {
                            options.KnownIPNetworks.Add(knownNetwork);
                        }
                    })
                    .Validate(_ => string.IsNullOrWhiteSpace(knownNetworkValue) || isKnownNetworkValid, "ReverseProxy:KnownNetwork must be a valid CIDR network.")
                    .ValidateOnStart();

                return services;
            }

            /// <summary>
            /// Registers the <see cref="IStandardLibraryReader"/> with the SysML2.NET <see cref="IModelLibraryLoader"/> it reads a release with; the
            /// <see cref="IStandardLibraryCatalog"/> they rely on comes from <see cref="AddPimServices"/>.
            /// </summary>
            /// <returns>The same service collection, so that registrations chain.</returns>
            /// <exception cref="ArgumentNullException">The service collection is <c>null</c>.</exception>
            public IServiceCollection AddStandardLibraries()
            {
                ArgumentNullException.ThrowIfNull(services);

                services.AddSingleton<IModelLibraryLoader>(serviceProvider => new ModelLibraryLoader(serviceProvider.GetRequiredService<ILoggerFactory>()));
                services.AddSingleton<IStandardLibraryReader, StandardLibraryReader>();

                return services;
            }
        }
    }
}
