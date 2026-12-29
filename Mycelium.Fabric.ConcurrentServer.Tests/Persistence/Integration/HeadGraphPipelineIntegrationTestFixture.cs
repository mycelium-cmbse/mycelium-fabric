// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadGraphPipelineIntegrationTestFixture.cs" company="Starion Group S.A.">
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
    using Microsoft.Extensions.Logging.Testing;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.ConcurrentServer.Extensions;
    using Mycelium.Fabric.ConcurrentServer.Hosting;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services;
    using Mycelium.Fabric.ConcurrentServer.Services.Effects;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    using Npgsql;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Core.Classifiers;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Core.Types;
    using SysML2.NET.Core.DTO.Kernel.Associations;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Connections;
    using SysML2.NET.Core.DTO.Systems.DefinitionAndUsage;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class HeadGraphPipelineIntegrationTestFixture
    {
        private const string HeadRowsSql = "SELECT count(*) FROM fabric.head_element WHERE branch_id = @branch";

        private const string HeadDriftSql = """
            SELECT CASE WHEN NOT EXISTS (SELECT 1 FROM sysml2.branch WHERE project_id = @project AND head_commit_id = @commit AND deleted IS NULL) THEN -1 ELSE (
                SELECT count(*)
                FROM sysml2.branch AS branch
                CROSS JOIN LATERAL (
                    (SELECT head.identity_id, head.version_id FROM fabric.head_element AS head WHERE head.branch_id = branch.id
                     EXCEPT SELECT state.identity_id, state.version_id FROM sysml2.resolve_commit_state(@project, @commit) AS state)
                    UNION ALL
                    (SELECT state.identity_id, state.version_id FROM sysml2.resolve_commit_state(@project, @commit) AS state
                     EXCEPT SELECT head.identity_id, head.version_id FROM fabric.head_element AS head WHERE head.branch_id = branch.id)
                ) AS drift
                WHERE branch.project_id = @project AND branch.head_commit_id = @commit AND branch.deleted IS NULL) END
            """;

        private const string HistoricVersionSql = """
            INSERT INTO sysml2.commit (id, project_id, created, model_version_id) VALUES (@commit, @project, clock_timestamp(), 1);
            INSERT INTO sysml2.commit_parent (commit_id, parent_commit_id, ordinal) VALUES (@commit, @parent, 0);

            INSERT INTO sysml2.element_version (project_id, version_id, identity_id, commit_id, class_kind, tombstone, element_id, declared_name, declared_short_name,
                is_implied_included, owning_relationship, stored_json)
            SELECT project_id, @version, identity_id, @commit, class_kind, false, element_id, declared_name, declared_short_name, is_implied_included, owning_relationship,
                stored_json
            FROM sysml2.element_version WHERE project_id = @project AND version_id = @previous;

            INSERT INTO sysml2.relationship_version (project_id, version_id, class_kind, is_implied, owning_related_element)
            SELECT project_id, @version, class_kind, is_implied, owning_related_element FROM sysml2.relationship_version WHERE project_id = @project AND version_id = @previous;

            INSERT INTO sysml2.dependency_client (project_id, version_id, ordinal, target_identity) VALUES (@project, @version, 0, @client);
            INSERT INTO sysml2.dependency_supplier (project_id, version_id, ordinal, target_identity) VALUES (@project, @version, 0, @supplier);
            UPDATE sysml2.branch SET head_commit_id = @commit WHERE id = @branch
            """;

        private static readonly ChangeType[] AllChangeTypes = [ChangeType.CREATED, ChangeType.UPDATED, ChangeType.DELETED];

        private ServiceProvider services;

        private AsyncServiceScope scope;

        private IDisposable projectScopeExit;

        private IProjectDataVersioningService versioning;

        private Guid projectId;

        private Guid mainBranchId;

        private Commit modelCommit;

        private Namespace root;

        private OwningMembership definitionMembership;

        private PartDefinition definition;

        private OwningMembership usageMembership;

        private PartUsage usage;

        private FeatureTyping usageTyping;

        private OwningMembership referrerMembership;

        private PartUsage referrer;

        private FeatureTyping referrerTyping;

        private Dependency dependency;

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

            var project = await this.Get<IProjectService>().CreateProjectAsync(new Project { Name = $"head graph {Guid.NewGuid()}" }, CancellationToken.None);
            this.projectId = project.Value.Id;
            this.mainBranchId = project.Value.DefaultBranch;
            this.projectScopeExit = this.Get<IProjectScope>().Enter(this.projectId);

            this.root = Named<Namespace>("root");
            this.definition = Named<PartDefinition>("definition");
            this.usage = Named<PartUsage>("usage");
            this.referrer = Named<PartUsage>("referrer");
            this.definitionMembership = Own(this.root, this.definition);
            this.usageMembership = Own(this.definition, this.usage);
            this.referrerMembership = Own(this.root, this.referrer);
            this.usageTyping = Typing(this.usage, this.definition);
            this.referrerTyping = Typing(this.referrer, this.definition);
            this.dependency = new Dependency
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.root.Id, Client = [this.referrer.Id], Supplier = [this.definition.Id]
            };

            this.root.OwnedRelationship.Add(this.dependency.Id);

            var created = await this.CommitAsync(null, Version(this.root), Version(this.definitionMembership), Version(this.definition), Version(this.usageMembership),
                Version(this.usage), Version(this.usageTyping), Version(this.referrerMembership), Version(this.referrer), Version(this.referrerTyping),
                Version(this.dependency));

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
        public async Task VerifyCreateCommitAsync()
        {
            var created = Named<Namespace>("created");
            var commit = await this.CommitAsync(null, Version(created));

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            var change = await this.ChangeAsync(commit.Value.Id, ChangeType.CREATED);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(commit.Value.Id.Version, Is.EqualTo(7));
                Assert.That(change.Select(version => version.Identity.Id), Is.EqualTo([created.Id]));
                Assert.That(change[0].Id.Version, Is.EqualTo(7));
            }

            var owned = Named<PartUsage>("owned under a deleted owner");
            var ownedMembership = Own(this.definition, owned);
            var contradictory = await this.CommitAsync(null, Deletion(this.definition.Id), Version(ownedMembership), Version(owned));

            var referencing = new Dependency
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.root.Id, Client = [this.referrer.Id], Supplier = [this.definition.Id]
            };

            var selfContradictoryReference = await this.CommitAsync(null, Deletion(this.definition.Id), Version(referencing));

            var unknownId = Guid.NewGuid();
            var dangling = new Dependency
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.root.Id, Client = [this.referrer.Id], Supplier = [unknownId]
            };

            var unresolved = await this.CommitAsync(null, Version(dangling));

            var head = await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(contradictory.IsError, Is.True);
                Assert.That(contradictory.Errors.Select(error => error.Code), Does.Contain(DependentUpdatedError.Code));
                Assert.That(selfContradictoryReference.Errors.Select(error => error.Code), Does.Contain(DependentUpdatedError.Code));
                Assert.That(unresolved.IsError, Is.True);
                Assert.That(unresolved.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(unresolved.Errors.Select(error => error.Description), Has.Some.Contains(unknownId.ToString()));
                Assert.That(head.Value.Id, Is.EqualTo(commit.Value.Id));
            }

            var renamedReferrer = new PartUsage
            {
                Id = this.referrer.Id, ElementId = this.referrer.ElementId, DeclaredName = "renamed referrer", OwningRelationship = this.referrerMembership.Id,
                OwnedRelationship = [this.referrerTyping.Id]
            };

            var renameAndDelete = await this.CommitAsync(null, Version(renamedReferrer), Deletion(this.dependency.Id));

            Assert.That(renameAndDelete.IsError, Is.False, () => renameAndDelete.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(renameAndDelete.Value.Id, ChangeType.UPDATED)).Select(version => version.Identity.Id),
                    Is.EquivalentTo([this.referrer.Id, this.root.Id]));

                Assert.That((await this.ChangeAsync(renameAndDelete.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EqualTo([this.dependency.Id]));
                Assert.That(await this.ChangeAsync(renameAndDelete.Value.Id, ChangeType.CREATED), Is.Empty);
                Assert.That((await this.ElementsAsync(renameAndDelete.Value.Id))[this.referrer.Id].DeclaredName, Is.EqualTo("renamed referrer"));
                Assert.That(await this.HeadDriftAsync(renameAndDelete.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_FirstOfAProject_HasNoPreviousCommitAndBecomesTheHead()
        {
            await using var projectScope = this.services.CreateAsyncScope();

            var project = await projectScope.ServiceProvider.GetRequiredService<IProjectService>()
                .CreateProjectAsync(new Project { Name = $"without commit {Guid.NewGuid()}" }, CancellationToken.None);

            using var entered = projectScope.ServiceProvider.GetRequiredService<IProjectScope>().Enter(project.Value.Id);
            var versioningService = projectScope.ServiceProvider.GetRequiredService<IProjectDataVersioningService>();

            var created = await versioningService.GetDefaultBranchAsync(project.Value.Id, CancellationToken.None);
            var commits = await versioningService.GetCommitsAsync(project.Value.Id, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.Value.Head, Is.Null);
                Assert.That(commits.Value.Records, Is.Empty);
            }

            var first = await versioningService.CreateCommitAsync([Version(Named<Namespace>("first"))], null, new Commit { OwningProject = project.Value.Id },
                CancellationToken.None);

            Assert.That(first.IsError, Is.False, () => first.FirstError.Description);

            var moved = await versioningService.GetDefaultBranchAsync(project.Value.Id, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first.Value.PreviousCommits, Is.Empty);
                Assert.That(moved.Value.Head, Is.EqualTo(first.Value.Id));
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingAPartDefinition_CascadesPerApi723()
        {
            var commit = await this.CommitAsync(null, Deletion(this.definition.Id));

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            var deleted = await this.ChangeAsync(commit.Value.Id, ChangeType.DELETED);
            var updated = await this.ChangeAsync(commit.Value.Id, ChangeType.UPDATED);
            var everything = await this.ChangeAsync(commit.Value.Id, AllChangeTypes);
            var survivors = updated.ToDictionary(version => version.Identity.Id, version => (IElement)version.Payload);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Select(version => version.Identity.Id), Is.EquivalentTo([
                    this.definition.Id, this.definitionMembership.Id, this.usageMembership.Id, this.usage.Id, this.usageTyping.Id, this.referrerTyping.Id,
                    this.dependency.Id
                ]));

                Assert.That(survivors.Keys, Is.EquivalentTo([this.root.Id, this.referrer.Id]));
                Assert.That(everything, Has.Count.EqualTo(9));
                Assert.That(survivors[this.root.Id].OwnedRelationship, Is.EqualTo([this.referrerMembership.Id]));
                Assert.That(survivors[this.referrer.Id].OwnedRelationship, Is.Empty);
                Assert.That(commit.Value.Id.Version, Is.EqualTo(7));
                Assert.That(everything.Select(version => version.Id.Version), Is.All.EqualTo(7));
                Assert.That(await this.ElementIdsAsync(commit.Value.Id), Is.EquivalentTo([this.root.Id, this.referrerMembership.Id, this.referrer.Id]));
                Assert.That(await this.ElementIdsAsync(this.modelCommit.Id), Has.Count.EqualTo(10));
                Assert.That(await this.HeadDriftAsync(commit.Value.Id), Is.Zero);
            }

            var renamedRoot = new Namespace { Id = this.root.Id, ElementId = this.root.ElementId, DeclaredName = "renamed root", OwnedRelationship = [this.referrerMembership.Id] };
            var staleDeletion = await this.CommitAsync(null, Deletion(this.definition.Id), Version(renamedRoot));

            Assert.That(staleDeletion.IsError, Is.False, () => staleDeletion.FirstError.Description);

            Assert.That((await this.ChangeAsync(staleDeletion.Value.Id, AllChangeTypes)).Select(version => version.Identity.Id), Is.EqualTo([this.root.Id]));

            var historyBefore = await this.versioning.GetCommitsAsync(this.projectId, new QueryParameters(), CancellationToken.None);
            var nothingLeft = await this.CommitAsync(null, Deletion(this.definition.Id));
            var historyAfter = await this.versioning.GetCommitsAsync(this.projectId, new QueryParameters(), CancellationToken.None);
            var headAfter = await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(nothingLeft.IsError, Is.False, () => nothingLeft.FirstError.Description);
                Assert.That(nothingLeft.Value.Id, Is.EqualTo(staleDeletion.Value.Id));
                Assert.That(headAfter.Value.Id, Is.EqualTo(staleDeletion.Value.Id));
                Assert.That(historyAfter.Value.Records, Has.Count.EqualTo(historyBefore.Value.Records.Count));
            }
        }

        [Test]
        public async Task CreateCommitAsync_ReorderingAnOwnersList_KeepsTheClientOrder()
        {
            var reordered = await this.CommitAsync(null, Version(this.RootOwning(this.referrerMembership.Id, this.definitionMembership.Id)));

            Assert.That(reordered.IsError, Is.False, () => reordered.FirstError.Description);
            Assert.That((await this.ElementsAsync(reordered.Value.Id))[this.root.Id].OwnedRelationship,
                Is.EqualTo([this.referrerMembership.Id, this.definitionMembership.Id, this.dependency.Id]));

            var added = Named<Namespace>("added concurrently");
            var addedMembership = new OwningMembership
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.root.Id, OwnedRelatedElement = [added.Id]
            };
            added.OwningRelationship = addedMembership.Id;
            var concurrent = await this.CommitInOwnScopeAsync(added, addedMembership);

            Assert.That(concurrent.Result.IsError, Is.False, () => concurrent.Result.FirstError.Description);
            Assert.That((await this.ElementsAsync(concurrent.Result.Value.Id))[this.root.Id].OwnedRelationship,
                Is.EqualTo([this.referrerMembership.Id, this.definitionMembership.Id, this.dependency.Id, addedMembership.Id]));

            var staleReorder = await this.CommitAsync(null, Version(this.RootOwning(this.definitionMembership.Id, this.referrerMembership.Id)));

            Assert.That(staleReorder.IsError, Is.False, () => staleReorder.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ElementsAsync(staleReorder.Value.Id))[this.root.Id].OwnedRelationship,
                    Is.EqualTo([this.definitionMembership.Id, this.referrerMembership.Id, this.dependency.Id, addedMembership.Id]));

                Assert.That(await this.HeadDriftAsync(staleReorder.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingAnOwnerWhileMovingItsElementOut_KeepsTheMovedElement()
        {
            var movedUsage = new PartUsage
            {
                Id = this.usage.Id, ElementId = this.usage.ElementId, DeclaredName = "moved usage", OwnedRelationship = [.. this.usage.OwnedRelationship]
            };

            var movedRoot = new Namespace { Id = this.root.Id, ElementId = this.root.ElementId, DeclaredName = "root", OwnedRelationship = [.. this.root.OwnedRelationship] };
            var newMembership = Own(movedRoot, movedUsage);

            var commit = await this.CommitAsync(null, Deletion(this.definition.Id), Version(movedRoot), Version(newMembership), Version(movedUsage));

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            var deleted = await this.ChangeAsync(commit.Value.Id, ChangeType.DELETED);
            var elements = await this.ElementsAsync(commit.Value.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Select(version => version.Identity.Id), Is.EquivalentTo([
                    this.definition.Id, this.definitionMembership.Id, this.usageMembership.Id, this.usageTyping.Id, this.referrerTyping.Id, this.dependency.Id
                ]));

                Assert.That(elements.Keys, Is.EquivalentTo([this.root.Id, this.referrerMembership.Id, this.referrer.Id, newMembership.Id, this.usage.Id]));
                Assert.That(elements[this.usage.Id].OwningRelationship, Is.EqualTo(newMembership.Id));
                Assert.That(elements[this.usage.Id].OwnedRelationship, Is.Empty);
                Assert.That(elements[this.root.Id].OwnedRelationship, Is.EquivalentTo([this.referrerMembership.Id, newMembership.Id]));
                Assert.That(await this.HeadDriftAsync(commit.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_ListingDataOfAnotherOwner_MovesItUnlessTheChangeDisagrees()
        {
            var listing = this.RootOwning(this.definitionMembership.Id, this.referrerMembership.Id, this.usageMembership.Id);

            var disagreeing = new OwningMembership
            {
                Id = this.usageMembership.Id, ElementId = this.usageMembership.ElementId, OwningRelatedElement = this.definition.Id, OwnedRelatedElement = [this.usage.Id]
            };

            var rejected = await this.CommitAsync(null, Version(listing), Version(disagreeing));
            var unmoved = await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rejected.Errors.Select(error => error.Code), Is.EqualTo([OwnershipCoherenceEffect.DisagreementCode]));
                Assert.That(unmoved.Value.Id, Is.EqualTo(this.modelCommit.Id));
            }

            var moved = await this.CommitAsync(null, Version(listing));

            Assert.That(moved.IsError, Is.False, () => moved.FirstError.Description);

            var updated = await this.ChangeAsync(moved.Value.Id, ChangeType.UPDATED);
            var elements = await this.ElementsAsync(moved.Value.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.Select(version => version.Identity.Id), Is.EquivalentTo([this.root.Id, this.usageMembership.Id, this.definition.Id]));
                Assert.That(elements[this.root.Id].OwnedRelationship,
                    Is.EqualTo([this.definitionMembership.Id, this.referrerMembership.Id, this.usageMembership.Id, this.dependency.Id]));

                Assert.That(((OwningMembership)elements[this.usageMembership.Id]).OwningRelatedElement, Is.EqualTo(this.root.Id));
                Assert.That(((OwningMembership)elements[this.usageMembership.Id]).OwnedRelatedElement, Is.EqualTo([this.usage.Id]));
                Assert.That(elements[this.definition.Id].OwnedRelationship, Is.Empty);
                Assert.That(await this.HeadDriftAsync(moved.Value.Id), Is.Zero);
            }

            var definitionDeleted = await this.CommitAsync(null, Deletion(this.definition.Id));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(definitionDeleted.IsError, Is.False, () => definitionDeleted.FirstError.Description);
                Assert.That(await this.ElementIdsAsync(definitionDeleted.Value.Id), Does.Contain(this.usageMembership.Id).And.Contain(this.usage.Id));
            }
        }

        [Test]
        public async Task CreateCommitAsync_WithAStaleChangeUnderAnOwnerDeletedEarlier_RestoresTheOwner()
        {
            var deletion = await this.CommitAsync(null, Deletion(this.definition.Id));

            Assert.That(deletion.IsError, Is.False, () => deletion.FirstError.Description);

            var staleDefinition = new PartDefinition
            {
                Id = this.definition.Id, ElementId = this.definition.ElementId, DeclaredName = "renamed", OwningRelationship = this.definitionMembership.Id,
                OwnedRelationship = [this.usageMembership.Id]
            };

            var created = Named<PartUsage>("created under the deleted definition");
            var createdMembership = Own(staleDefinition, created);
            var commit = await this.CommitAsync(null, Version(staleDefinition), Version(createdMembership), Version(created));

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            var change = await this.ChangeAsync(commit.Value.Id, AllChangeTypes);
            var elements = await this.ElementsAsync(commit.Value.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(change.Select(version => version.Identity.Id),
                    Is.EquivalentTo([this.definition.Id, createdMembership.Id, created.Id, this.definitionMembership.Id, this.root.Id]));

                Assert.That(change.Where(version => version.Identity.Id == created.Id).Select(version => version.Id.Version), Is.EqualTo([7]));

                Assert.That(elements.Keys, Is.EquivalentTo([
                    this.root.Id, this.referrerMembership.Id, this.referrer.Id, this.definitionMembership.Id, this.definition.Id, createdMembership.Id, created.Id
                ]));

                Assert.That(elements[this.definition.Id].DeclaredName, Is.EqualTo("renamed"));
                Assert.That(elements[this.definition.Id].OwnedRelationship, Is.EqualTo([createdMembership.Id]));
                Assert.That(elements[this.root.Id].OwnedRelationship, Is.EqualTo([this.referrerMembership.Id, this.definitionMembership.Id]));
                Assert.That(await this.HeadDriftAsync(commit.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_Concurrently_KeepsTheHistoryLinear()
        {
            var commits = await Task.WhenAll(Enumerable.Range(0, 6).Select(index => this.CommitInOwnScopeAsync(Named<Namespace>($"concurrent {index}"))));

            Assert.That(commits.Select(commit => commit.Result.IsError ? commit.Result.FirstError.Code : null), Is.All.Null);

            var history = await this.versioning.GetCommitsAsync(this.projectId, new QueryParameters(), CancellationToken.None);
            var parents = history.Value.Records.SelectMany(commit => commit.PreviousCommits).ToList();
            var head = await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(history.Value.Records.Select(commit => commit.PreviousCommits.Count), Is.All.LessThanOrEqualTo(1));
                Assert.That(parents, Is.Unique);
                Assert.That(parents, Has.Count.EqualTo(history.Value.Records.Count - 1));
                Assert.That(await this.ElementIdsAsync(head.Value.Id), Is.SupersetOf(commits.Select(commit => commit.CreatedId)));
                Assert.That(await this.HeadDriftAsync(head.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task VerifyCreateBranchAsync()
        {
            var feature = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "feature", Head = this.modelCommit.Id },
                CancellationToken.None);

            Assert.That(feature.IsError, Is.False, () => feature.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await HeadRowsAsync(feature.Value.Id), Is.EqualTo(await HeadRowsAsync(this.mainBranchId)));
                Assert.That(await HeadRowsAsync(feature.Value.Id), Is.EqualTo(10));
            }

            var onFeature = await this.CommitAsync(feature.Value.Id, Deletion(this.definition.Id));
            var mainHead = await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(onFeature.IsError, Is.False, () => onFeature.FirstError.Description);
                Assert.That(mainHead.Value.Id, Is.EqualTo(this.modelCommit.Id));
                Assert.That(await this.ElementIdsAsync(mainHead.Value.Id), Has.Count.EqualTo(10));
                Assert.That(await HeadRowsAsync(feature.Value.Id), Is.EqualTo(3));
                Assert.That(await HeadRowsAsync(this.mainBranchId), Is.EqualTo(10));
            }

            var rename = Named<Namespace>("moves main on");
            var moved = await this.CommitAsync(null, Version(rename));
            var atOlderCommit = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "older", Head = this.modelCommit.Id },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(moved.IsError, Is.False, () => moved.FirstError.Description);
                Assert.That(atOlderCommit.IsError, Is.False, () => atOlderCommit.FirstError.Description);
                Assert.That(await HeadRowsAsync(atOlderCommit.Value.Id), Is.EqualTo(10));
                Assert.That(await this.HeadDriftAsync(this.modelCommit.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateBranchAsync_AtACommitTheSourceMovedPast_HoldsTheStateOfThatCommit()
        {
            var elementsAtModel = await HeadElementsOfAsync(this.mainBranchId);
            var referencesAtModel = await HeadReferencesOfAsync(this.mainBranchId);

            var added = Named<Namespace>("added after the model");
            var addedMembership = new OwningMembership
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.root.Id, OwnedRelatedElement = [added.Id]
            };

            added.OwningRelationship = addedMembership.Id;

            var renamedReferrer = new PartUsage
            {
                Id = this.referrer.Id, ElementId = this.referrer.ElementId, DeclaredName = "renamed after the model", OwningRelationship = this.referrerMembership.Id,
                OwnedRelationship = [this.referrerTyping.Id]
            };

            ErrorOr<Commit>[] moves =
            [
                await this.CommitAsync(null, Version(added), Version(addedMembership)),
                await this.CommitAsync(null, Version(renamedReferrer)),
                await this.CommitAsync(null, Deletion(this.usage.Id))
            ];

            Assert.That(moves.Select(move => move.IsError ? move.FirstError.Description : null), Is.All.Null);

            var mainHeadBefore = await HeadElementsOfAsync(this.mainBranchId);
            var branch = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "at the model", Head = this.modelCommit.Id },
                CancellationToken.None);

            Assert.That(branch.IsError, Is.False, () => branch.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await HeadElementsOfAsync(branch.Value.Id), Is.EquivalentTo(elementsAtModel));
                Assert.That(await HeadReferencesOfAsync(branch.Value.Id), Is.EquivalentTo(referencesAtModel));
                Assert.That(await this.HeadDriftAsync(this.modelCommit.Id), Is.Zero);
                Assert.That(await HeadElementsOfAsync(this.mainBranchId), Is.EquivalentTo(mainHeadBefore));
                Assert.That(await this.HeadDriftAsync(moves[^1].Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateBranchAsync_AtACommitWhoseHistoryReferencesDataNotLiveThere_EqualsTheBuiltHead()
        {
            var gone = Named<Namespace>("gone before the historic commit");
            var created = await this.CommitAsync(null, Version(gone));
            var deletedGone = await this.CommitAsync(null, Deletion(gone.Id));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.IsError, Is.False, () => created.FirstError.Description);
                Assert.That(deletedGone.IsError, Is.False, () => deletedGone.FirstError.Description);
            }

            var historicCommitId = Guid.NewGuid();
            var historicVersionId = Guid.NewGuid();
            var previousVersionId = (await HeadElementsOfAsync(this.mainBranchId)).Single(element => element.Identity == this.dependency.Id).Version;

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                var begun = await new HeadRepository().BeginChangeAsync(transaction, this.mainBranchId, CancellationToken.None);

                var written = await transaction.ExecuteNonQueryAsync(HistoricVersionSql,
                [
                    new NpgsqlParameter("commit", historicCommitId), new NpgsqlParameter("project", this.projectId), new NpgsqlParameter("parent", deletedGone.Value.Id),
                    new NpgsqlParameter("version", historicVersionId), new NpgsqlParameter("previous", previousVersionId), new NpgsqlParameter("client", this.referrer.Id),
                    new NpgsqlParameter("supplier", gone.Id), new NpgsqlParameter("branch", this.mainBranchId)
                ], CancellationToken.None);

                var put = await new HeadRepository().PutAsync(transaction, this.mainBranchId, this.projectId,
                    [new HeadElement(this.dependency.Id, historicVersionId, ClassKind.Dependency, this.root.Id, false, true, false,
                        [new HeadReference("client", this.referrer.Id, true)])],
                    CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(begun.IsError, Is.False, () => begun.FirstError.Description);
                    Assert.That(written.IsError, Is.False, () => written.FirstError.Description);
                    Assert.That(put.IsError, Is.False, () => put.FirstError.Description);
                }
            });

            var elementsAtHistoric = await HeadElementsOfAsync(this.mainBranchId);
            var referencesAtHistoric = await HeadReferencesOfAsync(this.mainBranchId);
            var later = await this.CommitAsync(null, Deletion(this.dependency.Id));

            Assert.That(later.IsError, Is.False, () => later.FirstError.Description);

            var copied = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "rewound", Head = historicCommitId },
                CancellationToken.None);

            Assert.That(copied.IsError, Is.False, () => copied.FirstError.Description);

            var copiedElements = await HeadElementsOfAsync(copied.Value.Id);
            var copiedReferences = await HeadReferencesOfAsync(copied.Value.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(copiedElements, Is.EquivalentTo(elementsAtHistoric));
                Assert.That(copiedReferences, Is.EquivalentTo(referencesAtHistoric));
            }

            var parked = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "parked", Head = this.modelCommit.Id },
                CancellationToken.None);

            var defaulted = await this.versioning.SetDefaultBranchAsync(this.projectId, parked.Value.Id, CancellationToken.None);
            var mainDeleted = await this.versioning.DeleteBranchAsync(this.projectId, this.mainBranchId, CancellationToken.None);
            var copiedDeleted = await this.versioning.DeleteBranchAsync(this.projectId, copied.Value.Id, CancellationToken.None);

            var built = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "built", Head = historicCommitId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(defaulted.IsError, Is.False, () => defaulted.FirstError.Description);
                Assert.That(mainDeleted.IsError, Is.False, () => mainDeleted.FirstError.Description);
                Assert.That(copiedDeleted.IsError, Is.False, () => copiedDeleted.FirstError.Description);
                Assert.That(built.IsError, Is.False, () => built.FirstError.Description);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await HeadElementsOfAsync(built.Value.Id), Is.EquivalentTo(copiedElements));
                Assert.That(await HeadReferencesOfAsync(built.Value.Id), Is.EquivalentTo(copiedReferences));
                Assert.That(await this.HeadDriftAsync(historicCommitId), Is.Zero);
            }
        }

        [Test]
        public async Task VerifyDeleteBranchAsync()
        {
            var feature = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "feature", Head = this.modelCommit.Id },
                CancellationToken.None);

            Assert.That(feature.IsError, Is.False, () => feature.FirstError.Description);

            var renamed = await this.CommitAsync(feature.Value.Id, Version(this.RootOwning([.. this.root.OwnedRelationship])));

            Assert.That(renamed.IsError, Is.False, () => renamed.FirstError.Description);

            var deleted = await this.versioning.DeleteBranchAsync(this.projectId, feature.Value.Id, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);
                Assert.That(await PartitionsAsync(feature.Value.Id), Is.EqualTo(2));
                Assert.That(await HeadRowsAsync(feature.Value.Id), Is.EqualTo(10));
                Assert.That(await HeadRowsAsync(this.mainBranchId), Is.EqualTo(10));
            }

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                var corrupted = await transaction.ExecuteNonQueryAsync("DELETE FROM fabric.head_element WHERE branch_id = @branch AND identity_id = @root",
                    [new NpgsqlParameter("branch", feature.Value.Id), new NpgsqlParameter("root", this.root.Id)], CancellationToken.None);

                Assert.That(corrupted.Value, Is.EqualTo(1));
            });

            Assert.That(await this.ElementIdsAsync(renamed.Value.Id), Has.Count.EqualTo(10));

            var reclaimer = new HeadPartitionReclaimer(PostgreSqlTestHost.DataSource, Options.Create(new HeadPartitionReclaimerOptions()),
                new FakeLogger<HeadPartitionReclaimer>());
            var reclaimed = await reclaimer.ReclaimAsync(CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reclaimed, Is.GreaterThanOrEqualTo(2));
                Assert.That(await PartitionsAsync(feature.Value.Id), Is.Zero);
                Assert.That(await PartitionsAsync(this.mainBranchId), Is.EqualTo(2));
                Assert.That(await HeadRowsAsync(this.mainBranchId), Is.EqualTo(10));
                Assert.That(await this.ElementIdsAsync(renamed.Value.Id), Has.Count.EqualTo(10));
            }
        }

        [Test]
        public async Task CreateCommitAsync_BreakingTheOwnershipTree_IsRefused()
        {
            var first = Named<Namespace>("first");
            var second = Named<Namespace>("second");
            var firstMembership = Own(second, first);
            var secondMembership = Own(first, second);
            var mutual = await this.CommitAsync(null, Version(first), Version(firstMembership), Version(second), Version(secondMembership));

            var underDescendant = new OwningMembership
            {
                Id = this.definitionMembership.Id, ElementId = this.definitionMembership.ElementId, OwningRelatedElement = this.usage.Id,
                OwnedRelatedElement = [this.definition.Id]
            };

            var movedUnderDescendant = await this.CommitAsync(null, Version(underDescendant));

            var rootDependency = new Dependency { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Client = [this.referrer.Id], Supplier = [this.definition.Id] };
            var unownedRelationship = await this.CommitAsync(null, Version(rootDependency));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(mutual.Errors.Select(error => error.Code), Is.EqualTo([OwnershipError.CycleCode]));
                Assert.That(mutual.FirstError.Description, Does.Contain(first.Id.ToString()).And.Contain(second.Id.ToString()));
                Assert.That(movedUnderDescendant.Errors.Select(error => error.Code), Is.EqualTo([OwnershipError.CycleCode]));
                Assert.That(movedUnderDescendant.FirstError.Description, Does.Contain(this.definition.Id.ToString()).And.Contain(this.usage.Id.ToString()));
                Assert.That(unownedRelationship.Errors.Select(error => error.Code), Is.EqualTo([OwnershipError.RootCode]));
                Assert.That((await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None)).Value.Id, Is.EqualTo(this.modelCommit.Id));
                Assert.That(await this.HeadDriftAsync(this.modelCommit.Id), Is.Zero);
            }

            var underDefinition = new OwningMembership
            {
                Id = this.referrerMembership.Id, ElementId = this.referrerMembership.ElementId, OwningRelatedElement = this.definition.Id,
                OwnedRelatedElement = [this.referrer.Id]
            };

            var moved = await this.CommitAsync(null, Version(underDefinition));

            Assert.That(moved.IsError, Is.False, () => moved.FirstError.Description);

            var elements = await this.ElementsAsync(moved.Value.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(elements[this.definition.Id].OwnedRelationship, Does.Contain(this.referrerMembership.Id));
                Assert.That(elements[this.root.Id].OwnedRelationship, Does.Not.Contain(this.referrerMembership.Id));
                Assert.That(await this.HeadDriftAsync(moved.Value.Id), Is.Zero);
            }

            var used = await this.CreateUsedProjectAsync();
            var usage = new ProjectUsage { Id = Guid.NewGuid(), UsedProject = used.ProjectId, UsedProjectCommit = used.CommitId };
            var usageCommit = await this.CommitAsync(null, Version(usage));

            Assert.That(usageCommit.IsError, Is.False, () => usageCommit.FirstError.Description);

            var underLibrary = Named<Namespace>("under a used element");
            var libraryMembership = new OwningMembership
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = used.ElementId, OwnedRelatedElement = [underLibrary.Id]
            };

            underLibrary.OwningRelationship = libraryMembership.Id;

            var foreign = await this.CommitAsync(null, Version(libraryMembership), Version(underLibrary));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreign.Errors.Select(error => error.Code), Is.EqualTo([OwnershipError.ForeignCode]));
                Assert.That(foreign.FirstError.Description, Does.Contain(libraryMembership.Id.ToString()).And.Contain(used.ElementId.ToString()));
                Assert.That((await this.versioning.GetHeadCommitAsync(this.projectId, null, CancellationToken.None)).Value.Id, Is.EqualTo(usageCommit.Value.Id));
            }
        }

        [Test]
        public async Task ReadAsync_AtTheHead_EqualsTheFold()
        {
            var used = await this.CreateUsedProjectAsync();
            var usage = new ProjectUsage { Id = Guid.NewGuid(), UsedProject = used.ProjectId, UsedProjectCommit = used.CommitId };
            var externalData = new ExternalData { Id = Guid.NewGuid(), ResourceIdentifier = "https://example.org/resource" };
            var external = new ExternalRelationship { Id = Guid.NewGuid(), ElementEnd = this.root.Id, ExternalDataEnd = externalData.Id };
            var apiRecords = await this.CommitAsync(null, Version(usage), Version(externalData), Version(external));

            Assert.That(apiRecords.IsError, Is.False, () => apiRecords.FirstError.Description);

            var usedDependency = new Dependency
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.root.Id, Client = [this.referrer.Id], Supplier = [used.ElementId]
            };

            var renamed = new Namespace
            {
                Id = this.root.Id, ElementId = this.root.ElementId, DeclaredName = "renamed root", OwnedRelationship = [.. this.root.OwnedRelationship, usedDependency.Id]
            };

            var headCommit = await this.CommitAsync(null, Version(usedDependency), Version(renamed));

            Assert.That(headCommit.IsError, Is.False, () => headCommit.FirstError.Description);

            var (atHead, _) = await this.SnapshotAsync(headCommit.Value.Id, new QueryParameters());
            var (firstAtHead, afterFirst) = await this.SnapshotAsync(headCommit.Value.Id, new QueryParameters { PageSize = 4 });
            var (secondAtHead, _) = await this.SnapshotAsync(headCommit.Value.Id, new QueryParameters { PageSize = 4, PageAfter = afterFirst });
            var usagesAtHead = await this.Get<IProjectUsageService>().GetProjectUsagesAsync(this.projectId, headCommit.Value.Id, new QueryParameters(), CancellationToken.None);

            var next = await this.CommitAsync(null, Version(Named<Namespace>("moves the head on")));

            Assert.That(next.IsError, Is.False, () => next.FirstError.Description);

            var (folded, _) = await this.SnapshotAsync(headCommit.Value.Id, new QueryParameters());
            var (firstFolded, _) = await this.SnapshotAsync(headCommit.Value.Id, new QueryParameters { PageSize = 4 });
            var (secondFolded, _) = await this.SnapshotAsync(headCommit.Value.Id, new QueryParameters { PageSize = 4, PageAfter = afterFirst });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atHead, Is.EquivalentTo(folded));
                Assert.That(afterFirst, Is.Not.Null);
                Assert.That(firstFolded, Is.EqualTo(firstAtHead));
                Assert.That(secondFolded, Is.EqualTo(secondAtHead));
                Assert.That(secondAtHead, Has.Count.EqualTo(4));
                Assert.That(secondAtHead.Select(record => record.Id), Is.Not.SubsetOf(firstAtHead.Select(record => record.Id)));
                Assert.That(atHead.Select(record => record.Id), Is.SupersetOf([usage.Id, externalData.Id, external.Id, usedDependency.Id]));
                Assert.That(atHead, Does.Contain((this.root.Id, nameof(Namespace), "renamed root")));
                Assert.That(usagesAtHead.Value.Records.Select(record => record.Id), Is.EqualTo([usage.Id]));
                Assert.That(await this.HeadDriftAsync(next.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingWhatAConnectorOrAnAssociationRelates_DeletesItPerApi723()
        {
            var other = Named<PartUsage>("other");
            var otherMembership = Own(this.root, other);
            var third = Named<PartUsage>("third");
            var thirdMembership = Own(this.root, third);
            var connector = Named<ConnectionUsage>("connector");
            var connectorMembership = Own(this.root, connector);
            var (referrerEnd, referrerEndMembership) = EndFeature<ReferenceUsage>(connector);
            var (otherEnd, otherEndMembership) = EndFeature<ReferenceUsage>(connector);
            var referrerSubsetting = ReferenceTo(referrerEnd, this.referrer);
            var otherSubsetting = ReferenceTo(otherEnd, other);

            var survivingConnector = Named<ConnectionUsage>("connector between other features");
            var survivingConnectorMembership = Own(this.root, survivingConnector);
            var (survivingReferrerEnd, survivingReferrerEndMembership) = EndFeature<ReferenceUsage>(survivingConnector);
            var (thirdEnd, thirdEndMembership) = EndFeature<ReferenceUsage>(survivingConnector);
            var survivingReferrerSubsetting = ReferenceTo(survivingReferrerEnd, this.referrer);
            var thirdSubsetting = ReferenceTo(thirdEnd, third);

            var inheritingConnector = Named<ConnectionUsage>("connector inheriting its ends");
            var inheritingConnectorMembership = Own(this.root, inheritingConnector);
            var inheritance = Subsets(inheritingConnector, connector);

            var association = Named<Association>("association");
            var associationMembership = Own(this.root, association);
            var (associationEnd, associationEndMembership) = EndFeature<Feature>(association);
            var associationEndTyping = Typing(associationEnd, this.definition);

            var subsettingAssociation = Named<Association>("association typed through subsetting");
            var subsettingAssociationMembership = Own(this.root, subsettingAssociation);
            var (subsettingEnd, subsettingEndMembership) = EndFeature<Feature>(subsettingAssociation);
            var endSubsetting = Subsets(subsettingEnd, this.referrer);

            var created = await this.CommitAsync(null, Version(this.root), Version(otherMembership), Version(other), Version(thirdMembership), Version(third),
                Version(connectorMembership), Version(connector), Version(referrerEndMembership), Version(referrerEnd), Version(referrerSubsetting),
                Version(otherEndMembership), Version(otherEnd), Version(otherSubsetting), Version(survivingConnectorMembership), Version(survivingConnector),
                Version(survivingReferrerEndMembership), Version(survivingReferrerEnd), Version(survivingReferrerSubsetting), Version(thirdEndMembership), Version(thirdEnd),
                Version(thirdSubsetting), Version(inheritingConnectorMembership), Version(inheritingConnector), Version(inheritance), Version(associationMembership),
                Version(association), Version(associationEndMembership), Version(associationEnd), Version(associationEndTyping), Version(subsettingAssociationMembership),
                Version(subsettingAssociation), Version(subsettingEndMembership), Version(subsettingEnd), Version(endSubsetting));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var unlinked = await this.CommitAsync(null, Deletion(referrerSubsetting.Id));

            Assert.That(unlinked.IsError, Is.False, () => unlinked.FirstError.Description);

            var otherDeleted = await this.CommitAsync(null, Deletion(other.Id));

            Assert.That(otherDeleted.IsError, Is.False, () => otherDeleted.FirstError.Description);

            var definitionDeleted = await this.CommitAsync(null, Deletion(this.definition.Id));

            Assert.That(definitionDeleted.IsError, Is.False, () => definitionDeleted.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(unlinked.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EqualTo([referrerSubsetting.Id]));

                Assert.That((await this.ChangeAsync(otherDeleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EquivalentTo([
                    other.Id, otherMembership.Id, connector.Id, connectorMembership.Id, referrerEndMembership.Id, referrerEnd.Id, otherEndMembership.Id, otherEnd.Id,
                    otherSubsetting.Id, inheritingConnector.Id, inheritingConnectorMembership.Id, inheritance.Id
                ]));

                Assert.That(await this.ElementIdsAsync(otherDeleted.Value.Id), Is.SupersetOf([survivingConnector.Id, survivingReferrerSubsetting.Id, thirdSubsetting.Id]));

                Assert.That((await this.ChangeAsync(definitionDeleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.SupersetOf([
                    association.Id, associationMembership.Id, associationEndMembership.Id, associationEnd.Id, associationEndTyping.Id
                ]).And.Not.Contains(subsettingAssociation.Id));

                Assert.That(await this.ElementIdsAsync(definitionDeleted.Value.Id), Is.SupersetOf([this.referrer.Id, subsettingAssociation.Id, endSubsetting.Id]));
                Assert.That(await this.HeadDriftAsync(definitionDeleted.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingWhatTypesAnAssociationEnd_DeletesTheAssociationAndKeepsTheConnectorsItTypes()
        {
            var otherDefinition = Named<PartDefinition>("other definition");
            var otherDefinitionMembership = Own(this.root, otherDefinition);
            var other = Named<PartUsage>("other");
            var otherMembership = Own(this.root, other);

            var connectionDefinition = Named<ConnectionDefinition>("connection definition");
            var connectionDefinitionMembership = Own(this.root, connectionDefinition);
            var (sourceEnd, sourceEndMembership) = EndFeature<ReferenceUsage>(connectionDefinition);
            var (targetEnd, targetEndMembership) = EndFeature<ReferenceUsage>(connectionDefinition);
            var sourceEndTyping = Typing(sourceEnd, this.definition);
            var targetEndTyping = Typing(targetEnd, otherDefinition);

            var connection = Named<ConnectionUsage>("connection typed by the definition");
            var connectionMembership = Own(this.root, connection);
            var connectionTyping = Typing(connection, connectionDefinition);
            var (connectionSourceEnd, connectionSourceEndMembership) = EndFeature<ReferenceUsage>(connection);
            var (connectionTargetEnd, connectionTargetEndMembership) = EndFeature<ReferenceUsage>(connection);
            var sourceRedefinition = Redefines(connectionSourceEnd, sourceEnd);
            var targetRedefinition = Redefines(connectionTargetEnd, targetEnd);
            var sourceSubsetting = ReferenceTo(connectionSourceEnd, this.referrer);
            var targetSubsetting = ReferenceTo(connectionTargetEnd, other);

            var created = await this.CommitAsync(null, Version(this.root), Version(otherDefinitionMembership), Version(otherDefinition), Version(otherMembership),
                Version(other), Version(connectionDefinitionMembership), Version(connectionDefinition), Version(sourceEndMembership), Version(sourceEnd),
                Version(sourceEndTyping), Version(targetEndMembership), Version(targetEnd), Version(targetEndTyping), Version(connectionMembership), Version(connection),
                Version(connectionTyping), Version(connectionSourceEndMembership), Version(connectionSourceEnd), Version(sourceRedefinition), Version(sourceSubsetting),
                Version(connectionTargetEndMembership), Version(connectionTargetEnd), Version(targetRedefinition), Version(targetSubsetting));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var deleted = await this.CommitAsync(null, Deletion(this.definition.Id));

            Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(deleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.SupersetOf([
                    connectionDefinition.Id, connectionDefinitionMembership.Id, sourceEnd.Id, sourceEndMembership.Id, sourceEndTyping.Id, targetEnd.Id, targetEndMembership.Id,
                    targetEndTyping.Id, connectionTyping.Id, sourceRedefinition.Id, targetRedefinition.Id
                ]).And.Not.Contains(connection.Id));

                Assert.That(await this.ElementIdsAsync(deleted.Value.Id), Is.SupersetOf([
                    connection.Id, connectionSourceEnd.Id, connectionTargetEnd.Id, sourceSubsetting.Id, targetSubsetting.Id, otherDefinition.Id, other.Id
                ]));

                Assert.That(await this.HeadDriftAsync(deleted.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingAFeatureOfAChain_DeletesTheChainedFeature()
        {
            var other = Named<PartUsage>("other");
            var otherMembership = Own(this.root, other);
            var inner = Named<PartUsage>("inner");
            var innerMembership = Own(this.root, inner);

            var connector = Named<ConnectionUsage>("connector to a chain");
            var connectorMembership = Own(this.root, connector);
            var (referrerEnd, referrerEndMembership) = EndFeature<ReferenceUsage>(connector);
            var (chainEnd, chainEndMembership) = EndFeature<ReferenceUsage>(connector);
            var referrerSubsetting = ReferenceTo(referrerEnd, this.referrer);
            var chain = Named<Feature>("other.inner");
            var chainSubsetting = ReferenceTo(chainEnd, chain);
            OwnAsRelatedElement(chainSubsetting, chain);
            var otherLink = Chains(chain, other);
            var innerLink = Chains(chain, inner);

            var parents = Named<PartUsage>("parents");
            var parentsMembership = Own(this.root, parents);
            var siblings = Named<PartUsage>("siblings");
            var siblingsMembership = Own(this.root, siblings);
            var subsetter = Named<PartUsage>("subsetting a chain");
            var subsetterMembership = Own(this.root, subsetter);
            var subsettedChain = Named<Feature>("parents.siblings");
            var subsetting = Subsets(subsetter, subsettedChain);
            OwnAsRelatedElement(subsetting, subsettedChain);
            var parentsLink = Chains(subsettedChain, parents);
            var siblingsLink = Chains(subsettedChain, siblings);

            var created = await this.CommitAsync(null, Version(this.root), Version(otherMembership), Version(other), Version(innerMembership), Version(inner),
                Version(connectorMembership), Version(connector), Version(referrerEndMembership), Version(referrerEnd), Version(referrerSubsetting),
                Version(chainEndMembership), Version(chainEnd), Version(chainSubsetting), Version(chain), Version(otherLink), Version(innerLink), Version(parentsMembership),
                Version(parents), Version(siblingsMembership), Version(siblings), Version(subsetterMembership), Version(subsetter), Version(subsetting),
                Version(subsettedChain), Version(parentsLink), Version(siblingsLink));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var innerDeleted = await this.CommitAsync(null, Deletion(inner.Id));

            Assert.That(innerDeleted.IsError, Is.False, () => innerDeleted.FirstError.Description);

            var siblingsDeleted = await this.CommitAsync(null, Deletion(siblings.Id));

            Assert.That(siblingsDeleted.IsError, Is.False, () => siblingsDeleted.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(innerDeleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EquivalentTo([
                    inner.Id, innerMembership.Id, innerLink.Id, chain.Id, otherLink.Id, chainSubsetting.Id, connector.Id, connectorMembership.Id, referrerEnd.Id,
                    referrerEndMembership.Id, referrerSubsetting.Id, chainEnd.Id, chainEndMembership.Id
                ]));

                Assert.That(await this.ElementIdsAsync(innerDeleted.Value.Id), Does.Contain(other.Id));

                Assert.That((await this.ChangeAsync(siblingsDeleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EquivalentTo([
                    siblings.Id, siblingsMembership.Id, siblingsLink.Id, subsettedChain.Id, parentsLink.Id, subsetting.Id
                ]));

                Assert.That((await this.ChangeAsync(siblingsDeleted.Value.Id, ChangeType.UPDATED)).Select(version => version.Identity.Id),
                    Is.EquivalentTo([this.root.Id, subsetter.Id]));

                Assert.That(await this.ElementIdsAsync(siblingsDeleted.Value.Id), Is.SupersetOf([subsetter.Id, parents.Id]));
                Assert.That(await this.HeadDriftAsync(siblingsDeleted.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingWhatTypesAnEnd_DeletesTheDefinitionsInheritingTheEnd()
        {
            var otherDefinition = Named<PartDefinition>("other definition");
            var otherDefinitionMembership = Own(this.root, otherDefinition);

            var general = Named<ConnectionDefinition>("general");
            var generalMembership = Own(this.root, general);
            var (generalSource, generalSourceMembership) = EndFeature<ReferenceUsage>(general);
            var (generalTarget, generalTargetMembership) = EndFeature<ReferenceUsage>(general);
            var generalSourceTyping = Typing(generalSource, this.definition);
            var generalTargetTyping = Typing(generalTarget, otherDefinition);

            var endless = Named<ConnectionDefinition>("specific without ends");
            var endlessMembership = Own(this.root, endless);
            var endlessSpecialization = Specializes(endless, general);

            var redefining = Named<ConnectionDefinition>("specific redefining an end without typing it");
            var redefiningMembership = Own(this.root, redefining);
            var redefiningSpecialization = Specializes(redefining, general);
            var (redefiningSource, redefiningSourceMembership) = EndFeature<ReferenceUsage>(redefining);
            var (redefiningTarget, redefiningTargetMembership) = EndFeature<ReferenceUsage>(redefining);
            var sourceRedefinition = Redefines(redefiningSource, generalSource);
            var targetRedefinition = Redefines(redefiningTarget, generalTarget);
            var redefiningTargetTyping = Typing(redefiningTarget, otherDefinition);

            var retyping = Named<ConnectionDefinition>("specific typing every end");
            var retypingMembership = Own(this.root, retyping);
            var retypingSpecialization = Specializes(retyping, general);
            var (retypingSource, retypingSourceMembership) = EndFeature<ReferenceUsage>(retyping);
            var (retypingTarget, retypingTargetMembership) = EndFeature<ReferenceUsage>(retyping);
            var retypingSourceTyping = Typing(retypingSource, otherDefinition);
            var retypingTargetTyping = Typing(retypingTarget, otherDefinition);

            var requested = Named<ConnectionDefinition>("general the client deletes");
            var requestedMembership = Own(this.root, requested);
            var (requestedEnd, requestedEndMembership) = EndFeature<ReferenceUsage>(requested);
            var requestedEndTyping = Typing(requestedEnd, otherDefinition);
            var orphan = Named<ConnectionDefinition>("specific of the general the client deletes");
            var orphanMembership = Own(this.root, orphan);
            var orphanSpecialization = Specializes(orphan, requested);

            var created = await this.CommitAsync(null, Version(this.root), Version(otherDefinitionMembership), Version(otherDefinition), Version(generalMembership),
                Version(general), Version(generalSourceMembership), Version(generalSource), Version(generalSourceTyping), Version(generalTargetMembership),
                Version(generalTarget), Version(generalTargetTyping), Version(endlessMembership), Version(endless), Version(endlessSpecialization),
                Version(redefiningMembership), Version(redefining), Version(redefiningSpecialization), Version(redefiningSourceMembership), Version(redefiningSource),
                Version(sourceRedefinition), Version(redefiningTargetMembership), Version(redefiningTarget), Version(targetRedefinition), Version(redefiningTargetTyping),
                Version(retypingMembership), Version(retyping), Version(retypingSpecialization), Version(retypingSourceMembership), Version(retypingSource),
                Version(retypingSourceTyping), Version(retypingTargetMembership), Version(retypingTarget), Version(retypingTargetTyping), Version(requestedMembership),
                Version(requested), Version(requestedEndMembership), Version(requestedEnd), Version(requestedEndTyping), Version(orphanMembership), Version(orphan),
                Version(orphanSpecialization));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var definitionDeleted = await this.CommitAsync(null, Deletion(this.definition.Id));

            Assert.That(definitionDeleted.IsError, Is.False, () => definitionDeleted.FirstError.Description);

            var requestedDeleted = await this.CommitAsync(null, Deletion(requested.Id));

            Assert.That(requestedDeleted.IsError, Is.False, () => requestedDeleted.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(definitionDeleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.SupersetOf([
                    general.Id, generalMembership.Id, generalSource.Id, generalTarget.Id, endless.Id, endlessMembership.Id, endlessSpecialization.Id, redefining.Id,
                    redefiningMembership.Id, redefiningSpecialization.Id, redefiningSource.Id, redefiningTarget.Id, redefiningTargetTyping.Id, retypingSpecialization.Id
                ]).And.Not.Contains(retyping.Id));

                Assert.That(await this.ElementIdsAsync(definitionDeleted.Value.Id), Is.SupersetOf([
                    retyping.Id, retypingSource.Id, retypingTarget.Id, retypingSourceTyping.Id, retypingTargetTyping.Id, requested.Id, orphan.Id
                ]));

                Assert.That((await this.ChangeAsync(requestedDeleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EquivalentTo([
                    requested.Id, requestedMembership.Id, requestedEnd.Id, requestedEndMembership.Id, requestedEndTyping.Id, orphanSpecialization.Id
                ]));

                Assert.That(await this.ElementIdsAsync(requestedDeleted.Value.Id), Does.Contain(orphan.Id));
                Assert.That(await this.HeadDriftAsync(requestedDeleted.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_RepointingAnEnd_KeepsTheConnector()
        {
            var other = Named<PartUsage>("other");
            var otherMembership = Own(this.root, other);
            var third = Named<PartUsage>("third");
            var thirdMembership = Own(this.root, third);
            var connector = Named<ConnectionUsage>("connector");
            var connectorMembership = Own(this.root, connector);
            var (referrerEnd, referrerEndMembership) = EndFeature<ReferenceUsage>(connector);
            var (otherEnd, otherEndMembership) = EndFeature<ReferenceUsage>(connector);
            var referrerSubsetting = ReferenceTo(referrerEnd, this.referrer);
            var otherSubsetting = ReferenceTo(otherEnd, other);

            var created = await this.CommitAsync(null, Version(this.root), Version(otherMembership), Version(other), Version(thirdMembership), Version(third),
                Version(connectorMembership), Version(connector), Version(referrerEndMembership), Version(referrerEnd), Version(referrerSubsetting),
                Version(otherEndMembership), Version(otherEnd), Version(otherSubsetting));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var repointedEnd = new ReferenceUsage
            {
                Id = otherEnd.Id, ElementId = otherEnd.ElementId, DeclaredName = otherEnd.DeclaredName, IsEnd = true, OwningRelationship = otherEndMembership.Id
            };

            var thirdSubsetting = ReferenceTo(repointedEnd, third);
            var repointed = await this.CommitAsync(null, Deletion(otherSubsetting.Id), Version(repointedEnd), Version(thirdSubsetting));

            Assert.That(repointed.IsError, Is.False, () => repointed.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(repointed.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EqualTo([otherSubsetting.Id]));
                Assert.That((await this.ChangeAsync(repointed.Value.Id, ChangeType.CREATED)).Select(version => version.Identity.Id), Is.EqualTo([thirdSubsetting.Id]));
                Assert.That((await this.ChangeAsync(repointed.Value.Id, ChangeType.UPDATED)).Select(version => version.Identity.Id), Is.EqualTo([otherEnd.Id]));
                Assert.That(await this.ElementIdsAsync(repointed.Value.Id), Is.SupersetOf([connector.Id, referrerEnd.Id, otherEnd.Id, referrerSubsetting.Id]));
                Assert.That(await this.HeadDriftAsync(repointed.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateBranchAsync_BuiltFromHistory_CleansUpTheCascadeOfItsCommits()
        {
            var other = Named<PartUsage>("other");
            var otherMembership = Own(this.root, other);
            var connector = Named<ConnectionUsage>("connector");
            var connectorMembership = Own(this.root, connector);
            var (referrerEnd, referrerEndMembership) = EndFeature<ReferenceUsage>(connector);
            var (otherEnd, otherEndMembership) = EndFeature<ReferenceUsage>(connector);
            var referrerSubsetting = ReferenceTo(referrerEnd, this.referrer);
            var otherSubsetting = ReferenceTo(otherEnd, other);

            var created = await this.CommitAsync(null, Version(this.root), Version(otherMembership), Version(other), Version(connectorMembership), Version(connector),
                Version(referrerEndMembership), Version(referrerEnd), Version(referrerSubsetting), Version(otherEndMembership), Version(otherEnd), Version(otherSubsetting));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var parked = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "parked", Head = this.modelCommit.Id },
                CancellationToken.None);

            var defaulted = await this.versioning.SetDefaultBranchAsync(this.projectId, parked.Value.Id, CancellationToken.None);
            var mainDeleted = await this.versioning.DeleteBranchAsync(this.projectId, this.mainBranchId, CancellationToken.None);

            var built = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = "built", Head = created.Value.Id },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(parked.IsError, Is.False, () => parked.FirstError.Description);
                Assert.That(defaulted.IsError, Is.False, () => defaulted.FirstError.Description);
                Assert.That(mainDeleted.IsError, Is.False, () => mainDeleted.FirstError.Description);
                Assert.That(built.IsError, Is.False, () => built.FirstError.Description);
            }

            var ends = await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM fabric.head_element WHERE branch_id = @branch AND is_end",
                new NpgsqlParameter("branch", built.Value.Id));

            var connectors = await PostgreSqlTestHost.CountAsync("SELECT count(*) FROM fabric.head_element WHERE branch_id = @branch AND class_kind = @kind",
                new NpgsqlParameter("branch", built.Value.Id), new NpgsqlParameter("kind", (short)ClassKind.ConnectionUsage));

            var otherDeleted = await this.CommitAsync(built.Value.Id, Deletion(other.Id));

            Assert.That(otherDeleted.IsError, Is.False, () => otherDeleted.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ends, Is.EqualTo(2));
                Assert.That(connectors, Is.EqualTo(1));

                Assert.That((await this.ChangeAsync(otherDeleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id),
                    Is.SupersetOf([other.Id, otherSubsetting.Id, connector.Id, referrerEnd.Id, otherEnd.Id]));

                Assert.That(await this.HeadDriftAsync(otherDeleted.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingARelationshipWithBothOwners_DeletesItsOwningRelationship()
        {
            var owningMembership = new OwningMembership { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.root.Id };
            this.root.OwnedRelationship.Add(owningMembership.Id);

            var ownedTwice = new Dependency
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Client = [this.referrer.Id], Supplier = [this.definition.Id],
                OwningRelatedElement = this.referrer.Id, OwningRelationship = owningMembership.Id
            };

            owningMembership.OwnedRelatedElement.Add(ownedTwice.Id);
            this.referrer.OwnedRelationship.Add(ownedTwice.Id);

            var created = await this.CommitAsync(null, Version(this.root), Version(owningMembership), Version(this.referrer), Version(ownedTwice));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var deleted = await this.CommitAsync(null, Deletion(ownedTwice.Id));

            Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);

            var survivors = (await this.ChangeAsync(deleted.Value.Id, ChangeType.UPDATED)).ToDictionary(version => version.Identity.Id, version => (IElement)version.Payload);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(deleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id),
                    Is.EquivalentTo([ownedTwice.Id, owningMembership.Id]));

                Assert.That(survivors.Keys, Is.EquivalentTo([this.root.Id, this.referrer.Id]));
                Assert.That(survivors[this.root.Id].OwnedRelationship, Does.Not.Contain(owningMembership.Id));
                Assert.That(survivors[this.referrer.Id].OwnedRelationship, Does.Not.Contain(ownedTwice.Id));
                Assert.That(await this.HeadDriftAsync(deleted.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingWhatARelationshipOwns_KeepsTheRelationship()
        {
            var association = Named<Association>("association owning a feature");
            var associationMembership = Own(this.root, association);
            var owned = Named<Feature>("owned feature");
            var ownedMembership = Own(association, owned);

            var created = await this.CommitAsync(null, Version(this.root), Version(associationMembership), Version(association), Version(ownedMembership),
                Version(owned));

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            var deleted = await this.CommitAsync(null, Deletion(owned.Id));

            Assert.That(deleted.IsError, Is.False, () => deleted.FirstError.Description);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ChangeAsync(deleted.Value.Id, ChangeType.DELETED)).Select(version => version.Identity.Id), Is.EquivalentTo([owned.Id, ownedMembership.Id]));
                Assert.That((await this.ChangeAsync(deleted.Value.Id, ChangeType.UPDATED)).Select(version => version.Identity.Id), Is.EqualTo([association.Id]));
                Assert.That(await this.HeadDriftAsync(deleted.Value.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateCommitAsync_AmongManyBranches_LocksTheHeadGraphOfItsBranchAlone()
        {
            List<Guid> otherBranchIds = [];

            for (var branchIndex = 0; branchIndex < 20; branchIndex++)
            {
                var other = await this.versioning.CreateBranchAsync(new Branch { OwningProject = this.projectId, Name = $"other {branchIndex}", Head = this.modelCommit.Id },
                    CancellationToken.None);

                Assert.That(other.IsError, Is.False, () => other.FirstError.Description);

                otherBranchIds.Add(other.Value.Id);
            }

            var moved = await this.CommitAsync(null, Version(Named<Namespace>("moves the main head on")));

            Assert.That(moved.IsError, Is.False, () => moved.FirstError.Description);

            var head = new HeadRepository();
            var renamedReferrer = new PartUsage
            {
                Id = this.referrer.Id, ElementId = this.referrer.ElementId, DeclaredName = "renamed referrer", OwningRelationship = this.referrerMembership.Id,
                OwnedRelationship = [this.referrerTyping.Id]
            };

            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            var begun = await head.BeginChangeAsync(transaction, this.mainBranchId, CancellationToken.None);
            var deleted = await head.DeleteAsync(transaction, this.mainBranchId, this.definition.Id, CancellationToken.None);
            var put = await head.PutAsync(transaction, this.mainBranchId, this.projectId, [new ReferenceCatalog().Describe(renamedReferrer, Guid.NewGuid())],
                CancellationToken.None);
            var unsettled = await head.ReadUnsettledAsync(transaction, this.mainBranchId, this.projectId, [this.referrer.Id], CancellationToken.None);
            var cascade = await head.ReadChangesAsync(transaction, this.mainBranchId, CancellationToken.None);
            var state = await this.Get<ICommitGraphRepository>().ReadVersionedDataAsync(transaction, moved.Value.Id, CancellationToken.None);
            var byIds = await this.Get<IDataRepository>().ReadByIdsAsync<IData>(transaction, moved.Value.Id, [this.root.Id], CancellationToken.None);
            var closure = await this.Get<IDataRepository>().ReadDependentDataClosureAsync(transaction, moved.Value.Id, [this.root.Id], CancellationToken.None);

            var locked = await transaction.ExecuteReaderAsync("""
                SELECT DISTINCT class.relname FROM pg_catalog.pg_locks AS held JOIN pg_catalog.pg_class AS class ON class.oid = held.relation
                WHERE held.pid = pg_backend_pid() AND class.relname ~ '^head_(element|reference)_[0-9a-f]{32}'
                """, [], reader => reader.GetString(0), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(new IErrorOr[] { begun, deleted, put, unsettled, cascade, state, byIds, closure, locked }.Where(result => result.IsError), Is.Empty);
                Assert.That(deleted.Value, Is.True);
                Assert.That(locked.Value, Has.Some.Contains($"{this.mainBranchId:N}"));
                Assert.That(locked.Value.Where(relation => otherBranchIds.Exists(branchId => relation.Contains($"{branchId:N}", StringComparison.Ordinal))), Is.Empty);
            }
        }

        private static DataVersion Deletion(Guid identityId) => new() { Identity = new DataIdentity { Id = identityId } };

        private static (TEnd End, EndFeatureMembership Membership) EndFeature<TEnd>(IElement owner) where TEnd : IFeature, new()
        {
            var end = Named<TEnd>("end");
            end.IsEnd = true;

            var membership = new EndFeatureMembership
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = owner.Id, OwnedRelatedElement = [end.Id]
            };

            owner.OwnedRelationship.Add(membership.Id);
            end.OwningRelationship = membership.Id;

            return (end, membership);
        }

        private static Task<List<(Guid Identity, Guid Version, Guid? Owner, bool IsRelationship)>> HeadElementsOfAsync(Guid branchId)
        {
            return ReadRowsAsync("SELECT identity_id, version_id, owner_id, is_relationship FROM fabric.head_element WHERE branch_id = @branch", branchId,
                reader => (reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2), reader.GetBoolean(3)));
        }

        private static Task<List<(Guid Source, string Property, int Ordinal, Guid Target, bool IsEnd)>> HeadReferencesOfAsync(Guid branchId)
        {
            return ReadRowsAsync("SELECT source_id, property, ordinal, target_id, is_relationship_end FROM fabric.head_reference WHERE branch_id = @branch", branchId,
                reader => (reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2), reader.GetGuid(3), reader.GetBoolean(4)));
        }

        private static Task<long> HeadRowsAsync(Guid branchId) => PostgreSqlTestHost.CountAsync(HeadRowsSql, new NpgsqlParameter("branch", branchId));

        private static T Named<T>(string name) where T : IElement, new()
        {
            return new T { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = name };
        }

        private static OwningMembership Own(IElement owner, IElement owned)
        {
            var membership = new OwningMembership
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = owner.Id, OwnedRelatedElement = [owned.Id]
            };

            owner.OwnedRelationship.Add(membership.Id);
            owned.OwningRelationship = membership.Id;

            return membership;
        }

        private static FeatureChaining Chains(IFeature chain, IFeature link)
        {
            var chaining = new FeatureChaining { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = chain.Id, ChainingFeature = link.Id };

            chain.OwnedRelationship.Add(chaining.Id);

            return chaining;
        }

        private static void OwnAsRelatedElement(IRelationship owner, IElement owned)
        {
            owner.OwnedRelatedElement.Add(owned.Id);
            owned.OwningRelationship = owner.Id;
        }

        private static Redefinition Redefines(IFeature redefining, IFeature redefined)
        {
            var redefinition = new Redefinition
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = redefining.Id, RedefiningFeature = redefining.Id,
                RedefinedFeature = redefined.Id
            };

            redefining.OwnedRelationship.Add(redefinition.Id);

            return redefinition;
        }

        private static Subclassification Specializes(IClassifier specific, IClassifier general)
        {
            var subclassification = new Subclassification
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = specific.Id, Subclassifier = specific.Id, Superclassifier = general.Id
            };

            specific.OwnedRelationship.Add(subclassification.Id);

            return subclassification;
        }

        private static Task<long> PartitionsAsync(Guid branchId)
        {
            return PostgreSqlTestHost.CountAsync("SELECT count(*) FROM pg_class WHERE relname IN (@elements, @references)",
                new NpgsqlParameter("elements", $"head_element_{branchId:N}"), new NpgsqlParameter("references", $"head_reference_{branchId:N}"));
        }

        private static async Task<List<TRow>> ReadRowsAsync<TRow>(string sql, Guid branchId, Func<DbDataReader, TRow> readRow)
        {
            var rows = await RepositoryTestContext.ReadAsync(transaction =>
                transaction.ExecuteReaderAsync(sql, [new NpgsqlParameter("branch", branchId)], readRow, CancellationToken.None));

            Assert.That(rows.IsError, Is.False, () => rows.FirstError.Description);

            return [.. rows.Value];
        }

        private static ReferenceSubsetting ReferenceTo(IFeature end, IFeature referenced)
        {
            var subsetting = new ReferenceSubsetting
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = end.Id, ReferencedFeature = referenced.Id
            };

            end.OwnedRelationship.Add(subsetting.Id);

            return subsetting;
        }

        private static Subsetting Subsets(IFeature subsetting, IFeature subsetted)
        {
            var relationship = new Subsetting
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = subsetting.Id, SubsettingFeature = subsetting.Id,
                SubsettedFeature = subsetted.Id
            };

            subsetting.OwnedRelationship.Add(relationship.Id);

            return relationship;
        }

        private static FeatureTyping Typing(IFeature typed, IType type)
        {
            var typing = new FeatureTyping
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = typed.Id, TypedFeature = typed.Id, Type = type.Id
            };

            typed.OwnedRelationship.Add(typing.Id);

            return typing;
        }

        private static DataVersion Version(IData payload) => new() { Identity = new DataIdentity { Id = payload.Id }, Payload = payload };

        private async Task<List<DataVersion>> ChangeAsync(Guid commitId, params ChangeType[] changeTypes)
        {
            var change = await this.versioning.GetCommitChangeAsync(this.projectId, commitId, changeTypes, new QueryParameters(), CancellationToken.None);

            Assert.That(change.IsError, Is.False, () => change.FirstError.Description);

            return [.. change.Value.Records];
        }

        private Task<ErrorOr<Commit>> CommitAsync(Guid? branchId, params DataVersion[] change)
        {
            return this.versioning.CreateCommitAsync(change, branchId, new Commit { OwningProject = this.projectId }, CancellationToken.None);
        }

        private async Task<(Guid CreatedId, ErrorOr<Commit> Result)> CommitInOwnScopeAsync(Namespace created, params IData[] alongside)
        {
            await using var session = this.services.CreateAsyncScope();
            using var entered = session.ServiceProvider.GetRequiredService<IProjectScope>().Enter(this.projectId);

            var result = await session.ServiceProvider.GetRequiredService<IProjectDataVersioningService>()
                .CreateCommitAsync([Version(created), .. alongside.Select(Version)], null, new Commit { OwningProject = this.projectId }, CancellationToken.None);

            return (created.Id, result);
        }

        private async Task<(Guid ProjectId, Guid CommitId, Guid ElementId)> CreateUsedProjectAsync()
        {
            await using var session = this.services.CreateAsyncScope();

            var project = await session.ServiceProvider.GetRequiredService<IProjectService>()
                .CreateProjectAsync(new Project { Name = $"used {Guid.NewGuid()}" }, CancellationToken.None);

            using var entered = session.ServiceProvider.GetRequiredService<IProjectScope>().Enter(project.Value.Id);
            var element = Named<Namespace>("used element");

            var commit = await session.ServiceProvider.GetRequiredService<IProjectDataVersioningService>()
                .CreateCommitAsync([Version(element)], null, new Commit { OwningProject = project.Value.Id }, CancellationToken.None);

            Assert.That(commit.IsError, Is.False, () => commit.FirstError.Description);

            return (project.Value.Id, commit.Value.Id, element.Id);
        }

        private async Task<List<Guid>> ElementIdsAsync(Guid commitId) => [.. (await this.ElementsAsync(commitId)).Keys];

        private async Task<Dictionary<Guid, IElement>> ElementsAsync(Guid commitId)
        {
            var elements = await this.Get<IElementNavigationService>().GetElementsAsync(this.projectId, commitId, new QueryParameters(), CancellationToken.None);

            Assert.That(elements.IsError, Is.False, () => elements.FirstError.Description);

            return elements.Value.Records.ToDictionary(element => element.Id);
        }

        private T Get<T>() => this.scope.ServiceProvider.GetRequiredService<T>();

        private Task<long> HeadDriftAsync(Guid commitId)
        {
            return PostgreSqlTestHost.CountAsync(HeadDriftSql, new NpgsqlParameter("project", this.projectId), new NpgsqlParameter("commit", commitId));
        }

        private Namespace RootOwning(params Guid[] ownedRelationships)
        {
            return new Namespace { Id = this.root.Id, ElementId = this.root.ElementId, DeclaredName = "root", OwnedRelationship = [.. ownedRelationships] };
        }

        private async Task<(List<(Guid Id, string Kind, string Name)> Records, Page? Next)> SnapshotAsync(Guid commitId, QueryParameters queryParameters)
        {
            var page = await RepositoryTestContext.ReadAsync(transaction =>
                this.Get<IDataRepository>().ReadAsync<IData>(transaction, commitId, queryParameters, CancellationToken.None));

            Assert.That(page.IsError, Is.False, () => page.FirstError.Description);

            return ([.. page.Value.Records.Select(data => (data.Id, data.GetType().Name, (data as IElement)?.DeclaredName))], page.Value.Next);
        }
    }
}
