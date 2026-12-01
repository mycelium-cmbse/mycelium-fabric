// ------------------------------------------------------------------------------------------------
//  <copyright file="CommitRepositoryTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Integration
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Repositories;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class CommitRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private ICommitRepository repository;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<ICommitRepository>();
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
            var left = await this.context.CommitAsync(project.Id, [root.Id]);
            var right = await this.context.CommitAsync(project.Id, [root.Id]);
            var element = RepositoryTestContext.CreateNamespace("package");
            var merge = await this.context.CommitAsync(project.Id, [right.Id, left.Id], RepositoryTestContext.Version(element));

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, merge.Id, CancellationToken.None));

            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.CreateAsync(transaction, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(read.Value.OwningProject, Is.EqualTo(project.Id));
                Assert.That(read.Value.Created, Is.EqualTo(merge.Created));
                Assert.That(read.Value.Description, Is.EqualTo("a commit"));
                Assert.That(read.Value.PreviousCommits, Is.EqualTo([right.Id, left.Id]));
                Assert.That(read.Value.Change, Is.EqualTo(merge.Change));
            }
        }

        [Test]
        public async Task VerifyReadByFilterAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var next = await this.context.CommitAsync(project.Id, [root.Id]);
            await this.context.CreateProjectAsync();

            var commits = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByFilterAsync(transaction, SearchFilter.EqualTo("owningProject", project.Id),
                new QueryParameters(), CancellationToken.None));

            Assert.That(commits.Value.Records.Select(commit => commit.Id), Is.EqualTo([root.Id, next.Id]));
        }

        [Test]
        public void VerifyUpdateAsync()
        {
            Assert.That(() => this.repository.UpdateAsync(new Mock<IDataStoreTransaction>().Object, new Commit(), CancellationToken.None),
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
