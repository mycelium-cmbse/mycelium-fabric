// ------------------------------------------------------------------------------------------------
//  <copyright file="DataRepositoryTestFixture.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Annotations;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class DataRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private IDataRepository repository;

        private Project project;

        private Commit commit;

        private Namespace client;

        private Namespace supplier;

        private Namespace owned;

        private OwningMembership membership;

        private Dependency dependency;

        private Dependency dependencyOnDependency;

        private Annotation annotation;

        private Comment comment;

        private ExternalData externalData;

        private ExternalRelationship externalRelationship;

        private ProjectUsage usage;

        [OneTimeSetUp]
        public async Task OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<IDataRepository>();

            (this.project, var root, _) = await this.context.CreateProjectAsync();
            var (usedProject, usedRoot, _) = await this.context.CreateProjectAsync();

            this.client = RepositoryTestContext.CreateNamespace("client");
            this.supplier = RepositoryTestContext.CreateNamespace("supplier");
            this.owned = RepositoryTestContext.CreateNamespace("owned");
            this.membership = new OwningMembership { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), OwningRelatedElement = this.client.Id, OwnedRelatedElement = [this.owned.Id] };
            this.owned.OwningRelationship = this.membership.Id;
            this.dependency = new Dependency { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Client = [this.client.Id], Supplier = [this.supplier.Id] };
            this.dependencyOnDependency = new Dependency
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Client = [this.client.Id], Supplier = [this.dependency.Id]
            };
            this.comment = new Comment { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), Body = "about the supplier" };
            this.annotation = new Annotation
            {
                Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), AnnotatedElement = this.supplier.Id, OwningRelatedElement = this.supplier.Id,
                OwnedRelatedElement = [this.comment.Id]
            };
            this.comment.OwningRelationship = this.annotation.Id;
            this.externalData = new ExternalData { Id = Guid.NewGuid(), ResourceIdentifier = "https://example.com/requirement" };
            this.externalRelationship = new ExternalRelationship { Id = Guid.NewGuid(), ElementEnd = this.supplier.Id, ExternalDataEnd = this.externalData.Id };
            this.usage = new ProjectUsage { Id = Guid.NewGuid(), UsedProject = usedProject.Id, UsedProjectCommit = usedRoot.Id };

            IData[] payloads =
            [
                this.client, this.supplier, this.membership, this.owned, this.dependency, this.dependencyOnDependency, this.annotation, this.comment, this.externalData,
                this.externalRelationship, this.usage
            ];

            this.commit = await this.context.CommitAsync(this.project.Id, [root.Id], [.. payloads.Select(RepositoryTestContext.Version)]);
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.context.DisposeAsync();
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            var element = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync<IElement>(transaction, this.commit.Id, this.client.Id,
                CancellationToken.None));
            var usageRead = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync<ProjectUsage>(transaction, this.commit.Id, this.usage.Id,
                CancellationToken.None));
            var wrongType = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync<ProjectUsage>(transaction, this.commit.Id, this.client.Id,
                CancellationToken.None));
            var unknownCommit = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync<IData>(transaction, Guid.NewGuid(), this.client.Id,
                CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(element.Value, Is.TypeOf<Namespace>().With.Property(nameof(Namespace.DeclaredName)).EqualTo("client"));
                Assert.That(usageRead.Value.UsedProjectCommit, Is.EqualTo(this.usage.UsedProjectCommit));
                Assert.That(wrongType.FirstError.Code, Is.EqualTo("data.notFound"));
                Assert.That(unknownCommit.FirstError.Code, Is.EqualTo("commit.notFound"));
            }
        }

        [Test]
        public async Task ReadByIdAsync_AtSuccessiveCommits_ReadsTheVersionInEffectAtEach()
        {
            var (versionedProject, root, _) = await this.context.CreateProjectAsync();
            var element = RepositoryTestContext.CreateNamespace("first");
            var created = await this.context.CommitAsync(versionedProject.Id, [root.Id], RepositoryTestContext.Version(element));
            var renamed = await this.context.CommitAsync(versionedProject.Id, [created.Id],
                RepositoryTestContext.Version(new Namespace { Id = element.Id, ElementId = element.ElementId, DeclaredName = "second" }));
            var deleted = await this.context.CommitAsync(versionedProject.Id, [renamed.Id], RepositoryTestContext.Deletion(element.Id));

            var atCreation = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync<Namespace>(transaction, created.Id, element.Id,
                CancellationToken.None));
            var atRenaming = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync<Namespace>(transaction, renamed.Id, element.Id,
                CancellationToken.None));
            var atDeletion = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync<Namespace>(transaction, deleted.Id, element.Id,
                CancellationToken.None));
            var allAtDeletion = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadAsync<IElement>(transaction, deleted.Id, new QueryParameters(),
                CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atCreation.Value.DeclaredName, Is.EqualTo("first"));
                Assert.That(atRenaming.Value.DeclaredName, Is.EqualTo("second"));
                Assert.That(atDeletion.FirstError.Code, Is.EqualTo("data.notFound"));
                Assert.That(allAtDeletion.Value.Records, Is.Empty);
            }
        }

        [Test]
        public async Task VerifyReadByIdsAsync()
        {
            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdsAsync<IData>(transaction, this.commit.Id,
                [this.client.Id, this.usage.Id, this.client.Id, Guid.NewGuid()], CancellationToken.None));
            var elements = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdsAsync<IElement>(transaction, this.commit.Id,
                [this.client.Id, this.usage.Id], CancellationToken.None));
            var unknownCommit = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdsAsync<IData>(transaction, Guid.NewGuid(), [this.client.Id],
                CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read.Value.Select(data => data.Id), Is.EquivalentTo([this.client.Id, this.usage.Id]));
                Assert.That(elements.Value.Select(data => data.Id), Is.EqualTo([this.client.Id]));
                Assert.That(unknownCommit.FirstError.Code, Is.EqualTo("commit.notFound"));
            }
        }

        [Test]
        public async Task VerifyReadAsync()
        {
            var elements = await this.ReadAllAsync<IElement>();
            var usages = await this.ReadAllAsync<ProjectUsage>();
            var everything = await this.ReadAllAsync<IData>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(elements.Select(element => element.Id),
                    Is.EquivalentTo([this.client.Id, this.supplier.Id, this.owned.Id, this.membership.Id, this.dependency.Id, this.dependencyOnDependency.Id,
                        this.annotation.Id, this.comment.Id]));
                Assert.That(usages.Select(usage => usage.Id), Is.EqualTo([this.usage.Id]));
                Assert.That(everything.Select(data => data.Id),
                    Is.EquivalentTo([this.client.Id, this.supplier.Id, this.owned.Id, this.membership.Id, this.dependency.Id, this.dependencyOnDependency.Id,
                        this.annotation.Id, this.comment.Id, this.externalData.Id, this.externalRelationship.Id, this.usage.Id]));
            }
        }

        [Test]
        public async Task VerifyReadRootElementsAsync()
        {
            var roots = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadRootElementsAsync(transaction, this.commit.Id, new QueryParameters(),
                CancellationToken.None));

            Assert.That(roots.Value.Records.Select(element => element.Id),
                Is.EquivalentTo([this.client.Id, this.supplier.Id, this.dependency.Id, this.dependencyOnDependency.Id]));
        }

        [Test]
        public async Task VerifyReadPageByIdsAsync()
        {
            Guid[] relationshipIds = [this.membership.Id, this.dependency.Id, this.dependencyOnDependency.Id, this.annotation.Id];
            Guid[] requestedIds = [.. relationshipIds, this.client.Id, this.usage.Id, Guid.NewGuid()];

            List<Guid> paged = [];
            var queryParameters = new QueryParameters { PageSize = 3 };
            PagedResult<IRelationship> page;

            do
            {
                page = (await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadPageByIdsAsync<IRelationship>(transaction, this.commit.Id, requestedIds,
                    queryParameters, CancellationToken.None))).Value;
                paged.AddRange(page.Records.Select(relationship => relationship.Id));
                queryParameters = new QueryParameters { PageSize = 3, PageAfter = page.Next };
            }
            while (page.Next.HasValue);

            var previous = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadPageByIdsAsync<IRelationship>(transaction, this.commit.Id,
                requestedIds, new QueryParameters { PageSize = 3, PageBefore = page.Previous }, CancellationToken.None));
            var none = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadPageByIdsAsync<IRelationship>(transaction, this.commit.Id, [],
                new QueryParameters(), CancellationToken.None));
            var unknownCommit = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadPageByIdsAsync<IRelationship>(transaction, Guid.NewGuid(),
                relationshipIds, new QueryParameters(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(paged, Is.EqualTo(relationshipIds.Order()));
                Assert.That(previous.Value.Records.Select(relationship => relationship.Id), Is.EqualTo(relationshipIds.Order().Take(3)));
                Assert.That(none.Value.Records, Is.Empty);
                Assert.That(unknownCommit.FirstError.Code, Is.EqualTo("commit.notFound"));
                Assert.That(() => this.repository.ReadPageByIdsAsync<IRelationship>(null, this.commit.Id, null, new QueryParameters(), CancellationToken.None),
                    Throws.TypeOf<ArgumentNullException>());
            }

            var (libraryProject, libraryRoot, _) = await this.context.CreateProjectAsync();
            var libraryElement = RepositoryTestContext.CreateNamespace("library");
            var libraryCommit = await this.context.CommitAsync(libraryProject.Id, [libraryRoot.Id], [RepositoryTestContext.Version(libraryElement)]);
            Guid[] commitIds = [this.commit.Id, libraryCommit.Id];
            Guid[] modelIds = [this.client.Id, this.supplier.Id, libraryElement.Id];

            var firstModelPage = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadPageByIdsAsync<IElement>(transaction, commitIds, modelIds,
                new QueryParameters { PageSize = 2 }, CancellationToken.None));
            var lastModelPage = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadPageByIdsAsync<IElement>(transaction, commitIds, modelIds,
                new QueryParameters { PageSize = 2, PageAfter = firstModelPage.Value.Next }, CancellationToken.None));
            var localOnly = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadPageByIdsAsync<IElement>(transaction, [this.commit.Id], modelIds,
                new QueryParameters(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(firstModelPage.Value.Records.Concat(lastModelPage.Value.Records).Select(element => element.Id), Is.EqualTo(modelIds.Order()));
                Assert.That(firstModelPage.Value.Records, Has.Count.EqualTo(2));
                Assert.That(lastModelPage.Value.Next, Is.Null);
                Assert.That(localOnly.Value.Records.Select(element => element.Id), Is.EquivalentTo([this.client.Id, this.supplier.Id]));
                Assert.That(() => this.repository.ReadPageByIdsAsync<IElement>(null, null, modelIds, new QueryParameters(), CancellationToken.None),
                    Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.repository.ReadPageByIdsAsync<IElement>(null, commitIds, null, new QueryParameters(), CancellationToken.None),
                    Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task VerifyReadExternalRelationshipsByElementAsync()
        {
            var relationships = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadExternalRelationshipsByElementAsync(transaction, this.commit.Id,
                this.supplier.Id, new QueryParameters(), CancellationToken.None));
            var none = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadExternalRelationshipsByElementAsync(transaction, this.commit.Id,
                this.client.Id, new QueryParameters(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(relationships.Value.Records.Select(relationship => relationship.Id), Is.EqualTo([this.externalRelationship.Id]));
                Assert.That(none.Value.Records, Is.Empty);
            }
        }

        [Test]
        public async Task VerifyReadDependentDataClosureAsync()
        {
            var closure = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadDependentDataClosureAsync(transaction, this.commit.Id, [this.supplier.Id],
                CancellationToken.None));
            var none = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadDependentDataClosureAsync(transaction, this.commit.Id, [this.client.Id],
                CancellationToken.None));
            var unknownCommit = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadDependentDataClosureAsync(transaction, Guid.NewGuid(), [this.client.Id],
                CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(closure.Value, Is.EquivalentTo([this.dependency.Id, this.dependencyOnDependency.Id, this.annotation.Id, this.externalRelationship.Id]));
                Assert.That(none.Value, Is.Empty);
                Assert.That(unknownCommit.FirstError.Code, Is.EqualTo("commit.notFound"));
            }
        }

        [Test]
        public async Task VerifyReadMatchingAsync()
        {
            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadOnly);

            Assert.That(() => this.repository.ReadMatchingAsync(transaction, this.commit.Id, SearchFilter.EqualTo("name", "x"), new QueryParameters(), CancellationToken.None),
                Throws.TypeOf<NotSupportedException>());
        }

        private async Task<List<TData>> ReadAllAsync<TData>() where TData : class, IData
        {
            List<TData> data = [];
            var queryParameters = new QueryParameters { PageSize = 2 };
            PagedResult<TData> page;

            do
            {
                page = (await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadAsync<TData>(transaction, this.commit.Id, queryParameters, CancellationToken.None))).Value;
                data.AddRange(page.Records);
                queryParameters = new QueryParameters { PageSize = 2, PageAfter = page.Next };
            }
            while (page.Next.HasValue);

            return data;
        }
    }
}
