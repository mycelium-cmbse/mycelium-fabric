// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingRepositoryTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence.Integration
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.DependencyInjection;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    [Category("Integration")]
    public class ThingRepositoryTestFixture
    {
        private ServiceProvider serviceProvider;

        private AsyncServiceScope scope;

        private IDatabaseHandler databaseHandler;

        private IThingRepository thingRepository;

        [SetUp]
        public void SetUp()
        {
            this.serviceProvider = PostgreSqlTestHost.CreateServiceProvider();
            this.scope = this.serviceProvider.CreateAsyncScope();
            this.databaseHandler = this.scope.ServiceProvider.GetRequiredService<IDatabaseHandler>();
            this.thingRepository = this.scope.ServiceProvider.GetRequiredService<IThingRepository>();
        }

        [TearDown]
        public async Task TearDown()
        {
            await this.scope.DisposeAsync();
            await this.serviceProvider.DisposeAsync();
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);

            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None);

            var project = await this.thingRepository.ReadByIdAsync(transactionScope.Transaction, seed.Project.Id, CancellationToken.None);
            var user = await this.thingRepository.ReadByIdAsync(transactionScope.Transaction, seed.User.Id, CancellationToken.None);
            var missing = await this.thingRepository.ReadByIdAsync(transactionScope.Transaction, Guid.NewGuid(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(project, Is.InstanceOf<IFunctionalProject>().And.Property(nameof(IThing.Id)).EqualTo(seed.Project.Id));
                Assert.That(user, Is.InstanceOf<IUser>().And.Property(nameof(IThing.Id)).EqualTo(seed.User.Id));
                Assert.That(missing, Is.Null);
            }
        }

        [Test]
        public async Task VerifyReadByIdsAsync()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);

            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None);

            var things = await this.thingRepository.ReadByIdsAsync(transactionScope.Transaction, [seed.User.Id, seed.Organization.Id, seed.Project.Id, Guid.NewGuid()],
                CancellationToken.None);

            var none = await this.thingRepository.ReadByIdsAsync(transactionScope.Transaction, [], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(things.Select(thing => thing.Id), Is.EquivalentTo(new[] { seed.User.Id, seed.Organization.Id, seed.Project.Id }));
                Assert.That(things.Select(thing => thing.GetType()), Is.EquivalentTo(new[] { typeof(User), typeof(Organization), typeof(FunctionalProject) }));
                Assert.That(none, Is.Empty);
            }
        }

        [Test]
        public async Task VerifyReadByTypeAsync()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);

            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None);

            // An abstract class kind reads, through its type repository, the objects of several of its concrete classes.
            var auditableThings = await this.thingRepository.ReadByTypeAsync(transactionScope.Transaction, "AuditableThing",
                [seed.User.Id, seed.Organization.Id, seed.Project.Policy, Guid.NewGuid()], CancellationToken.None);

            // A concrete class kind reads, through its data access object, only the objects of its class.
            var users = await this.thingRepository.ReadByTypeAsync(transactionScope.Transaction, "User", [seed.User.Id, seed.Organization.Id], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(auditableThings.Select(thing => thing.Id), Is.EquivalentTo(new[] { seed.User.Id, seed.Organization.Id, seed.Project.Policy }));

                Assert.That(auditableThings.Select(thing => thing.GetType()),
                    Is.EquivalentTo(new[] { typeof(User), typeof(Organization), typeof(FunctionalProjectPolicy) }));

                Assert.That(users.Select(thing => thing.Id), Is.EqualTo(new[] { seed.User.Id }));
            }
        }

        [Test]
        public async Task ReadThingsByIdsAsync_ThroughTheTypeRepositoryOfAnAbstractClass_ReadsThroughTheDataAccessObjectsOfTheClassesFound()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var (review, comment, reply) = await this.SeedMessagesAsync(seed.Project.Id, seed.User.Id);
            var commentDao = CreateDaoSpy(this.scope.ServiceProvider.GetRequiredService<IDao<IComment>>());
            var replyDao = CreateDaoSpy(this.scope.ServiceProvider.GetRequiredService<IDao<IReply>>());
            var messageTypeRepository = new MessageTypeRepository(commentDao.Object, replyDao.Object);
            var missingId = Guid.NewGuid();

            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None);

            var messages = await messageTypeRepository.ReadThingsByIdsAsync(transactionScope.Transaction, [comment.Id, missingId, reply.Id], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(messages.Select(thing => thing.Id), Is.EquivalentTo(new[] { comment.Id, reply.Id }));
                Assert.That(messages.Select(thing => thing.GetType()), Is.EquivalentTo(new[] { typeof(Comment), typeof(Reply) }));
            }

            commentDao.Verify(dao => dao.ReadThingsByIdsAsync(transactionScope.Transaction, new[] { comment.Id }, CancellationToken.None), Times.Once);
            replyDao.Verify(dao => dao.ReadThingsByIdsAsync(transactionScope.Transaction, new[] { reply.Id }, CancellationToken.None), Times.Once);

            commentDao.Invocations.Clear();
            replyDao.Invocations.Clear();

            var comments = await messageTypeRepository.ReadThingsByIdsAsync(transactionScope.Transaction, [comment.Id, missingId], CancellationToken.None);

            Assert.That(comments.Select(thing => thing.Id), Is.EqualTo(new[] { comment.Id }));

            commentDao.Verify(dao => dao.ReadThingsByIdsAsync(transactionScope.Transaction, new[] { comment.Id }, CancellationToken.None), Times.Once);
            replyDao.Verify(dao => dao.ReadThingsByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);

            // The registered type repository of Message, given the identifiers of stored objects outside its subtree, finds none: the class-kind query
            // filters in SQL, as a class kind without a data access object of the repository would otherwise fail the read.
            var registeredMessageTypeRepository = this.scope.ServiceProvider.GetRequiredService<ITypeRepository<IMessage>>();

            var outsideSubtree = await registeredMessageTypeRepository.ReadThingsByIdsAsync(transactionScope.Transaction, [seed.User.Id, review.Id, seed.Project.Id],
                CancellationToken.None);

            Assert.That(outsideSubtree, Is.Empty);
        }

        private static Mock<IDao<TDto>> CreateDaoSpy<TDto>(IDao<TDto> dao) where TDto : class, IThing
        {
            var spy = new Mock<IDao<TDto>>(MockBehavior.Strict);

            spy.Setup(spied => spied.ClassKind).Returns(dao.ClassKind);

            spy.Setup(spied => spied.ReadThingsByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
                .Returns((IDataStoreTransaction transaction, IReadOnlyList<Guid> ids, CancellationToken cancellationToken) =>
                    dao.ReadThingsByIdsAsync(transaction, ids, cancellationToken));

            return spy;
        }

        private async Task<(Review Review, Comment Comment, Reply Reply)> SeedMessagesAsync(Guid projectId, Guid userId)
        {
            var review = new Review
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Title = "the review",
                Description = "the review",
                OwningProject = projectId
            };

            var comment = new Comment
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Content = "the comment",
                OwningReview = review.Id
            };

            var reply = new Reply
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Content = "the reply",
                OwningComment = comment.Id
            };

            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None);

            await PostgreSqlTestHost.StoreAsync<IReview>(this.scope.ServiceProvider, transactionScope.Transaction, review);
            await PostgreSqlTestHost.StoreAsync<IComment>(this.scope.ServiceProvider, transactionScope.Transaction, comment);
            await PostgreSqlTestHost.StoreAsync<IReply>(this.scope.ServiceProvider, transactionScope.Transaction, reply);

            var commit = await transactionScope.CommitAsync(CancellationToken.None);

            Assert.That(commit.IsError, Is.False);

            return (review, comment, reply);
        }
    }
}
