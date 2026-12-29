// ------------------------------------------------------------------------------------------------
//  <copyright file="ReviewsOperationsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class ReviewsOperationsTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid OtherProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid ReviewId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OtherReviewId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid CommentId = Guid.Parse("55555555-5555-5555-5555-555555555555");

        private static readonly Guid OtherCommentId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        private static readonly Guid ReplyId = Guid.Parse("77777777-7777-7777-7777-777777777777");

        private static readonly Error NotFound = Error.NotFound("thing.notFound", "the data store holds no such object");

        private CancellationTokenSource cancellation;

        private ReviewsOperations operations;

        private Mock<IFunctionalProjectService> functionalProjectService;

        private Mock<IReviewService> reviewService;

        private Mock<ICommentService> commentService;

        private Mock<IReplyService> replyService;

        private Mock<IContainmentChainValidator> containmentChainValidator;

        private FunctionalProject project;

        private Review review;

        private Comment comment;

        private Reply reply;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.functionalProjectService = new Mock<IFunctionalProjectService>();
            this.reviewService = new Mock<IReviewService>();
            this.commentService = new Mock<ICommentService>();
            this.replyService = new Mock<IReplyService>();
            this.containmentChainValidator = new Mock<IContainmentChainValidator>(MockBehavior.Strict);

            this.operations = new ReviewsOperations(this.functionalProjectService.Object, this.reviewService.Object, this.commentService.Object,
                this.replyService.Object, new ThingPatcher(new Serializer(), new DeSerializer()), this.containmentChainValidator.Object);

            this.project = new FunctionalProject { Id = ProjectId, Reviews = [ReviewId] };
            this.review = new Review { Id = ReviewId, OwningProject = ProjectId, Title = "before", Description = "the review", Comments = [CommentId] };
            this.comment = new Comment { Id = CommentId, OwningReview = ReviewId, Content = "before", Replies = [ReplyId] };
            this.reply = new Reply { Id = ReplyId, OwningComment = CommentId, Content = "before" };

            this.functionalProjectService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.project]));

            this.reviewService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.review]));

            this.commentService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.comment]));

            this.replyService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.reply]));
        }

        [TearDown]
        public void TearDown()
        {
            this.cancellation.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            var projects = this.functionalProjectService.Object;
            var reviews = this.reviewService.Object;
            var comments = this.commentService.Object;
            var replies = this.replyService.Object;
            var thingPatcher = new Mock<IThingPatcher>().Object;
            var validator = this.containmentChainValidator.Object;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ReviewsOperations(null, reviews, comments, replies, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ReviewsOperations(projects, null, comments, replies, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ReviewsOperations(projects, reviews, null, replies, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ReviewsOperations(projects, reviews, comments, null, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ReviewsOperations(projects, reviews, comments, replies, null, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ReviewsOperations(projects, reviews, comments, replies, thingPatcher, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(new ReviewsOperations(projects, reviews, comments, replies, thingPatcher, validator), Is.InstanceOf<IReviewsOperations>());
            }
        }

        [Test]
        public async Task VerifyGetReviewsAsync()
        {
            IReadOnlyList<IThing> reviews = [this.review];

            this.reviewService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(reviews));

            var result = await this.operations.GetReviewsAsync(ProjectId, true, false, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(reviews));

            // The reviews are those the stored list of reviews of the project names.
            this.VerifyRead<IFunctionalProjectService, IFunctionalProject>(this.functionalProjectService, ProjectId);

            this.reviewService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == ReviewId),
                It.Is<QueryParameter>(query => query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);

            // A project that does not exist is not found, and no review is read.
            this.reviewService.Invocations.Clear();

            this.functionalProjectService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(NotFound);

            result = await this.operations.GetReviewsAsync(ProjectId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.reviewService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateReviewAsync()
        {
            var created = new Review { Id = ReviewId, Title = "the review" };
            IReadOnlyList<IThing> things = [created];

            this.reviewService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(things));

            var result = await this.operations.CreateReviewAsync(ProjectId, created, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(things));

            this.VerifyRead<IFunctionalProjectService, IFunctionalProject>(this.functionalProjectService, ProjectId);

            this.reviewService.Verify(service => service.CreateAsync(It.Is<IReadOnlyList<IThing>>(parts => parts.Count == 1 && parts[0] == created
                && ((Review)parts[0]).OwningProject == ProjectId), this.cancellation.Token), Times.Once);

            // A review of another project is refused, and nothing is created.
            this.reviewService.Invocations.Clear();

            result = await this.operations.CreateReviewAsync(ProjectId, new Review { Id = ReviewId, OwningProject = OtherProjectId }, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(ReviewId, OtherProjectId, ProjectId)]));

            this.reviewService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetReviewAsync()
        {
            IReadOnlyList<IThing> things = [this.comment, this.review];

            this.reviewService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(things));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.GetReviewAsync(ProjectId, ReviewId, false, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(things));

            // One read, with the include flags of the request; the project is not read.
            this.reviewService.Verify(service => service.ReadByIdAsync(ReviewId, It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            this.reviewService.VerifyNoOtherCalls();
            this.functionalProjectService.VerifyNoOtherCalls();
            this.containmentChainValidator.VerifyValidated(this.review, this.cancellation.Token, ProjectId);

            // The error of a route that does not hold is passed on unchanged.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.GetReviewAsync(ProjectId, ReviewId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));
        }

        [Test]
        public async Task VerifyUpdateReviewAsync()
        {
            IReadOnlyList<IThing> updated = [this.review];

            this.reviewService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(updated));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.UpdateReviewAsync(ProjectId, ReviewId, Patch<Review>("""{"title":"after"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            this.VerifyRead<IReviewService, IReview>(this.reviewService, ReviewId);
            this.containmentChainValidator.VerifyValidated(this.review, this.cancellation.Token, ProjectId);

            this.reviewService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((Review)merged[0]).Title == "after" && ((Review)merged[0]).OwningProject == ProjectId), this.cancellation.Token), Times.Once);

            this.functionalProjectService.VerifyNoOtherCalls();

            // The error of a route that does not hold is passed on unchanged, and nothing more is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.UpdateReviewAsync(ProjectId, ReviewId, Patch<Review>("""{"title":"after"}"""), this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.reviewService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyDeleteReviewAsync()
        {
            this.reviewService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.DeleteReviewAsync(ProjectId, ReviewId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.VerifyRead<IReviewService, IReview>(this.reviewService, ReviewId);
            this.containmentChainValidator.VerifyValidated(this.review, this.cancellation.Token, ProjectId);

            this.reviewService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == ReviewId), this.cancellation.Token),
                Times.Once);

            this.functionalProjectService.VerifyNoOtherCalls();

            // The error of a route that does not hold is passed on unchanged, and nothing more is deleted.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.DeleteReviewAsync(ProjectId, ReviewId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.reviewService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyGetReviewCommentsAsync()
        {
            IReadOnlyList<IThing> comments = [this.comment];

            this.commentService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(comments));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.GetReviewCommentsAsync(ProjectId, ReviewId, true, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(comments));

            // The review is read and validated against the route; the comments are those its stored list names.
            this.VerifyRead<IReviewService, IReview>(this.reviewService, ReviewId);
            this.containmentChainValidator.VerifyValidated(this.review, this.cancellation.Token, ProjectId);

            this.commentService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == CommentId),
                It.Is<QueryParameter>(query => query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            this.functionalProjectService.VerifyNoOtherCalls();

            // The error of a route that does not hold is passed on unchanged, and no comment is read.
            this.commentService.Invocations.Clear();
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.GetReviewCommentsAsync(ProjectId, ReviewId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.commentService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddReviewCommentAsync()
        {
            var added = new Comment { Id = CommentId, Content = "the comment" };
            IReadOnlyList<IThing> things = [added];

            this.commentService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(things));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.AddReviewCommentAsync(ProjectId, ReviewId, added, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(things));

            this.VerifyRead<IReviewService, IReview>(this.reviewService, ReviewId);
            this.containmentChainValidator.VerifyValidated(this.review, this.cancellation.Token, ProjectId);

            this.commentService.Verify(service => service.CreateAsync(It.Is<IReadOnlyList<IThing>>(parts => parts.Count == 1 && parts[0] == added
                && ((Comment)parts[0]).OwningReview == ReviewId), this.cancellation.Token), Times.Once);

            // A comment on another review is refused, and nothing is created.
            this.commentService.Invocations.Clear();

            result = await this.operations.AddReviewCommentAsync(ProjectId, ReviewId, new Comment { Id = CommentId, OwningReview = OtherReviewId }, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(CommentId, OtherReviewId, ReviewId)]));

            // The error of a route that does not hold is passed on unchanged, and nothing is created.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.AddReviewCommentAsync(ProjectId, ReviewId, added, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.commentService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateReviewCommentAsync()
        {
            IReadOnlyList<IThing> updated = [this.comment];

            this.commentService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(updated));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.UpdateReviewCommentAsync(ProjectId, ReviewId, CommentId, Patch<Comment>("""{"content":"after"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            this.VerifyRead<ICommentService, IComment>(this.commentService, CommentId);
            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);
            this.reviewService.VerifyNoOtherCalls();

            this.commentService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((Comment)merged[0]).Content == "after" && ((Comment)merged[0]).OwningReview == ReviewId), this.cancellation.Token), Times.Once);

            // The error of a route that does not hold is passed on unchanged, and nothing more is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.UpdateReviewCommentAsync(ProjectId, ReviewId, CommentId, Patch<Comment>("""{"content":"after"}"""), this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.commentService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);

            await Assert.ThatAsync(() => this.operations.UpdateReviewCommentAsync(ProjectId, ReviewId, CommentId, null, this.cancellation.Token),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyDeleteReviewCommentAsync()
        {
            this.commentService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.DeleteReviewCommentAsync(ProjectId, ReviewId, CommentId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.VerifyRead<ICommentService, IComment>(this.commentService, CommentId);
            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);
            this.reviewService.VerifyNoOtherCalls();

            this.commentService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == CommentId), this.cancellation.Token),
                Times.Once);

            // The error of a route that does not hold is passed on unchanged, and nothing more is deleted.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.DeleteReviewCommentAsync(ProjectId, ReviewId, CommentId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.commentService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyGetReviewCommentRepliesAsync()
        {
            IReadOnlyList<IThing> replies = [this.reply];

            this.replyService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(replies));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.GetReviewCommentRepliesAsync(ProjectId, ReviewId, CommentId, false, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(replies));

            // The comment, not the review, is read and validated against the route; the replies are those its stored list names.
            this.VerifyRead<ICommentService, IComment>(this.commentService, CommentId);
            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);
            this.reviewService.VerifyNoOtherCalls();

            this.replyService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == ReplyId),
                It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            // The error of a route that does not hold is passed on unchanged, and no reply is read.
            this.replyService.Invocations.Clear();
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.GetReviewCommentRepliesAsync(ProjectId, ReviewId, CommentId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            // A comment that does not exist is not found, and no reply is read.
            this.commentService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(NotFound);

            result = await this.operations.GetReviewCommentRepliesAsync(ProjectId, ReviewId, CommentId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.replyService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddReviewCommentReplyAsync()
        {
            var added = new Reply { Id = ReplyId, Content = "the reply" };
            IReadOnlyList<IThing> things = [added];

            this.replyService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(things));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.AddReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, added, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(things));

            this.VerifyRead<ICommentService, IComment>(this.commentService, CommentId);
            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);
            this.reviewService.VerifyNoOtherCalls();

            this.replyService.Verify(service => service.CreateAsync(It.Is<IReadOnlyList<IThing>>(parts => parts.Count == 1 && parts[0] == added
                && ((Reply)parts[0]).OwningComment == CommentId), this.cancellation.Token), Times.Once);

            // A reply to another comment is refused, and nothing is created.
            this.replyService.Invocations.Clear();

            result = await this.operations.AddReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, new Reply { Id = ReplyId, OwningComment = OtherCommentId },
                this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(ReplyId, OtherCommentId, CommentId)]));

            // The error of a route that does not hold is passed on unchanged, and nothing is created.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.AddReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, added, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.replyService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateReviewCommentReplyAsync()
        {
            IReadOnlyList<IThing> updated = [this.reply];

            this.replyService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(updated));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.UpdateReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId, Patch<Reply>("""{"content":"after"}"""),
                this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            this.VerifyRead<IReplyService, IReply>(this.replyService, ReplyId);
            this.containmentChainValidator.VerifyValidated(this.reply, this.cancellation.Token, ProjectId, ReviewId, CommentId);
            this.reviewService.VerifyNoOtherCalls();
            this.commentService.VerifyNoOtherCalls();

            this.replyService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((Reply)merged[0]).Content == "after" && ((Reply)merged[0]).OwningComment == CommentId), this.cancellation.Token), Times.Once);

            // A patch that moves the reply to another comment is refused, and nothing more is updated.
            result = await this.operations.UpdateReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId,
                Patch<Reply>($$"""{"owningComment":"{{OtherCommentId}}"}"""), this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(ReplyId, OtherCommentId, CommentId)]));

            this.replyService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);

            // The error of a route that does not hold is passed on unchanged, and nothing more is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.UpdateReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId, Patch<Reply>("""{"content":"after"}"""),
                this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.replyService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);

            await Assert.ThatAsync(() => this.operations.UpdateReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId, null, this.cancellation.Token),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyDeleteReviewCommentReplyAsync()
        {
            this.replyService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.DeleteReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.VerifyRead<IReplyService, IReply>(this.replyService, ReplyId);
            this.containmentChainValidator.VerifyValidated(this.reply, this.cancellation.Token, ProjectId, ReviewId, CommentId);
            this.reviewService.VerifyNoOtherCalls();
            this.commentService.VerifyNoOtherCalls();

            this.replyService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == ReplyId), this.cancellation.Token),
                Times.Once);

            // The error of a route that does not hold is passed on unchanged, and nothing more is deleted.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.DeleteReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.replyService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        private static ThingPatch<TThing> Patch<TThing>(string json) where TThing : class, IThing
        {
            return new ThingPatch<TThing>(JsonNode.Parse(json).AsObject());
        }

        private void VerifyRead<TService, TThing>(Mock<TService> service, Guid id) where TService : class, IBaseService<TThing> where TThing : class, IThing
        {
            service.Verify(mock => mock.ReadByIdAsync(id, It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token),
                Times.Once);
        }
    }
}
