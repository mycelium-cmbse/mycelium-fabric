// ------------------------------------------------------------------------------------------------
//  <copyright file="TagRepositoryTestFixture.cs" company="Starion Group S.A.">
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

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Repositories;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM.DTO;

    [TestFixture]
    [Category("Integration")]
    public class TagRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private ITagRepository repository;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<ITagRepository>();
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.context.DisposeAsync();
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var tag = new Tag { Id = Guid.NewGuid(), Name = "v1", OwningProject = project.Id, TaggedCommit = root.Id, Created = this.context.NextCreated() };

            await RepositoryTestContext.WriteAsync(transaction => this.repository.CreateAsync(transaction, tag, CancellationToken.None));

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, tag.Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read.Value.TaggedCommit, Is.EqualTo(root.Id));
                Assert.That(read.Value.Name, Is.EqualTo("v1"));
            }
        }

        [Test]
        public void VerifyUpdateAsync()
        {
            Assert.That(() => this.repository.UpdateAsync(new Mock<IDataStoreTransaction>().Object, new Tag(), CancellationToken.None),
                Throws.TypeOf<NotSupportedException>());
        }
    }
}
