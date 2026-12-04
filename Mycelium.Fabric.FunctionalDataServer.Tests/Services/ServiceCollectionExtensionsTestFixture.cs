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
    using System.Linq;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Services;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceCollectionExtensionsTestFixture
    {
        [Test]
        public void VerifyAddFunctionalDataServices()
        {
            Assert.That(() => ServiceCollectionExtensions.AddFunctionalDataServices(null), Throws.ArgumentNullException);

            var services = new ServiceCollection();

            Assert.That(services.AddFunctionalDataServices(), Is.SameAs(services));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(services.Select(descriptor => descriptor.ServiceType),
                    Is.EquivalentTo(new[] { typeof(ManagedValueProvider), typeof(IManagedValueProvider), typeof(IActingUserSetter) }));

                Assert.That(services.Select(descriptor => descriptor.Lifetime), Is.All.EqualTo(ServiceLifetime.Scoped));
            }

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            using var scope = provider.CreateScope();

            Assert.That(scope.ServiceProvider.GetRequiredService<IManagedValueProvider>(),
                Is.TypeOf<ManagedValueProvider>().And.SameAs(scope.ServiceProvider.GetRequiredService<IActingUserSetter>()));
        }
    }
}
