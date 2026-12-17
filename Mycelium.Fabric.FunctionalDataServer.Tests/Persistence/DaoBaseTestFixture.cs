// ------------------------------------------------------------------------------------------------
//  <copyright file="DaoBaseTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence
{
    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class DaoBaseTestFixture
    {
        private UserDao dao;

        [SetUp]
        public void SetUp()
        {
            this.dao = new UserDao(new Mock<ISerializer>(MockBehavior.Strict).Object, new Mock<IDeSerializer>(MockBehavior.Strict).Object);
        }

        [Test]
        public void VerifyHasIndex()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.dao.HasIndex("email"), Is.True);
                Assert.That(this.dao.HasIndex("externalIdentifier"), Is.True);
                Assert.That(this.dao.HasIndex("unknown"), Is.False);

                // The name is compared ordinally, so a name differing only in case is no index.
                Assert.That(this.dao.HasIndex("Email"), Is.False);
                Assert.That(() => this.dao.HasIndex(null), Throws.ArgumentNullException);
            }
        }
    }
}
