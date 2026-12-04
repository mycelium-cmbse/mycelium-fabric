// ------------------------------------------------------------------------------------------------
//  <copyright file="ApiDataDaoTestFixture.cs" company="Starion Group S.A.">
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
    using System.Data.Common;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Serialization;

    using Npgsql;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.Serializer.Json;

    [TestFixture]
    [Category("Integration")]
    public class ApiDataDaoTestFixture
    {
        private const string TombstoneCountSql =
            "SELECT count(*) FROM sysml2.element_version WHERE project_id = @project_id AND version_id = @version_id AND tombstone";

        private ServiceProvider services;

        private AsyncServiceScope scope;

        private IDataDaoProvider daoProvider;

        private Guid projectId;

        private Guid usedProjectId;

        private Guid[] usedCommitIds;

        private Guid elementId;

        [OneTimeSetUp]
        public async Task OneTimeSetUp()
        {
            this.services = new ServiceCollection()
                .AddSingleton<DbDataSource>(PostgreSqlTestHost.DataSource)
                .AddSingleton<ISerializer, Serializer>()
                .AddSingleton<IDeSerializer, DeSerializer>()
                .AddFakeLogging()
                .AddCoreDataAccess()
                .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

            this.scope = this.services.CreateAsyncScope();
            this.daoProvider = this.scope.ServiceProvider.GetRequiredService<IDataDaoProvider>();

            this.projectId = await PostgreSqlTestHost.SeedProjectAsync();
            this.usedProjectId = await PostgreSqlTestHost.SeedProjectAsync();
            this.usedCommitIds = [await PostgreSqlTestHost.SeedCommitAsync(this.usedProjectId), await PostgreSqlTestHost.SeedCommitAsync(this.usedProjectId)];
            this.elementId = Guid.NewGuid();

            await PostgreSqlTestHost.SeedIdentitiesAsync(this.projectId, ClassKind.Namespace, [this.elementId]);
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            if (this.services != null)
            {
                await this.scope.DisposeAsync();
                await this.services.DisposeAsync();
            }
        }

        [Test]
        public async Task VerifyWriteAsync()
        {
            var commitId = await PostgreSqlTestHost.SeedCommitAsync(this.projectId);
            ExternalData[] externalData =
            [
                new() { Id = Guid.NewGuid(), ResourceIdentifier = "https://example.com/first" },
                new() { Id = Guid.NewGuid(), ResourceIdentifier = "https://example.com/second" }
            ];
            ExternalRelationship[] relationships =
            [
                new() { Id = Guid.NewGuid(), ElementEnd = this.elementId, ExternalDataEnd = externalData[0].Id, Language = "OCL", Specification = "self.size > 0" },
                new() { Id = Guid.NewGuid(), ElementEnd = this.elementId, ExternalDataEnd = externalData[1].Id }
            ];
            ProjectUsage[] usages =
            [
                new() { Id = Guid.NewGuid(), UsedProject = this.usedProjectId, UsedProjectCommit = this.usedCommitIds[0] },
                new() { Id = Guid.NewGuid(), UsedProject = this.usedProjectId, UsedProjectCommit = this.usedCommitIds[1] }
            ];

            await this.SeedIdentitiesAsync(ClassKind.ExternalData, externalData);
            await this.SeedIdentitiesAsync(ClassKind.ExternalRelationship, relationships);
            await this.SeedIdentitiesAsync(ClassKind.ProjectUsage, usages);

            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var externalDataRead = await this.WriteAndReadAsync(transaction, commitId, ClassKind.ExternalData, externalData);
            var relationshipsRead = await this.WriteAndReadAsync(transaction, commitId, ClassKind.ExternalRelationship, relationships);
            var usagesRead = await this.WriteAndReadAsync(transaction, commitId, ClassKind.ProjectUsage, usages);
            var externalDataDao = this.daoProvider.Resolve(ClassKind.ExternalData);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => externalDataDao.WriteAsync(transaction, this.projectId, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => externalDataDao.WriteAsync(transaction, this.projectId, [CreateVersion(commitId, usages[0])], CancellationToken.None),
                    Throws.TypeOf<ArgumentException>());
                Assert.That(externalDataRead.Value.OrderBy(data => data.Id), Is.EqualTo(externalData.OrderBy(data => data.Id)).UsingPropertiesComparer());
                Assert.That(relationshipsRead.Value.OrderBy(data => data.Id), Is.EqualTo(relationships.OrderBy(data => data.Id)).UsingPropertiesComparer());
                Assert.That(usagesRead.Value.OrderBy(data => data.Id), Is.EqualTo(usages.OrderBy(data => data.Id)).UsingPropertiesComparer());
            }
        }

        [Test]
        public async Task VerifyReadAsync()
        {
            var commitId = await PostgreSqlTestHost.SeedCommitAsync(this.projectId);
            var externalDataDao = this.daoProvider.Resolve(ClassKind.ExternalData);
            var relationshipDao = this.daoProvider.Resolve(ClassKind.ExternalRelationship);
            var live = new ExternalData { Id = Guid.NewGuid(), ResourceIdentifier = "https://example.com/live" };
            var deletedId = Guid.NewGuid();

            await PostgreSqlTestHost.SeedIdentitiesAsync(this.projectId, ClassKind.ExternalData, [live.Id, deletedId]);

            var liveVersion = CreateVersion(commitId, live);
            var tombstoneVersion = new DataVersion { Id = Guid.NewGuid(), Commit = commitId, Identity = new DataIdentity { Id = deletedId } };

            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var written = await externalDataDao.WriteAsync(transaction, this.projectId, [liveVersion, tombstoneVersion], CancellationToken.None);

            var read = await externalDataDao.ReadAsync(transaction, this.projectId, [liveVersion.Id, tombstoneVersion.Id, Guid.NewGuid()], CancellationToken.None);
            var readAsRelationship = await relationshipDao.ReadAsync(transaction, this.projectId, [liveVersion.Id], CancellationToken.None);
            var readInOtherProject = await externalDataDao.ReadAsync(transaction, this.usedProjectId, [liveVersion.Id], CancellationToken.None);
            var readNothing = await externalDataDao.ReadAsync(transaction, this.projectId, [], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => externalDataDao.ReadAsync(null, this.projectId, [liveVersion.Id], CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => externalDataDao.ReadAsync(transaction, this.projectId, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(written.IsError, Is.False);
                Assert.That(read.Value, Is.EqualTo([live]).UsingPropertiesComparer());
                Assert.That(readAsRelationship.Value, Is.Empty);
                Assert.That(readInOtherProject.Value, Is.Empty);
                Assert.That(readNothing.Value, Is.Empty);
            }

            await transaction.CommitAsync(CancellationToken.None);

            Assert.That(await PostgreSqlTestHost.CountAsync(TombstoneCountSql,
                new NpgsqlParameter("project_id", this.projectId), new NpgsqlParameter("version_id", tombstoneVersion.Id)), Is.EqualTo(1));
        }

        private static DataVersion CreateVersion(Guid commitId, IData payload) =>
            new() { Id = Guid.NewGuid(), Commit = commitId, Identity = new DataIdentity { Id = payload.Id }, Payload = payload };

        private Task SeedIdentitiesAsync(ClassKind classKind, IEnumerable<IData> payloads) =>
            PostgreSqlTestHost.SeedIdentitiesAsync(this.projectId, classKind, [.. payloads.Select(payload => payload.Id)]);

        private async Task<ErrorOr<IReadOnlyList<IData>>> WriteAndReadAsync(ISqlTransaction transaction, Guid commitId, ClassKind classKind, IEnumerable<IData> payloads)
        {
            var dao = this.daoProvider.Resolve(classKind);
            DataVersion[] versions = [.. payloads.Select(payload => CreateVersion(commitId, payload))];

            var written = await dao.WriteAsync(transaction, this.projectId, versions, CancellationToken.None);

            return written.IsError ? written.Errors : await dao.ReadAsync(transaction, this.projectId, [.. versions.Select(version => version.Id)], CancellationToken.None);
        }
    }
}
