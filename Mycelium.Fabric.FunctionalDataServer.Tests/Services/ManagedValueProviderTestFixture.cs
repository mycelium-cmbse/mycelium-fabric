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
        public void VerifyTryQueryActingUserId()
        {
            var queried = Guid.NewGuid();

            Assert.That(() => this.provider.TryQueryActingUserId(out queried), Throws.Nothing);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.provider.TryQueryActingUserId(out queried), Is.False);
                Assert.That(queried, Is.EqualTo(Guid.Empty));
            }

            var actingUserId = Guid.NewGuid();

            this.provider.SetActingUserId(actingUserId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.provider.TryQueryActingUserId(out queried), Is.True);
                Assert.That(queried, Is.EqualTo(actingUserId));
            }
        }

        [Test]
        public void VerifySetActingUserId()
        {
            Assert.That(() => this.provider.SetActingUserId(Guid.Empty),
                Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("actingUserId"));

            var actingUserId = Guid.NewGuid();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.provider.SetActingUserId(actingUserId), Throws.Nothing);
                Assert.That(this.provider.TryQueryActingUserId(out var queried), Is.True);
                Assert.That(queried, Is.EqualTo(actingUserId));
            }
        }
    }
}
