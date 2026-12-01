// ------------------------------------------------------------------------------------------------
//  <copyright file="QueryRepositoryTestFixture.cs" company="Starion Group S.A.">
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

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Repositories;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    [Category("Integration")]
    public class QueryRepositoryTestFixture
    {
        private RepositoryTestContext context;

        private IQueryRepository repository;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            this.context = RepositoryTestContext.Create();
            this.repository = this.context.Get<IQueryRepository>();
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            await this.context.DisposeAsync();
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            var (project, _, _) = await this.context.CreateProjectAsync();
            var scopeId = Guid.NewGuid();

            var query = new Query
            {
                Id = Guid.NewGuid(),
                Project = project.Id,
                Name = "parts",
                Description = "the parts",
                Select = ["name"],
                Scope = [scopeId],
                OrderBy = ["name"],
                Where = new CompositeConstraint
                {
                    Operator = JoinOperator.OR,
                    Constraint =
                    [
                        new PrimitiveConstraint { Property = "@type", Operator = Operator.equalto, Value = ["PartUsage"] },
                        new PrimitiveConstraint { Property = "declaredName", Operator = Operator.@in, Value = ["a", "b"], Inverse = true }
                    ]
                }
            };

            var bare = new Query { Id = Guid.NewGuid(), Project = project.Id, Name = "bare" };

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                await this.repository.CreateAsync(transaction, query, CancellationToken.None);
                await this.repository.CreateAsync(transaction, bare, CancellationToken.None);
            });

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, query.Id, CancellationToken.None));
            var readBare = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, bare.Id, CancellationToken.None));
            var where = (CompositeConstraint)read.Value.Where;
            var inverse = (PrimitiveConstraint)where.Constraint[1];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read.Value.Project, Is.EqualTo(project.Id));
                Assert.That(read.Value.Name, Is.EqualTo("parts"));
                Assert.That(read.Value.Select, Is.EqualTo(["name"]));
                Assert.That(read.Value.Scope, Is.EqualTo([scopeId]));
                Assert.That(read.Value.OrderBy, Is.EqualTo(["name"]));
                Assert.That(where.Operator, Is.EqualTo(JoinOperator.OR));
                Assert.That(where.Constraint[0], Is.TypeOf<PrimitiveConstraint>());
                Assert.That(inverse.Operator, Is.EqualTo(Operator.@in));
                Assert.That(inverse.Value, Is.EqualTo(["a", "b"]));
                Assert.That(inverse.Inverse, Is.True);
                Assert.That(readBare.Value.Select, Is.Empty);
                Assert.That(readBare.Value.Scope, Is.Empty);
                Assert.That(readBare.Value.OrderBy, Is.Empty);
                Assert.That(readBare.Value.Where, Is.Null);
            }
        }

        [Test]
        public async Task VerifyUpdateAsync()
        {
            var (project, _, _) = await this.context.CreateProjectAsync();
            var query = new Query { Id = Guid.NewGuid(), Project = project.Id, Name = "all" };
            var deleted = new Query { Id = Guid.NewGuid(), Project = project.Id, Name = "deleted" };

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                await this.repository.CreateAsync(transaction, query, CancellationToken.None);
                await this.repository.CreateAsync(transaction, deleted, CancellationToken.None);
                await this.repository.DeleteAsync(transaction, deleted.Id, CancellationToken.None);
            });

            query.Name = "everything";
            query.Where = new PrimitiveConstraint { Property = "name", Operator = Operator.equalto, Value = ["x"] };

            ErrorOr<Query> updated = default;
            ErrorOr<Query> updatedDeleted = default;
            ErrorOr<Query> updatedMissing = default;

            await RepositoryTestContext.WriteAsync(async transaction =>
            {
                updated = await this.repository.UpdateAsync(transaction, query, CancellationToken.None);
                updatedDeleted = await this.repository.UpdateAsync(transaction, deleted, CancellationToken.None);
                updatedMissing = await this.repository.UpdateAsync(transaction, new Query { Id = Guid.NewGuid(), Project = project.Id }, CancellationToken.None);
            });

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, query.Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.UpdateAsync(new Mock<IDataStoreTransaction>().Object, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(updated.IsError, Is.False);
                Assert.That(read.Value.Name, Is.EqualTo("everything"));
                Assert.That(read.Value.Where, Is.TypeOf<PrimitiveConstraint>());
                Assert.That(updatedDeleted.FirstError.Code, Is.EqualTo("query.notFound"));
                Assert.That(updatedMissing.FirstError.Code, Is.EqualTo("query.notFound"));
            }
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            var (project, _, _) = await this.context.CreateProjectAsync();
            var query = new Query { Id = Guid.NewGuid(), Project = project.Id, Name = "all" };

            await RepositoryTestContext.WriteAsync(transaction => this.repository.CreateAsync(transaction, query, CancellationToken.None));

            ErrorOr<Deleted> deleted = default;
            await RepositoryTestContext.WriteAsync(async transaction => deleted = await this.repository.DeleteAsync(transaction, query.Id, CancellationToken.None));

            ErrorOr<Deleted> deletedAgain = default;
            await RepositoryTestContext.WriteAsync(async transaction => deletedAgain = await this.repository.DeleteAsync(transaction, query.Id, CancellationToken.None));

            var read = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByIdAsync(transaction, query.Id, CancellationToken.None));
            var byProject = await RepositoryTestContext.ReadAsync(transaction => this.repository.ReadByFilterAsync(transaction, SearchFilter.EqualTo("project", project.Id),
                new QueryParameters(), CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False);
                Assert.That(deletedAgain.FirstError.Code, Is.EqualTo("query.notFound"));
                Assert.That(read.FirstError.Code, Is.EqualTo("query.notFound"));
                Assert.That(byProject.Value.Records, Is.Empty);
            }
        }
    }
}
