// ------------------------------------------------------------------------------------------------
//  <copyright file="DataIdentityRepositoryTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Integration
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Repositories;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM.DTO;

    [TestFixture]
    [Category("Integration")]
    public class DataIdentityRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private IDataIdentityRepository repository;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<IDataIdentityRepository>();
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.context.DisposeAsync();
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var element = RepositoryTestContext.CreateNamespace("package");
            var created = RepositoryTestContext.Version(element);
            var deleted = RepositoryTestContext.Deletion(element.Id);
            var first = await this.context.CommitAsync(project.Id, [root.Id], created);
            await this.context.CommitAsync(project.Id, [first.Id], deleted);

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, element.Id, CancellationToken.None));
            var missing = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, Guid.NewGuid(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read.Value.Version, Is.EqualTo([created.Id, deleted.Id]));
                Assert.That(missing.FirstError.Code, Is.EqualTo("dataIdentity.notFound"));
            }
        }

        [Test]
        public void VerifyCreateAsync()
        {
            Assert.That(() => this.repository.CreateAsync(new Mock<IDataStoreTransaction>().Object, new DataIdentity(), CancellationToken.None),
                Throws.TypeOf<NotSupportedException>());
        }

        [Test]
        public void VerifyUpdateAsync()
        {
            Assert.That(() => this.repository.UpdateAsync(new Mock<IDataStoreTransaction>().Object, new DataIdentity(), CancellationToken.None),
                Throws.TypeOf<NotSupportedException>());
        }

        [Test]
        public void VerifyDeleteAsync()
        {
            Assert.That(() => this.repository.DeleteAsync(new Mock<IDataStoreTransaction>().Object, Guid.NewGuid(), CancellationToken.None),
                Throws.TypeOf<NotSupportedException>());
        }
    }
}
