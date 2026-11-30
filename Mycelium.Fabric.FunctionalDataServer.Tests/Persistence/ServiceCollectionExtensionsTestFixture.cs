// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using FluentValidation;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using Npgsql;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceCollectionExtensionsTestFixture
    {
        private static readonly HashSet<Type> SingletonServices = [typeof(ISerializer), typeof(IDeSerializer)];

        private static readonly Dictionary<Type, Type> ExpectedDaos = new()
        {
            [typeof(IDao<IBranchProtectionRule>)] = typeof(BranchProtectionRuleDao),
            [typeof(IDao<IComment>)] = typeof(CommentDao),
            [typeof(IDao<IFunctionalProject>)] = typeof(FunctionalProjectDao),
            [typeof(IDao<IFunctionalProjectPolicy>)] = typeof(FunctionalProjectPolicyDao),
            [typeof(IDao<IOrganization>)] = typeof(OrganizationDao),
            [typeof(IDao<IOrganizationInvitation>)] = typeof(OrganizationInvitationDao),
            [typeof(IDao<IOrganizationMember>)] = typeof(OrganizationMemberDao),
            [typeof(IDao<IOrganizationPolicy>)] = typeof(OrganizationPolicyDao),
            [typeof(IDao<IOwnership>)] = typeof(OwnershipDao),
            [typeof(IDao<IProjectInvitation>)] = typeof(ProjectInvitationDao),
            [typeof(IDao<IProjectMember>)] = typeof(ProjectMemberDao),
            [typeof(IDao<IReply>)] = typeof(ReplyDao),
            [typeof(IDao<IReview>)] = typeof(ReviewDao),
            [typeof(IDao<IUser>)] = typeof(UserDao)
        };

        [Test]
        public void VerifyAddFunctionalDataAccess()
        {
            Assert.That(() => ServiceCollectionExtensions.AddFunctionalDataAccess(null), Throws.ArgumentNullException);

            var services = new ServiceCollection();

            Assert.That(services.AddFunctionalDataAccess(), Is.SameAs(services));

            List<Type> dtoInterfaces = [.. ExpectedDaos.Keys.Select(daoInterface => daoInterface.GetGenericArguments()[0])];
            List<Type> validatorInterfaces = [.. services.Select(descriptor => descriptor.ServiceType).Where(IsValidatorInterface)];
            List<Type> serviceInterfaces = [.. services.Select(descriptor => descriptor.ServiceType).Where(IsServiceInterface)];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(services.Select(descriptor => descriptor.ServiceType).Where(IsDaoInterface), Is.EquivalentTo(ExpectedDaos.Keys));
                Assert.That(validatorInterfaces, Is.EquivalentTo(dtoInterfaces.Select(dtoInterface => typeof(IValidator<>).MakeGenericType(dtoInterface))));
                Assert.That(serviceInterfaces.Select(ClassKindOfService), Is.EquivalentTo(dtoInterfaces.Select(dtoInterface => dtoInterface.Name[1..])));
                Assert.That(services.Where(descriptor => SingletonServices.Contains(descriptor.ServiceType)).Select(descriptor => descriptor.Lifetime),
                    Is.EqualTo(new[] { ServiceLifetime.Singleton, ServiceLifetime.Singleton }));

                Assert.That(services.Where(descriptor => IsValidatorInterface(descriptor.ServiceType)).Select(descriptor => descriptor.Lifetime),
                    Is.All.EqualTo(ServiceLifetime.Singleton));

                Assert.That(services.Where(descriptor => !SingletonServices.Contains(descriptor.ServiceType) && !IsValidatorInterface(descriptor.ServiceType))
                    .Select(descriptor => descriptor.Lifetime), Is.All.EqualTo(ServiceLifetime.Scoped));
            }

            services.AddLogging();
            services.AddSingleton(_ => NpgsqlDataSource.Create("Host=localhost;Port=1;Database=unused"));

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            using var scope = provider.CreateScope();

            foreach (var (serviceType, implementationType) in ExpectedDaos)
            {
                Assert.That(scope.ServiceProvider.GetRequiredService(serviceType), Is.TypeOf(implementationType));
            }

            foreach (var validatorInterface in validatorInterfaces)
            {
                Assert.That(provider.GetRequiredService(validatorInterface), Is.InstanceOf(validatorInterface));
            }

            foreach (var serviceInterface in serviceInterfaces)
            {
                Assert.That(scope.ServiceProvider.GetRequiredService(serviceInterface), Is.InstanceOf(serviceInterface));
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(provider.GetRequiredService<ISerializer>(), Is.TypeOf<Serializer>());
                Assert.That(provider.GetRequiredService<IDeSerializer>(), Is.TypeOf<DeSerializer>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IDaoProvider>(), Is.TypeOf<DaoProvider>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IThingRepository>(), Is.TypeOf<ThingRepository>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IManagedValueProvider>(),
                    Is.TypeOf<ManagedValueProvider>().And.SameAs(scope.ServiceProvider.GetRequiredService<IActingUserSetter>()));

                Assert.That(scope.ServiceProvider.GetRequiredService<IDatabaseHandler>(), Is.TypeOf<DatabaseHandler>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IThingServiceProvider>(), Is.TypeOf<ThingServiceProvider>());
            }

            var daoProvider = scope.ServiceProvider.GetRequiredService<IDaoProvider>();

            foreach (var daoInterface in services.Select(descriptor => descriptor.ServiceType).Where(IsDaoInterface))
            {
                var classKind = daoInterface.GetGenericArguments()[0].Name[1..];

                Assert.That(daoProvider.Resolve(classKind), Is.SameAs(scope.ServiceProvider.GetRequiredService(daoInterface)), classKind);
            }

            Assert.That(() => daoProvider.Resolve("UnknownClass"), Throws.ArgumentException);

            var thingServiceProvider = scope.ServiceProvider.GetRequiredService<IThingServiceProvider>();

            foreach (var serviceInterface in serviceInterfaces)
            {
                var classKind = ClassKindOfService(serviceInterface);

                Assert.That(thingServiceProvider.Resolve(classKind), Is.SameAs(scope.ServiceProvider.GetRequiredService(serviceInterface)), classKind);
            }

            Assert.That(() => thingServiceProvider.Resolve("UnknownClass"), Throws.ArgumentException);
        }

        private static bool IsDaoInterface(Type type)
        {
            return type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(IDao<>);
        }

        private static bool IsValidatorInterface(Type type)
        {
            return type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(IValidator<>);
        }

        private static bool IsServiceInterface(Type type)
        {
            return type is { IsInterface: true } && type != typeof(IThingService) && typeof(IThingService).IsAssignableFrom(type);
        }

        private static string ClassKindOfService(Type serviceInterface)
        {
            return serviceInterface.Name[1..^"Service".Length];
        }
    }
}
