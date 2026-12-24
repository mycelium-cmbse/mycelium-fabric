// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using FluentValidation;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;

    using Npgsql;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceCollectionExtensionsTestFixture
    {
        [Test]
        public void VerifyAddFunctionalDataServices()
        {
            Assert.That(() => Mycelium.Fabric.FunctionalDataServer.Services.ServiceCollectionExtensions.AddFunctionalDataServices(null),
                Throws.ArgumentNullException);

            var services = new ServiceCollection();

            Assert.That(services.AddFunctionalDataServices(), Is.SameAs(services));

            List<Type> serviceInterfaces = [.. services.Select(descriptor => descriptor.ServiceType).Where(IsServiceInterface)];
            List<Type> validatorInterfaces = [.. services.Select(descriptor => descriptor.ServiceType).Where(IsValidatorInterface)];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(serviceInterfaces, Is.Not.Empty);
                Assert.That(validatorInterfaces, Has.Count.EqualTo(serviceInterfaces.Count));

                Assert.That(services.Where(descriptor => IsValidatorInterface(descriptor.ServiceType)).Select(descriptor => descriptor.Lifetime),
                    Is.All.EqualTo(ServiceLifetime.Singleton));

                Assert.That(services.Where(descriptor => !IsValidatorInterface(descriptor.ServiceType)).Select(descriptor => descriptor.Lifetime),
                    Is.All.EqualTo(ServiceLifetime.Scoped));

                Assert.That(services.Where(descriptor => descriptor.ServiceType == typeof(IThingChangeProcessor)).Select(descriptor => descriptor.Lifetime),
                    Is.EqualTo(new[] { ServiceLifetime.Scoped }));

                Assert.That(services.Where(descriptor => descriptor.ServiceType == typeof(IContainmentChainValidator)).Select(descriptor => descriptor.Lifetime),
                    Is.EqualTo(new[] { ServiceLifetime.Scoped }));

                Assert.That(services.Where(descriptor => descriptor.ServiceType == typeof(IActingUserResolver)).Select(descriptor => descriptor.Lifetime),
                    Is.EqualTo(new[] { ServiceLifetime.Scoped }));
            }

            // A data source that is never connected, so that the data access the services depend on resolves.
            using var dataSource = NpgsqlDataSource.Create("Host=localhost;Port=1");

            services.AddSingleton(dataSource);
            services.AddLogging();
            services.AddFunctionalDataAccess();

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
            using var scope = provider.CreateScope();

            var thingServiceProvider = scope.ServiceProvider.GetRequiredService<IThingServiceProvider>();
            var managedValueProvider = scope.ServiceProvider.GetRequiredService<IManagedValueProvider>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(thingServiceProvider, Is.TypeOf<ThingServiceProvider>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IThingChangeProcessor>(), Is.TypeOf<ThingChangeProcessor>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IContainmentChainValidator>(), Is.TypeOf<ContainmentChainValidator>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IActingUserResolver>(), Is.TypeOf<ActingUserResolver>());
                Assert.That(managedValueProvider, Is.TypeOf<ManagedValueProvider>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IActingUserSetter>(), Is.SameAs(managedValueProvider));
            }

            foreach (var serviceInterface in serviceInterfaces)
            {
                var classKind = serviceInterface.Name[1..^"Service".Length];
                var service = scope.ServiceProvider.GetRequiredService(serviceInterface);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(service.GetType().Name, Is.EqualTo($"{classKind}Service"));
                    Assert.That(thingServiceProvider.Resolve(classKind), Is.SameAs(service), classKind);
                    Assert.That(typeof(IThingService).IsAssignableFrom(serviceInterface), Is.False, classKind);
                }
            }

            foreach (var validatorInterface in validatorInterfaces)
            {
                Assert.That(provider.GetRequiredService(validatorInterface), Is.InstanceOf(validatorInterface));
            }

            Assert.That(() => thingServiceProvider.Resolve("UnknownClass"), Throws.ArgumentException);
        }

        private static bool IsServiceInterface(Type type)
        {
            return type.IsInterface && !type.IsGenericType
                && type.GetInterfaces().Any(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IBaseService<>));
        }

        private static bool IsValidatorInterface(Type type)
        {
            return type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(IValidator<>);
        }
    }
}
