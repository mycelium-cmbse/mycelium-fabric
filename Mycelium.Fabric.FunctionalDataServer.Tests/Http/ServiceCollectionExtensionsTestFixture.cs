// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceCollectionExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Http
{
    using System;
    using System.Linq;

    using Carter;

    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceCollectionExtensionsTestFixture
    {
        [Test]
        public void VerifyAddFunctionalDataHttp()
        {
            Assert.That(() => ((IServiceCollection)null).AddFunctionalDataHttp(), Throws.TypeOf<ArgumentNullException>());

            var services = new ServiceCollection();

            Assert.That(services.AddFunctionalDataHttp(), Is.SameAs(services));

            var moduleTypes = typeof(ApiBase).Assembly.GetTypes().Where(type => typeof(ICarterModule).IsAssignableFrom(type) && !type.IsAbstract).ToList();

            using (Assert.EnterMultipleScope())
            {
                // Carter's own negotiator is replaced, so a single negotiator writes every payload.
                Assert.That(services.Where(descriptor => descriptor.ServiceType == typeof(IResponseNegotiator)).Select(descriptor => descriptor.ImplementationType),
                    Is.EqualTo([typeof(JsonResponseNegotiator)]));

                Assert.That(services.Count(descriptor => descriptor.ServiceType == typeof(IExceptionHandler) && descriptor.ImplementationType == typeof(NegotiatedExceptionHandler)),
                    Is.EqualTo(1));

                Assert.That(moduleTypes, Has.Count.EqualTo(7));
                Assert.That(moduleTypes, Is.SubsetOf(services.Where(descriptor => descriptor.ServiceType == typeof(ICarterModule)).Select(descriptor => descriptor.ImplementationType)));
            }
        }
    }
}
