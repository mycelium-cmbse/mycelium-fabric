// ------------------------------------------------------------------------------------------------
//  <copyright file="DataVersionRepositoryTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Integration
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Root.Annotations;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class DataVersionRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private IDataVersionRepository repository;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<IDataVersionRepository>();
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
            var (usedProject, usedRoot, _) = await this.context.CreateProjectAsync();
            var (_, otherRoot, _) = await this.context.CreateProjectAsync();
            var element = RepositoryTestContext.CreateNamespace("package");
            var usage = new ProjectUsage { Id = Guid.NewGuid(), UsedProject = usedProject.Id, UsedProjectCommit = usedRoot.Id };
            var first = await this.context.CommitAsync(project.Id, [root.Id], RepositoryTestContext.Version(element), RepositoryTestContext.Version(usage));
            var second = await this.context.CommitAsync(project.Id, [first.Id], RepositoryTestContext.Version(element), RepositoryTestContext.Deletion(usage.Id));

            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var unknownCommit = await this.repository.CreateAsync(transaction,
                new DataVersion { Id = Guid.NewGuid(), Commit = Guid.NewGuid(), Identity = new DataIdentity { Id = element.Id }, Payload = element }, CancellationToken.None);
            var otherKind = await this.repository.CreateAsync(transaction,
                new DataVersion { Id = Guid.NewGuid(), Commit = second.Id, Identity = new DataIdentity { Id = element.Id }, Payload = new Comment { Id = element.Id } },
                CancellationToken.None);
            var unknownDeletion = await this.repository.CreateAsync(transaction,
                new DataVersion { Id = Guid.NewGuid(), Commit = second.Id, Identity = new DataIdentity { Id = Guid.NewGuid() } }, CancellationToken.None);
            var otherProject = await this.repository.CreateAsync(transaction,
                new DataVersion { Id = Guid.NewGuid(), Commit = otherRoot.Id, Identity = new DataIdentity { Id = element.Id }, Payload = element }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.CreateAsync(transaction, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM sysml2.data_identity WHERE id = @id AND class_kind = @class_kind",
                    new NpgsqlParameter("id", element.Id), new NpgsqlParameter("class_kind", (short)ClassKind.Namespace)), Is.EqualTo(1));
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM sysml2.element_version WHERE identity_id = @id",
                    new NpgsqlParameter("id", element.Id)), Is.EqualTo(2));
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM sysml2.element_version WHERE identity_id = @id AND class_kind = @class_kind AND tombstone",
                    new NpgsqlParameter("id", usage.Id), new NpgsqlParameter("class_kind", (short)ClassKind.ProjectUsage)), Is.EqualTo(1));
                Assert.That(unknownCommit.FirstError.Code, Is.EqualTo("dataVersion.commit.unknown"));
                Assert.That(otherKind.FirstError.Code, Is.EqualTo("dataVersion.identity.kind"));
                Assert.That(unknownDeletion.FirstError.Code, Is.EqualTo("dataVersion.identity.unknown"));
                Assert.That(otherProject.FirstError.Code, Is.EqualTo("dataVersion.identity.project"));
            }
        }

        [Test]
        public async Task VerifyCreateChangeAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var (otherProject, otherRoot, _) = await this.context.CreateProjectAsync();
            var shared = RepositoryTestContext.CreateNamespace("shared library element");

            await using var first = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            await using var second = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);
            await using var foreign = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var firstCommit = await this.CreateCommitAsync(first, project.Id, root.Id);
            var secondCommit = await this.CreateCommitAsync(second, project.Id, root.Id);
            var foreignCommit = await this.CreateCommitAsync(foreign, otherProject.Id, otherRoot.Id);

            var firstCreated = await this.repository.CreateChangeAsync(first, [VersionAt(firstCommit, shared)], CancellationToken.None);
            var secondCreating = this.repository.CreateChangeAsync(second, [VersionAt(secondCommit, shared)], CancellationToken.None);
            var foreignCreating = this.repository.CreateChangeAsync(foreign, [VersionAt(foreignCommit, shared)], CancellationToken.None);
            var delay = Task.Delay(TimeSpan.FromMilliseconds(300));
            var waitedForTheFirst = await Task.WhenAny(secondCreating, foreignCreating, delay) == delay;

            await first.CommitAsync(CancellationToken.None);
            var secondCreated = await secondCreating;
            var foreignCreated = await foreignCreating;
            await second.CommitAsync(CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(firstCreated.IsError, Is.False);
                Assert.That(waitedForTheFirst, Is.True);
                Assert.That(secondCreated.IsError, Is.False);
                Assert.That(foreignCreated.FirstError.Code, Is.EqualTo("dataVersion.identity.project"));
                Assert.That(await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM sysml2.element_version WHERE identity_id = @id",
                    new NpgsqlParameter("id", shared.Id)), Is.EqualTo(2));
                Assert.That(this.context.Get<FakeLogCollector>().GetSnapshot(),
                    Has.Exactly(1).Matches<FakeLogRecord>(record => record.Level == LogLevel.Debug
                                                                   && record.StructuredState.Contains(new("AdoptedIdentityCount", "1"))));
            }
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var element = RepositoryTestContext.CreateNamespace("package");
            var relationship = new ExternalRelationship
            {
                Id = Guid.NewGuid(), ElementEnd = element.Id, ExternalDataEnd = Guid.NewGuid(), Language = "OSLC", Specification = "the specification"
            };
            var externalData = new ExternalData { Id = relationship.ExternalDataEnd, ResourceIdentifier = "https://example.com/requirement" };
            var elementVersion = RepositoryTestContext.Version(element);
            var relationshipVersion = RepositoryTestContext.Version(relationship);
            var externalDataVersion = RepositoryTestContext.Version(externalData);
            var commit = await this.context.CommitAsync(project.Id, [root.Id], elementVersion, externalDataVersion, relationshipVersion);
            var deletion = RepositoryTestContext.Deletion(element.Id);
            await this.context.CommitAsync(project.Id, [commit.Id], deletion);

            var readElement = await this.ReadAsync(elementVersion.Id);
            var readRelationship = await this.ReadAsync(relationshipVersion.Id);
            var readExternalData = await this.ReadAsync(externalDataVersion.Id);
            var readDeletion = await this.ReadAsync(deletion.Id);
            var missing = await this.ReadAsync(Guid.NewGuid());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(readElement.Value.Commit, Is.EqualTo(commit.Id));
                Assert.That(readElement.Value.Identity.Id, Is.EqualTo(element.Id));
                Assert.That(((Namespace)readElement.Value.Payload).DeclaredName, Is.EqualTo("package"));
                Assert.That(readRelationship.Value.Payload, Is.TypeOf<ExternalRelationship>());
                Assert.That(readExternalData.Value.Payload, Is.TypeOf<ExternalData>());
                Assert.That(readDeletion.Value.Payload, Is.Null);
                Assert.That(readDeletion.Value.Identity.Id, Is.EqualTo(element.Id));
                Assert.That(missing.FirstError.Code, Is.EqualTo("dataVersion.notFound"));
            }
        }

        [Test]
        public async Task VerifyReadByIdsAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var (otherProject, otherRoot, _) = await this.context.CreateProjectAsync();
            var element = RepositoryTestContext.CreateNamespace("package");
            var elementVersion = RepositoryTestContext.Version(element);
            var deletion = RepositoryTestContext.Deletion(element.Id);
            var foreignVersion = RepositoryTestContext.Version(RepositoryTestContext.CreateNamespace("foreign package"));
            var commit = await this.context.CommitAsync(project.Id, [root.Id], elementVersion);
            await this.context.CommitAsync(project.Id, [commit.Id], deletion);
            await this.context.CommitAsync(otherProject.Id, [otherRoot.Id], foreignVersion);

            var versions = await this.ReadByIdsAsync(project.Id, [elementVersion.Id, deletion.Id, foreignVersion.Id, Guid.NewGuid()]);
            var none = await this.ReadByIdsAsync(project.Id, []);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdsAsync(transaction, project.Id, null, CancellationToken.None)),
                    Throws.TypeOf<ArgumentNullException>());
                Assert.That(versions.Value.Select(version => version.Id), Is.EquivalentTo([elementVersion.Id, deletion.Id]));
                Assert.That(versions.Value.Single(version => version.Id == elementVersion.Id).Payload, Is.TypeOf<Namespace>());
                Assert.That(versions.Value.Single(version => version.Id == deletion.Id).Payload, Is.Null);
                Assert.That(none.Value, Is.Empty);
            }
        }

        [Test]
        public async Task VerifyReadByFilterAsync()
        {
            var (project, root, _) = await this.context.CreateProjectAsync();
            var element = RepositoryTestContext.CreateNamespace("package");
            var first = await this.context.CommitAsync(project.Id, [root.Id], RepositoryTestContext.Version(element));
            var second = await this.context.CommitAsync(project.Id, [first.Id], RepositoryTestContext.Version(element));

            var versions = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByFilterAsync(transaction, SearchFilter.EqualTo("identity", element.Id),
                new QueryParameters(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(versions.Value.Records.Select(version => version.Commit), Is.EqualTo([first.Id, second.Id]));
                Assert.That(versions.Value.Records.Select(version => version.Payload), Has.All.TypeOf<Namespace>());
            }
        }

        [Test]
        public void VerifyUpdateAsync()
        {
            Assert.That(() => this.repository.UpdateAsync(new Mock<IDataStoreTransaction>().Object, new DataVersion(), CancellationToken.None),
                Throws.TypeOf<NotSupportedException>());
        }

        [Test]
        public void VerifyDeleteAsync()
        {
            Assert.That(() => this.repository.DeleteAsync(new Mock<IDataStoreTransaction>().Object, Guid.NewGuid(), CancellationToken.None),
                Throws.TypeOf<NotSupportedException>());
        }

        private static DataVersion VersionAt(Guid commitId, Namespace payload) =>
            new() { Id = Guid.NewGuid(), Commit = commitId, Identity = new DataIdentity { Id = payload.Id }, Payload = payload };

        private async Task<Guid> CreateCommitAsync(ISqlTransaction transaction, Guid projectId, Guid previousCommitId)
        {
            var commit = new Commit { Id = Guid.NewGuid(), OwningProject = projectId, Created = this.context.NextCreated(), PreviousCommits = [previousCommitId] };

            await this.context.Get<ICommitRepository>().CreateAsync(transaction, commit, CancellationToken.None);

            return commit.Id;
        }

        private Task<ErrorOr<DataVersion>> ReadAsync(Guid versionId) =>
            RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, versionId, CancellationToken.None));

        private Task<ErrorOr<IReadOnlyList<DataVersion>>> ReadByIdsAsync(Guid projectId, Guid[] versionIds) =>
            RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdsAsync(transaction, projectId, versionIds, CancellationToken.None));
    }
}
