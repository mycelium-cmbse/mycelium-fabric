// ------------------------------------------------------------------------------------------------
//  <copyright file="OperationsBaseTestFixture.cs" company="Starion Group S.A.">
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
    using System.Linq;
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

    // The fixture derives from OperationsBase, so that it reaches the protected flows; a comment is the part, under a review of a project.
    [TestFixture]
    public class OperationsBaseTestFixture : OperationsBase
    {
        private static readonly Guid ProjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid ReviewId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid OtherReviewId = Guid.Parse("55555555-5555-5555-5555-555555555555");

        private static readonly Guid CommentId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        private static readonly Guid OtherCommentId = Guid.Parse("77777777-7777-7777-7777-777777777777");

        private static readonly Guid[] CommentIds = [CommentId, OtherCommentId];

        private static readonly Error NotFound = Error.NotFound("thing.notFound", "the data store holds no such object");

        private CancellationTokenSource cancellation;

        private Mock<ICommentService> commentService;

        private Mock<IContainmentChainValidator> containmentChainValidator;

        private Comment comment;

        private Review review;

        private ThingPatcher thingPatcher;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.commentService = new Mock<ICommentService>();
            this.containmentChainValidator = new Mock<IContainmentChainValidator>();
            this.thingPatcher = new ThingPatcher(new Serializer(), new DeSerializer());
            this.review = new Review { Id = ReviewId, Comments = [.. CommentIds] };
            this.comment = new Comment { Id = CommentId, OwningReview = ReviewId, Content = "before" };

            this.SetUpCommentRead(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.comment]));
            this.containmentChainValidator.SetUpValidation(Result.Success);
        }

        [TearDown]
        public void TearDown()
        {
            this.cancellation.Dispose();
        }

        [Test]
        public void VerifyCheckCreationBody()
        {
            Type[] partClasses = [typeof(Comment)];

            // The body is given back as it is, whatever the order of its objects, with or without the objects created with the root.
            IReadOnlyList<IThing> things = [this.comment, this.review];
            IReadOnlyList<IThing> rootOnly = [this.review];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(CheckCreationBody(things, typeof(Review), partClasses).Value, Is.SameAs(things));
                Assert.That(CheckCreationBody(rootOnly, typeof(Review), partClasses).Value, Is.SameAs(rootOnly));
            }

            // Every refusal says which rule the body breaks, and names the objects that break it.
            AssertBodyInvalid(CheckCreationBody([], typeof(Review), partClasses), "it is empty, where exactly one Review is expected");

            AssertBodyInvalid(CheckCreationBody([this.comment], typeof(Review), partClasses), "it carries no Review, where exactly one is expected");

            AssertBodyInvalid(CheckCreationBody([this.review, new Review { Id = OtherReviewId }], typeof(Review), partClasses),
                $"it carries 2 Review objects, {ReviewId}, {OtherReviewId}, where exactly one is expected");

            AssertBodyInvalid(CheckCreationBody([this.review, new User { Id = OtherCommentId }, new Reply { Id = CommentId }], typeof(Review), partClasses),
                $"it carries User {OtherCommentId}, Reply {CommentId}, where only objects of the classes Review, Comment are accepted");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => CheckCreationBody(null, typeof(Review), partClasses), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => CheckCreationBody(things, null, partClasses), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => CheckCreationBody(things, typeof(Review), null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task VerifyReadAsync()
        {
            var result = await ReadAsync(this.commentService.Object, CommentId, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(this.comment));

            this.commentService.Verify(service => service.ReadByIdAsync(CommentId, It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            // The not-found error of the service is passed on unchanged.
            this.SetUpCommentRead(NotFound);

            result = await ReadAsync(this.commentService.Object, CommentId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            await Assert.ThatAsync(() => ReadAsync<IComment>(null, CommentId, this.cancellation.Token), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyReadPartAsync()
        {
            var result = await ReadPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Value, Is.SameAs(this.comment));

            // The part is read without includes, and validated with the identifiers of the route in route order.
            this.commentService.Verify(service => service.ReadByIdAsync(CommentId, It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);

            // The error of a chain that does not hold is passed on unchanged.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await ReadPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            // The not-found error of the part is passed on unchanged, and no chain is validated.
            this.containmentChainValidator.Invocations.Clear();
            this.SetUpCommentRead(NotFound);

            result = await ReadPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.containmentChainValidator.VerifyNoOtherCalls();

            using (Assert.EnterMultipleScope())
            {
                await Assert.ThatAsync(() => ReadPartAsync<IComment>(null, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ReviewId),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => ReadPartAsync(this.commentService.Object, null, CommentId, this.cancellation.Token, ReviewId),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => ReadPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, null),
                    Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task VerifyGetPartAsync()
        {
            // The read includes objects; the chain validated is that of the requested one, which is not the first of the result.
            IReadOnlyList<IThing> things = [this.review, new Comment { Id = OtherCommentId }, this.comment];

            this.SetUpCommentRead(ErrorOrFactory.From(things));

            var result = await GetPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, true, false, this.cancellation.Token, ProjectId,
                ReviewId);

            Assert.That(result.Value, Is.SameAs(things));

            this.commentService.Verify(service => service.ReadByIdAsync(CommentId, It.Is<QueryParameter>(query => query.IncludeReferenced && !query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            this.commentService.VerifyNoOtherCalls();
            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);

            // The error of a chain that does not hold is passed on unchanged.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await GetPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, false, true, this.cancellation.Token, ProjectId,
                ReviewId);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            // The not-found error of the part is passed on unchanged, and no chain is validated.
            this.containmentChainValidator.Invocations.Clear();
            this.SetUpCommentRead(NotFound);

            result = await GetPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, false, false, this.cancellation.Token, ProjectId,
                ReviewId);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.containmentChainValidator.VerifyNoOtherCalls();

            using (Assert.EnterMultipleScope())
            {
                await Assert.ThatAsync(() => GetPartAsync<IComment>(null, this.containmentChainValidator.Object, CommentId, false, false, this.cancellation.Token, ReviewId),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => GetPartAsync(this.commentService.Object, null, CommentId, false, false, this.cancellation.Token, ReviewId),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => GetPartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, false, false, this.cancellation.Token,
                    null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task VerifyGetPartsAsync()
        {
            IReadOnlyList<IThing> comments = [this.comment];

            this.commentService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(comments));

            var result = await GetPartsAsync(this.ReadReview, Comments, this.commentService.Object, false, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(comments));

            // The parts are those the stored list of the parent names.
            this.commentService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(CommentIds)),
                It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            // A parent that is not found ends the read.
            this.commentService.Invocations.Clear();

            result = await GetPartsAsync(_ => Task.FromResult<ErrorOr<IReview>>(NotFound), Comments, this.commentService.Object, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.commentService.VerifyNoOtherCalls();

            await Assert.ThatAsync(() => GetPartsAsync(this.ReadReview, null, this.commentService.Object, false, false, this.cancellation.Token),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyCreatePartAsync()
        {
            IReadOnlyList<IThing> created = [this.comment];

            this.commentService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(created));

            // An empty owner reference is given the parent of the route.
            var part = new Comment { Id = CommentId };

            var result = await CreatePartAsync(this.ReadReview, this.commentService.Object, part, OwningReview, AssignOwningReview, ReviewId, this.cancellation.Token);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Value, Is.SameAs(created));
                Assert.That(part.OwningReview, Is.EqualTo(ReviewId));
            }

            this.commentService.Verify(service => service.CreateAsync(It.Is<IReadOnlyList<IThing>>(things => things.Count == 1 && things[0] == part), this.cancellation.Token),
                Times.Once);

            // An owner reference that names the parent of the route is kept.
            result = await CreatePartAsync(this.ReadReview, this.commentService.Object, this.comment, OwningReview, AssignOwningReview, ReviewId, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(created));

            // An owner reference that names another object is refused, and nothing is created.
            this.commentService.Invocations.Clear();

            part = new Comment { Id = CommentId, OwningReview = OtherReviewId };

            result = await CreatePartAsync(this.ReadReview, this.commentService.Object, part, OwningReview, AssignOwningReview, ReviewId, this.cancellation.Token);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(CommentId, OtherReviewId, ReviewId)]));
                Assert.That(result.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(part.OwningReview, Is.EqualTo(OtherReviewId));
            }

            // A parent that is not found ends the creation.
            result = await CreatePartAsync(_ => Task.FromResult<ErrorOr<IReview>>(NotFound), this.commentService.Object, this.comment, OwningReview, AssignOwningReview,
                ReviewId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.commentService.VerifyNoOtherCalls();

            await Assert.ThatAsync(() => CreatePartAsync<IReview, IComment>(this.ReadReview, this.commentService.Object, null, OwningReview, AssignOwningReview, ReviewId,
                this.cancellation.Token), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyPatchAsync()
        {
            IReadOnlyList<IThing> updated = [new Comment { Id = CommentId, Content = "after" }];

            this.SetUpCommentUpdate(updated);

            var result = await PatchAsync(this.commentService.Object, this.thingPatcher, CommentId, Patch("""{"content":"after"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            // The stored object is read without includes, and the merged object, not the stored one, is updated.
            this.commentService.Verify(service => service.ReadByIdAsync(CommentId, It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            this.commentService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1 && merged[0] != this.comment
                && ((Comment)merged[0]).Content == "after" && ((Comment)merged[0]).OwningReview == ReviewId), this.cancellation.Token), Times.Once);

            // A patch the patcher refuses is passed on, and nothing is updated.
            this.commentService.Invocations.Clear();

            result = await PatchAsync(this.commentService.Object, this.thingPatcher, CommentId, Patch($$"""{"@id":"{{OtherCommentId}}"}"""), this.cancellation.Token);

            Assert.That(result.FirstError.Code, Is.EqualTo(RequestBodyErrors.PatchIdMismatchCode));

            this.VerifyNotUpdated();

            this.SetUpCommentRead(NotFound);

            result = await PatchAsync(this.commentService.Object, this.thingPatcher, CommentId, Patch("""{"content":"after"}"""), this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.VerifyNotUpdated();

            await Assert.ThatAsync(() => PatchAsync<IComment, Comment>(this.commentService.Object, this.thingPatcher, CommentId, null, this.cancellation.Token),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyPatchPartAsync()
        {
            IReadOnlyList<IThing> updated = [new Comment { Id = CommentId, Content = "after" }];

            this.SetUpCommentUpdate(updated);

            // A patch that keeps the owner reference updates the merged part; the chain validated is that of the stored part.
            var result = await PatchPartAsync(this.commentService.Object, this.containmentChainValidator.Object, this.thingPatcher, CommentId,
                Patch("""{"content":"after"}"""), OwningReview, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Value, Is.SameAs(updated));

            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);

            this.commentService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((Comment)merged[0]).Content == "after" && ((Comment)merged[0]).OwningReview == ReviewId), this.cancellation.Token), Times.Once);

            // A patch that moves the part to another parent is refused, and nothing is updated.
            this.commentService.Invocations.Clear();

            result = await PatchPartAsync(this.commentService.Object, this.containmentChainValidator.Object, this.thingPatcher, CommentId,
                Patch($$"""{"owningReview":"{{OtherReviewId}}"}"""), OwningReview, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(CommentId, OtherReviewId, ReviewId)]));

            this.VerifyNotUpdated();

            // The error of a chain that does not hold is passed on unchanged, and nothing is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await PatchPartAsync(this.commentService.Object, this.containmentChainValidator.Object, this.thingPatcher, CommentId,
                Patch("""{"content":"after"}"""), OwningReview, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.VerifyNotUpdated();

            // The not-found error of the part is passed on unchanged, no chain is validated, and nothing is updated.
            this.containmentChainValidator.Invocations.Clear();
            this.SetUpCommentRead(NotFound);

            result = await PatchPartAsync(this.commentService.Object, this.containmentChainValidator.Object, this.thingPatcher, CommentId,
                Patch("""{"content":"after"}"""), OwningReview, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.containmentChainValidator.VerifyNoOtherCalls();
            this.VerifyNotUpdated();

            var patch = Patch("""{"content":"after"}""");

            using (Assert.EnterMultipleScope())
            {
                await Assert.ThatAsync(() => PatchPartAsync<IComment, Comment>(null, this.containmentChainValidator.Object, this.thingPatcher, CommentId, patch, OwningReview,
                    this.cancellation.Token, ReviewId), Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => PatchPartAsync(this.commentService.Object, null, this.thingPatcher, CommentId, patch, OwningReview, this.cancellation.Token,
                    ReviewId), Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => PatchPartAsync(this.commentService.Object, this.containmentChainValidator.Object, null, CommentId, patch, OwningReview,
                    this.cancellation.Token, ReviewId), Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => PatchPartAsync<IComment, Comment>(this.commentService.Object, this.containmentChainValidator.Object, this.thingPatcher, CommentId,
                    null, OwningReview, this.cancellation.Token, ReviewId), Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => PatchPartAsync(this.commentService.Object, this.containmentChainValidator.Object, this.thingPatcher, CommentId, patch, null,
                    this.cancellation.Token, ReviewId), Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => PatchPartAsync(this.commentService.Object, this.containmentChainValidator.Object, this.thingPatcher, CommentId, patch, OwningReview,
                    this.cancellation.Token, null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task VerifyDeletePartAsync()
        {
            this.commentService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var result = await DeletePartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.containmentChainValidator.VerifyValidated(this.comment, this.cancellation.Token, ProjectId, ReviewId);

            this.commentService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == CommentId), this.cancellation.Token),
                Times.Once);

            // The error of a chain that does not hold is passed on unchanged, and nothing is deleted.
            this.commentService.Invocations.Clear();
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await DeletePartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.commentService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);

            // The not-found error of the part is passed on unchanged, no chain is validated, and nothing is deleted.
            this.containmentChainValidator.Invocations.Clear();
            this.SetUpCommentRead(NotFound);

            result = await DeletePartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ProjectId, ReviewId);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.containmentChainValidator.VerifyNoOtherCalls();
            this.commentService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);

            using (Assert.EnterMultipleScope())
            {
                await Assert.ThatAsync(() => DeletePartAsync<IComment>(null, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, ReviewId),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => DeletePartAsync(this.commentService.Object, null, CommentId, this.cancellation.Token, ReviewId),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => DeletePartAsync(this.commentService.Object, this.containmentChainValidator.Object, CommentId, this.cancellation.Token, null),
                    Throws.TypeOf<ArgumentNullException>());
            }
        }

        private static void AssertBodyInvalid(ErrorOr<IReadOnlyList<IThing>> result, string detail)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.IsError, Is.True);
                Assert.That(result.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(result.FirstError.Code, Is.EqualTo(OperationErrors.BodyInvalidCode));
                Assert.That(result.FirstError.Description, Is.EqualTo($"The request body does not carry the objects the operation creates: {detail}"));
            }
        }

        private static void AssignOwningReview(IComment part, Guid ownerId)
        {
            part.OwningReview = ownerId;
        }

        private static IReadOnlyList<Guid> Comments(IReview parent)
        {
            return parent.Comments;
        }

        private static Guid OwningReview(IComment part)
        {
            return part.OwningReview;
        }

        private static ThingPatch<Comment> Patch(string json)
        {
            return new ThingPatch<Comment>(JsonNode.Parse(json).AsObject());
        }

        private Task<ErrorOr<IReview>> ReadReview(CancellationToken cancellationToken)
        {
            return Task.FromResult<ErrorOr<IReview>>(this.review);
        }

        private void SetUpCommentRead(ErrorOr<IReadOnlyList<IThing>> read)
        {
            this.commentService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>())).ReturnsAsync(read);
        }

        private void SetUpCommentUpdate(IReadOnlyList<IThing> updated)
        {
            this.commentService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(updated));
        }

        private void VerifyNotUpdated()
        {
            this.commentService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
