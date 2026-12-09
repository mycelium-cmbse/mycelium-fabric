// ------------------------------------------------------------------------------------------------
//  <copyright file="ManagedValueProviderTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Services
{
    using System;

    using Mycelium.Fabric.FunctionalDataServer.Services;

    using NUnit.Framework;

    [TestFixture]
    public class ManagedValueProviderTestFixture
    {
        private ManagedValueProvider provider;

        [SetUp]
        public void SetUp()
        {
            this.provider = new ManagedValueProvider();
        }

        [Test]
        public void VerifyQueryActingUserId()
        {
            Assert.That(this.provider.QueryActingUserId, Throws.InvalidOperationException);

            var actingUserId = Guid.NewGuid();

            this.provider.SetActingUserId(actingUserId);

            Assert.That(this.provider.QueryActingUserId(), Is.EqualTo(actingUserId));
        }

        [Test]
        public void VerifySetActingUserId()
        {
            Assert.That(() => this.provider.SetActingUserId(Guid.Empty),
                Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("actingUserId"));

            var actingUserId = Guid.NewGuid();

            Assert.That(() => this.provider.SetActingUserId(actingUserId), Throws.Nothing);
            Assert.That(this.provider.QueryActingUserId(), Is.EqualTo(actingUserId));
        }
    }
}
