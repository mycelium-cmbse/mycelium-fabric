// ------------------------------------------------------------------------------------------------
//  <copyright file="ContainmentChainValidatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    public class ContainmentChainValidatorTestFixture
    {
        private const string ReplyClassKind = "Reply";

        private const string CommentClassKind = "Comment";

        private const string ReviewClassKind = "Review";

        private const string ProjectClassKind = "FunctionalProject";

        private readonly Guid projectId = Guid.NewGuid();
        private CancellationTokenSource cancellation;
        private Mock<IThingRepository> thingRepository;
        private Mock<IThingServiceProvider> thingServiceProvider;
        private Mock<IThingService> replyService;
        private Mock<IDatabaseHandler> databaseHandler;
        private Mock<ITransactionScope> transactionScope;
        private Mock<IDataStoreTransaction> transaction;
        private Review review;
        private Comment comment;
        private Reply reply;
        private List<IThing> storedThings;
        private ContainmentChainValidator validator;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.review = new Review { Id = Guid.NewGuid(), OwningProject = this.projectId };
            this.comment = new Comment { Id = Guid.NewGuid(), OwningReview = this.review.Id };
            this.reply = new Reply { Id = Guid.NewGuid(), OwningComment = this.comment.Id };
            this.storedThings = [this.review, this.comment, this.reply];

            this.transaction = new Mock<IDataStoreTransaction>();

            // Strict, so that a commit or a rollback fails.
            this.transactionScope = new Mock<ITransactionScope>(MockBehavior.Strict);
            this.transactionScope.Setup(scope => scope.Transaction).Returns(this.transaction.Object);
            this.transactionScope.Setup(scope => scope.DisposeAsync()).Returns(ValueTask.CompletedTask);
            this.databaseHandler = new Mock<IDatabaseHandler>();

            this.databaseHandler.Setup(handler => handler.BeginTransactionAsync(It.IsAny<TransactionMode>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(this.transactionScope.Object);

            this.thingRepository = new Mock<IThingRepository>();

            this.thingRepository.Setup(repository => repository.ReadByTypeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, string classKind, IReadOnlyList<Guid> ids, CancellationToken _) =>
                    [.. this.storedThings.Where(thing => thing.GetType().Name == classKind && ids.Contains(thing.Id))]);

            this.replyService = CreateServiceMock<IReply>(ReplyClassKind, CommentClassKind, thing => thing.OwningComment);
            var commentService = CreateServiceMock<IComment>(CommentClassKind, ReviewClassKind, thing => thing.OwningReview);
            var reviewService = CreateServiceMock<IReview>(ReviewClassKind, ProjectClassKind, thing => thing.OwningProject);

            this.thingServiceProvider = new Mock<IThingServiceProvider>();
            this.thingServiceProvider.Setup(provider => provider.Resolve(It.Is<IThing>(thing => thing is IReply))).Returns(this.replyService.Object);
            this.thingServiceProvider.Setup(provider => provider.Resolve(It.Is<IThing>(thing => thing is IComment))).Returns(commentService.Object);
            this.thingServiceProvider.Setup(provider => provider.Resolve(It.Is<IThing>(thing => thing is IReview))).Returns(reviewService.Object);

            this.validator = new ContainmentChainValidator(this.thingRepository.Object, this.thingServiceProvider.Object, this.databaseHandler.Object);
        }

        [TearDown]
        public void TearDown()
        {
            this.cancellation.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ContainmentChainValidator(null, this.thingServiceProvider.Object, this.databaseHandler.Object), Throws.ArgumentNullException);
                Assert.That(() => new ContainmentChainValidator(this.thingRepository.Object, null, this.databaseHandler.Object), Throws.ArgumentNullException);
                Assert.That(() => new ContainmentChainValidator(this.thingRepository.Object, this.thingServiceProvider.Object, null), Throws.ArgumentNullException);
            }
        }

        [Test]
        public async Task VerifyValidateAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.validator.ValidateAsync(null, CancellationToken.None, this.comment.Id), Throws.ArgumentNullException);
                Assert.That(() => this.validator.ValidateAsync(this.reply, CancellationToken.None, null), Throws.ArgumentNullException);
                Assert.That(() => this.validator.ValidateAsync(this.reply, CancellationToken.None), Throws.ArgumentException);
            }

            // A chain of one identifier is checked without a transaction and without a read, whether it holds or not.
            var otherId = Guid.NewGuid();
            var directOwner = await this.validator.ValidateAsync(this.reply, CancellationToken.None, this.comment.Id);
            var wrongDirectOwner = await this.validator.ValidateAsync(this.reply, CancellationToken.None, otherId);

            Assert.That(directOwner.IsError, Is.False);
            AssertContainerNotFound(wrongDirectOwner, ReplyClassKind, this.reply.Id, otherId);
            this.VerifyReads(0);

            // The direct owner fails first, before the transaction of a longer chain is opened.
            var wrongDirectOwnerOfLongerChain = await this.validator.ValidateAsync(this.reply, CancellationToken.None, this.review.Id, otherId);

            AssertContainerNotFound(wrongDirectOwnerOfLongerChain, ReplyClassKind, this.reply.Id, otherId);
            this.VerifyReads(0);

            var twoLevels = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.review.Id, this.comment.Id);

            Assert.That(twoLevels.IsError, Is.False);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id));

            var threeLevels = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.projectId, this.review.Id, this.comment.Id);

            Assert.That(threeLevels.IsError, Is.False);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id), (ReviewClassKind, this.review.Id));

            var wrongSecondOwner = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.projectId, otherId, this.comment.Id);

            AssertContainerNotFound(wrongSecondOwner, CommentClassKind, this.comment.Id, otherId);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id));

            var wrongThirdOwner = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, otherId, this.review.Id, this.comment.Id);

            AssertContainerNotFound(wrongThirdOwner, ReviewClassKind, this.review.Id, otherId);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id), (ReviewClassKind, this.review.Id));

            // An identifier that names the owner of a lower level does not name the owner of a higher one.
            var repeatedOwner = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.comment.Id, this.review.Id, this.comment.Id);

            AssertContainerNotFound(repeatedOwner, ReviewClassKind, this.review.Id, this.comment.Id);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id), (ReviewClassKind, this.review.Id));

            // Among several owner references, the key that holds the identifier of the chain is the class kind that is read.
            this.replyService.Setup(service => service.CollectOwnerIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<string, HashSet<Guid>>>((thing, idsByClassKind) =>
                {
                    idsByClassKind.AddId(ReviewClassKind, otherId);
                    idsByClassKind.AddId(CommentClassKind, ((IReply)thing).OwningComment);
                    idsByClassKind.AddId(ProjectClassKind, this.projectId);
                });

            var severalOwners = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.review.Id, this.comment.Id);

            Assert.That(severalOwners.IsError, Is.False);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id));

            this.storedThings.Remove(this.review);
            var secondLevelNotStored = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.projectId, this.review.Id, this.comment.Id);

            AssertContainerNotFound(secondLevelNotStored, ReviewClassKind, this.review.Id, this.projectId);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id), (ReviewClassKind, this.review.Id));

            this.storedThings.Remove(this.comment);
            var firstLevelNotStored = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.review.Id, this.comment.Id);

            AssertContainerNotFound(firstLevelNotStored, CommentClassKind, this.comment.Id, this.review.Id);
            this.VerifyReads(1, (CommentClassKind, this.comment.Id));
        }

        private static void AssertContainerNotFound(ErrorOr<Success> result, string classKind, Guid id, Guid ownerId)
        {
            Assert.That(result.IsError, Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Errors, Has.Count.EqualTo(1));
                Assert.That(result.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(result.FirstError.Code, Is.EqualTo("thing.container.notFound"));
                Assert.That(result.FirstError.Description, Is.EqualTo($"The data store holds no {classKind} {id} owned by {ownerId}"));
            }
        }

        private static Mock<IThingService> CreateServiceMock<TThing>(string classKind, string ownerClassKind, Func<TThing, Guid> queryOwnerId) where TThing : IThing
        {
            var service = new Mock<IThingService>(MockBehavior.Strict);

            service.Setup(thingService => thingService.ClassKind).Returns(classKind);

            service.Setup(thingService => thingService.CollectOwnerIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<string, HashSet<Guid>>>((thing, idsByClassKind) => idsByClassKind.AddId(ownerClassKind, queryOwnerId((TThing)thing)));

            return service;
        }

        private void VerifyReads(int transactionCount, params (string ClassKind, Guid Id)[] reads)
        {
            this.databaseHandler.Verify(handler => handler.BeginTransactionAsync(TransactionMode.ReadOnly, this.cancellation.Token), Times.Exactly(transactionCount));
            this.databaseHandler.VerifyNoOtherCalls();
            this.transactionScope.Verify(scope => scope.DisposeAsync(), Times.Exactly(transactionCount));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);

            foreach (var (classKind, id) in reads)
            {
                this.thingRepository.Verify(repository => repository.ReadByTypeAsync(this.transaction.Object, classKind,
                    It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { id })), this.cancellation.Token), Times.Once);
            }

            // No other level is read, so neither is the first identifier of the chain.
            this.thingRepository.VerifyNoOtherCalls();

            this.databaseHandler.Invocations.Clear();
            this.transactionScope.Invocations.Clear();
            this.thingRepository.Invocations.Clear();
        }
    }
}
