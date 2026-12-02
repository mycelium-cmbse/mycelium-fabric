// ------------------------------------------------------------------------------------------------
//  <copyright file="CascadeDeleteEffectIntegrationTestFixture.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Extensions;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class CascadeDeleteEffectIntegrationTestFixture
    {
        private ServiceProvider services;

        private AsyncServiceScope scope;

        private IDisposable projectScopeExit;

        private IProjectDataVersioningService versioning;

        private Guid projectId;

        private Commit modelCommit;

        private Namespace root;

        private OwningMembership rootMembership;

        private Namespace package;

        private OwningMembership packageMembership;

        private Namespace leaf;

        private Namespace outside;

        private Dependency incoming;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.services = new ServiceCollection()
                .AddSingleton<DbDataSource>(PostgreSqlTestHost.DataSource)
                .AddLogging()
                .AddFakeLogging()
                .AddRequiredServices()
                .AddCoreDataAccess()
                .AddCoreDataServices()
                .AddPimServices()
                .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.services.DisposeAsync();
        }

        [SetUp]
        public async Task SetUp()
        {
            this.scope = this.services.CreateAsyncScope();
            this.versioning = this.Get<IProjectDataVersioningService>();

            var project = await this.Get<IProjectService>().CreateProjectAsync(new Project { Name = $"cascade {Guid.NewGuid()}" }, CancellationToken.None);
            this.projectId = project.Value.Id;
            this.projectScopeExit = this.Get<IProjectScope>().Enter(this.projectId);

            this.root = RepositoryTestContext.CreateNamespace("root");
            this.package = RepositoryTestContext.CreateNamespace("package");
            this.leaf = RepositoryTestContext.CreateNamespace("leaf");
            this.outside = RepositoryTestContext.CreateNamespace("outside");
            this.rootMembership = Own(this.root, this.package);
            this.packageMembership = Own(this.package, this.leaf);
            this.incoming = new Dependency { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Client = [this.outside.Id], Supplier = [this.leaf.Id] };

            var created = await this.CommitAsync(RepositoryTestContext.Version(this.root), RepositoryTestContext.Version(this.rootMembership),
                RepositoryTestContext.Version(this.package), RepositoryTestContext.Version(this.packageMembership), RepositoryTestContext.Version(this.leaf),
                RepositoryTestContext.Version(this.outside), RepositoryTestContext.Version(this.incoming));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            this.modelCommit = created.Value;
        }

        [TearDown]
        public async Task TearDown()
        {
            this.projectScopeExit.Dispose();
            await this.scope.DisposeAsync();
        }

        [Test]
        public async Task VerifyCreateCommitAsyncDeletesTheOwnedSubtree()
        {
            var commit = await this.CommitAsync(RepositoryTestContext.Deletion(this.root.Id));

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await this.DeletedIdentitiesAsync(commit.Value.Id),
                    Is.EquivalentTo([this.root.Id, this.rootMembership.Id, this.package.Id, this.packageMembership.Id, this.leaf.Id, this.incoming.Id]));

                Assert.That(await this.ElementIdsAsync(commit.Value.Id), Is.EquivalentTo([this.outside.Id]));
                Assert.That(await this.ElementIdsAsync(this.modelCommit.Id), Has.Count.EqualTo(7));
            }
        }

        [Test]
        public async Task VerifyCreateCommitAsyncKeepsAnElementMovedOutOfTheSubtree()
        {
            var outsideMembership = Own(this.outside, this.leaf);

            var commit = await this.CommitAsync(RepositoryTestContext.Deletion(this.root.Id), RepositoryTestContext.Version(outsideMembership),
                RepositoryTestContext.Version(this.outside), RepositoryTestContext.Version(this.leaf));

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await this.DeletedIdentitiesAsync(commit.Value.Id),
                    Is.EquivalentTo([this.root.Id, this.rootMembership.Id, this.package.Id, this.packageMembership.Id]));

                Assert.That(await this.ElementIdsAsync(commit.Value.Id), Is.EquivalentTo([this.outside.Id, outsideMembership.Id, this.leaf.Id, this.incoming.Id]));
            }
        }

        [Test]
        public async Task VerifyCreateCommitAsyncRejectsAnUpdateInsideTheSubtree()
        {
            this.leaf.DeclaredName = "renamed";

            var commit = await this.CommitAsync(RepositoryTestContext.Deletion(this.root.Id), RepositoryTestContext.Version(this.leaf));
            var head = await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(commit.FirstError.Code, Is.EqualTo(DependentUpdatedError.Code));
                Assert.That(head.Value.Id, Is.EqualTo(this.modelCommit.Id));
            }
        }

        private static OwningMembership Own(Namespace owner, Namespace owned)
        {
            var membership = new OwningMembership
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = owner.Id, OwnedRelatedElement = [owned.Id]
            };

            owner.OwnedRelationship.Add(membership.Id);
            owned.OwningRelationship = membership.Id;

            return membership;
        }

        private Task<ErrorOr<Commit>> CommitAsync(params DataVersion[] change)
        {
            return this.versioning.CreateCommitAsync(change, null, new Commit { OwningProject = this.projectId }, CancellationToken.None);
        }

        private async Task<List<Guid>> DeletedIdentitiesAsync(Guid commitId)
        {
            var deleted = await this.versioning.GetCommitChangeAsync(this.projectId, commitId, [ChangeType.DELETED], new QueryParameters(), CancellationToken.None);

            return [.. deleted.Value.Records.Select(version => version.Identity.Id)];
        }

        private async Task<List<Guid>> ElementIdsAsync(Guid commitId)
        {
            var elements = await this.Get<IElementNavigationService>().GetElementsAsync(this.projectId, commitId, new QueryParameters(), CancellationToken.None);

            return [.. elements.Value.Records.Select(element => element.Id)];
        }

        private T Get<T>() => this.scope.ServiceProvider.GetRequiredService<T>();
    }
}
