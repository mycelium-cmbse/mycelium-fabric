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

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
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

            List<Type> typeRepositoryInterfaces = [.. services.Select(descriptor => descriptor.ServiceType).Where(IsTypeRepositoryInterface)];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(services.Select(descriptor => descriptor.ServiceType).Where(IsDaoInterface), Is.EquivalentTo(ExpectedDaos.Keys));
                Assert.That(typeRepositoryInterfaces, Is.Not.Empty);

                Assert.That(services.Where(descriptor => SingletonServices.Contains(descriptor.ServiceType)).Select(descriptor => descriptor.Lifetime),
                    Is.EqualTo(new[] { ServiceLifetime.Singleton, ServiceLifetime.Singleton }));

                Assert.That(services.Where(descriptor => !SingletonServices.Contains(descriptor.ServiceType)).Select(descriptor => descriptor.Lifetime),
                    Is.All.EqualTo(ServiceLifetime.Scoped));

                Assert.That(services.Select(descriptor => descriptor.ServiceType).Where(type => type.Name.Contains("ManagedValue") || type.Name.Contains("ActingUser")),
                    Is.Empty);
            }

            // A data source that is never connected, so that the transaction handler resolves.
            using var dataSource = NpgsqlDataSource.Create("Host=localhost;Port=1");

            services.AddSingleton(dataSource);

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
            using var scope = provider.CreateScope();

            foreach (var (serviceType, implementationType) in ExpectedDaos)
            {
                Assert.That(scope.ServiceProvider.GetRequiredService(serviceType), Is.TypeOf(implementationType));
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(provider.GetRequiredService<ISerializer>(), Is.TypeOf<Serializer>());
                Assert.That(provider.GetRequiredService<IDeSerializer>(), Is.TypeOf<DeSerializer>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IDaoProvider>(), Is.TypeOf<DaoProvider>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IRepositoryProvider>(), Is.TypeOf<RepositoryProvider>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IThingRepository>(), Is.TypeOf<ThingRepository>());
                Assert.That(scope.ServiceProvider.GetRequiredService<IDatabaseHandler>(), Is.TypeOf<DatabaseHandler>());
            }

            var daoProvider = scope.ServiceProvider.GetRequiredService<IDaoProvider>();
            var repositoryProvider = scope.ServiceProvider.GetRequiredService<IRepositoryProvider>();

            foreach (var daoInterface in services.Select(descriptor => descriptor.ServiceType).Where(IsDaoInterface))
            {
                var classKind = daoInterface.GetGenericArguments()[0].Name[1..];

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(daoProvider.Resolve(classKind), Is.SameAs(scope.ServiceProvider.GetRequiredService(daoInterface)), classKind);
                    Assert.That(repositoryProvider.TryResolve(classKind, out var repository), Is.False, classKind);
                    Assert.That(repository, Is.Null, classKind);
                    Assert.That(repositoryProvider.TryQueryConcreteClassKinds(classKind, out var concreteClassKinds), Is.False, classKind);
                    Assert.That(concreteClassKinds, Is.Null, classKind);
                }
            }

            foreach (var typeRepositoryInterface in typeRepositoryInterfaces)
            {
                var abstractInterface = typeRepositoryInterface.GetGenericArguments()[0];
                var classKind = abstractInterface.Name[1..];

                List<string> expectedConcreteClassKinds =
                [
                    .. ExpectedDaos.Keys.Select(daoInterface => daoInterface.GetGenericArguments()[0]).Where(abstractInterface.IsAssignableFrom)
                        .Select(concreteInterface => concreteInterface.Name[1..]).Order(StringComparer.Ordinal)
                ];

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(repositoryProvider.TryResolve(classKind, out var repository), Is.True, classKind);
                    Assert.That(repository, Is.SameAs(scope.ServiceProvider.GetRequiredService(typeRepositoryInterface)), classKind);
                    Assert.That(repositoryProvider.Resolve(classKind), Is.SameAs(repository), classKind);
                    Assert.That(repositoryProvider.TryQueryConcreteClassKinds(classKind, out var concreteClassKinds), Is.True, classKind);
                    Assert.That(concreteClassKinds, Is.EqualTo(expectedConcreteClassKinds), classKind);
                }
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => daoProvider.Resolve("UnknownClass"), Throws.ArgumentException);
                Assert.That(() => repositoryProvider.Resolve("User"), Throws.ArgumentException);
                Assert.That(() => repositoryProvider.TryQueryConcreteClassKinds(null, out _), Throws.ArgumentNullException);
            }
        }

        private static bool IsDaoInterface(Type type)
        {
            return type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(IDao<>);
        }

        private static bool IsTypeRepositoryInterface(Type type)
        {
            return type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(ITypeRepository<>);
        }
    }
}
