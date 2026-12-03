// ------------------------------------------------------------------------------------------------
//  <copyright file="DataDaoProviderTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Data
{
    using System;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Core;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class DataDaoProviderTestFixture
    {
        private Mock<IElementDaoProvider> elementDaoProvider;

        private Mock<IElementDao> namespaceDao;

        private DataDaoProvider provider;

        [SetUp]
        public void SetUp()
        {
            this.namespaceDao = new Mock<IElementDao>();
            this.elementDaoProvider = new Mock<IElementDaoProvider>(MockBehavior.Strict);
            this.elementDaoProvider.Setup(daoProvider => daoProvider.Resolve(ClassKind.Namespace)).Returns(this.namespaceDao.Object);
            this.elementDaoProvider.Setup(daoProvider => daoProvider.Resolve(It.Is<Type>(type => type == typeof(Namespace)))).Returns(this.namespaceDao.Object);
            this.elementDaoProvider.Setup(daoProvider => daoProvider.ClassKindsOf(typeof(IData))).Returns([ClassKind.Namespace]);
            this.elementDaoProvider.Setup(daoProvider => daoProvider.ClassKindsOf(typeof(ProjectUsage))).Returns([]);

            this.provider = new DataDaoProvider(this.elementDaoProvider.Object, [new ExternalDataDao(), new ExternalRelationshipDao(), new ProjectUsageDao()]);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new DataDaoProvider(null, []), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new DataDaoProvider(this.elementDaoProvider.Object, null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public void VerifyClassKindsOf()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.provider.ClassKindsOf(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(this.provider.ClassKindsOf(typeof(IData)),
                    Is.EquivalentTo([ClassKind.Namespace, ClassKind.ExternalData, ClassKind.ExternalRelationship, ClassKind.ProjectUsage]));
                Assert.That(this.provider.ClassKindsOf(typeof(ProjectUsage)), Is.EqualTo([ClassKind.ProjectUsage]));
            }
        }

        [Test]
        public void VerifyResolve()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.provider.Resolve(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(this.provider.Resolve(ClassKind.ProjectUsage), Is.TypeOf<ProjectUsageDao>());
                Assert.That(this.provider.Resolve(typeof(ExternalRelationship)), Is.TypeOf<ExternalRelationshipDao>());
                Assert.That(this.provider.Resolve(ClassKind.Namespace), Is.SameAs(this.namespaceDao.Object));
                Assert.That(this.provider.Resolve(typeof(Namespace)), Is.SameAs(this.namespaceDao.Object));
            }
        }
    }
}
