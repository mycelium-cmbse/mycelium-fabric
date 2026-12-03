// ------------------------------------------------------------------------------------------------
//  <copyright file="DataPayloadReaderTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Data
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class DataPayloadReaderTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        [Test]
        public void VerifyConstructor()
        {
            Assert.That(() => new DataPayloadReader(null), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyReadAsync()
        {
            var transaction = new Mock<ISqlTransaction>(MockBehavior.Strict);
            var namespaceDao = new Mock<IDataDao>(MockBehavior.Strict);
            var usageDao = new Mock<IDataDao>(MockBehavior.Strict);
            var provider = new Mock<IDataDaoProvider>(MockBehavior.Strict);
            provider.Setup(daoProvider => daoProvider.Resolve(ClassKind.Namespace)).Returns(namespaceDao.Object);
            provider.Setup(daoProvider => daoProvider.Resolve(ClassKind.ProjectUsage)).Returns(usageDao.Object);

            var package = new Namespace { Id = Guid.NewGuid() };
            var usage = new ProjectUsage { Id = Guid.NewGuid() };
            var packageVersion = new StoredVersion(ProjectId, Guid.NewGuid(), package.Id, ClassKind.Namespace);
            var packageEarlierVersion = new StoredVersion(ProjectId, Guid.NewGuid(), package.Id, ClassKind.Namespace);
            var earlierPackage = new Namespace { Id = package.Id };
            var usageVersion = new StoredVersion(ProjectId, Guid.NewGuid(), usage.Id, ClassKind.ProjectUsage);

            namespaceDao.Setup(dao => dao.ReadAsync(transaction.Object, ProjectId, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == packageVersion.VersionId),
                It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IData>>([package]));
            namespaceDao.Setup(dao => dao.ReadAsync(transaction.Object, ProjectId, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == packageEarlierVersion.VersionId),
                It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IData>>([earlierPackage]));
            usageDao.Setup(dao => dao.ReadAsync(transaction.Object, ProjectId, It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == usageVersion.VersionId),
                It.IsAny<CancellationToken>())).ReturnsAsync(Error.Unexpected("store.failure"));

            var reader = new DataPayloadReader(provider.Object);

            var payloads = await reader.ReadAsync(transaction.Object, [packageVersion, packageEarlierVersion], CancellationToken.None);
            var failed = await reader.ReadAsync(transaction.Object, [usageVersion], CancellationToken.None);
            var none = await reader.ReadAsync(transaction.Object, [], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => reader.ReadAsync(null, [], CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => reader.ReadAsync(transaction.Object, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(payloads.Value[packageVersion.VersionId], Is.SameAs(package));
                Assert.That(payloads.Value[packageEarlierVersion.VersionId], Is.SameAs(earlierPackage));
                Assert.That(failed.FirstError.Code, Is.EqualTo("store.failure"));
                Assert.That(none.Value, Is.Empty);
            }
        }
    }
}
