// ------------------------------------------------------------------------------------------------
//  <copyright file="ReviewsApiTestFixture.cs" company="Starion Group S.A.">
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
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    public class ReviewsApiTestFixture
    {
        private const string PatchBody = """{"name":"renamed"}""";

        private static readonly Guid CommentId = Guid.Parse("77777777-7777-7777-7777-777777777777");

        private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid ReplyId = Guid.Parse("88888888-8888-8888-8888-888888888888");

        private static readonly Guid ReviewId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        private static readonly IReadOnlyList<IThing> Things = [new Review { Id = ReviewId }];

        private static readonly ErrorOr<IReadOnlyList<IThing>> ReturnedThings = ErrorOrFactory.From(Things);

        private FakeLogger<ReviewsApi> logger;

        private Mock<IReviewsOperations> operations;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();
            EndpointHost.ResetMocks();

            this.logger = EndpointHost.Logger<ReviewsApi>();
            this.operations = EndpointHost.Operations<IReviewsOperations>();
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new ReviewsApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(13));
                Assert.That(templates["getReviews"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews"));
                Assert.That(templates["createReview"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews"));
                Assert.That(templates["getReview"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}"));
                Assert.That(templates["deleteReview"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}"));
                Assert.That(templates["updateReview"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}"));
                Assert.That(templates["getReviewComments"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments"));
                Assert.That(templates["addReviewComment"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments"));
                Assert.That(templates["deleteReviewComment"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}"));
                Assert.That(templates["updateReviewComment"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}"));
                Assert.That(templates["getReviewCommentReplies"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies"));
                Assert.That(templates["addReviewCommentReply"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies"));
                Assert.That(templates["deleteReviewCommentReply"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies/{replyId:guid}"));
                Assert.That(templates["updateReviewCommentReply"], Is.EqualTo("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies/{replyId:guid}"));
                Assert.That(app.DeclaredStatusCodes("getReviews"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("createReview"), Is.EqualTo([201, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("getReview"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("deleteReview"), Is.EqualTo([204, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("updateReview"), Is.EqualTo([200, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("getReviewComments"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("addReviewComment"), Is.EqualTo([201, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("deleteReviewComment"), Is.EqualTo([204, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("updateReviewComment"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("getReviewCommentReplies"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("addReviewCommentReply"), Is.EqualTo([201, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("deleteReviewCommentReply"), Is.EqualTo([204, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("updateReviewCommentReply"), Is.EqualTo([200, 404, 500]));
            }
        }

        [Test]
        public async Task VerifyGetReviews()
        {
            this.operations.Setup(operations => operations.GetReviewsAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews?includeReferenced=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getReviews", ProjectId);
            this.operations.Verify(operations => operations.GetReviewsAsync(ProjectId, true, false, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/projects/not-a-uuid/reviews", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateReview()
        {
            this.operations.Setup(operations => operations.CreateReviewAsync(It.IsAny<Guid>(), It.IsAny<Review>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews",
                body: EndpointInvocation.ThingJson("Review", ReviewId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "createReview", ProjectId);
            this.operations.Verify(operations => operations.CreateReviewAsync(ProjectId, It.Is<Review>(review => review.Id == ReviewId), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews", "createReview");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/projects/not-a-uuid/reviews", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetReview()
        {
            this.operations.Setup(operations => operations.GetReviewAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getReview", ProjectId, ReviewId);
            this.operations.Verify(operations => operations.GetReviewAsync(ProjectId, ReviewId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteReview()
        {
            this.operations.Setup(operations => operations.DeleteReviewAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteReview", ProjectId, ReviewId);
            this.operations.Verify(operations => operations.DeleteReviewAsync(ProjectId, ReviewId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateReview()
        {
            this.operations.Setup(operations => operations.UpdateReviewAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ThingPatch<Review>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}", body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateReview", ProjectId, ReviewId);

            this.operations.Verify(operations => operations.UpdateReviewAsync(ProjectId, ReviewId, It.Is<ThingPatch<Review>>(patch => (string)patch.Members["name"] == "renamed"),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}",
                "updateReview");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetReviewComments()
        {
            this.operations.Setup(operations => operations.GetReviewCommentsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments?includeReferenced=true&includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getReviewComments", ProjectId, ReviewId);
            this.operations.Verify(operations => operations.GetReviewCommentsAsync(ProjectId, ReviewId, true, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid/comments",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddReviewComment()
        {
            this.operations.Setup(operations => operations.AddReviewCommentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Comment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments",
                body: EndpointInvocation.ThingJson("Comment", CommentId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "addReviewComment", ProjectId, ReviewId);

            this.operations.Verify(operations => operations.AddReviewCommentAsync(ProjectId, ReviewId, It.Is<Comment>(comment => comment.Id == CommentId),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments",
                "addReviewComment");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid/comments",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteReviewComment()
        {
            this.operations.Setup(operations => operations.DeleteReviewCommentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteReviewComment", ProjectId, ReviewId, CommentId);
            this.operations.Verify(operations => operations.DeleteReviewCommentAsync(ProjectId, ReviewId, CommentId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateReviewComment()
        {
            this.operations.Setup(operations => operations.UpdateReviewCommentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ThingPatch<Comment>>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}",
                body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateReviewComment", ProjectId, ReviewId, CommentId);

            this.operations.Verify(operations => operations.UpdateReviewCommentAsync(ProjectId, ReviewId, CommentId,
                It.Is<ThingPatch<Comment>>(patch => (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}", "updateReviewComment");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetReviewCommentReplies()
        {
            this.operations.Setup(operations => operations.GetReviewCommentRepliesAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getReviewCommentReplies", ProjectId, ReviewId, CommentId);
            this.operations.Verify(operations => operations.GetReviewCommentRepliesAsync(ProjectId, ReviewId, CommentId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid/replies", StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddReviewCommentReply()
        {
            this.operations.Setup(operations => operations.AddReviewCommentReplyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Reply>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies", body: EndpointInvocation.ThingJson("Reply", ReplyId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "addReviewCommentReply", ProjectId, ReviewId, CommentId);

            this.operations.Verify(operations => operations.AddReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, It.Is<Reply>(reply => reply.Id == ReplyId),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies", "addReviewCommentReply");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid/replies", StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteReviewCommentReply()
        {
            this.operations.Setup(operations => operations.DeleteReviewCommentReplyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/{ReplyId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteReviewCommentReply", ProjectId, ReviewId, CommentId, ReplyId);
            this.operations.Verify(operations => operations.DeleteReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/not-a-uuid", StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateReviewCommentReply()
        {
            this.operations.Setup(operations => operations.UpdateReviewCommentReplyAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<ThingPatch<Reply>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/{ReplyId}", body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateReviewCommentReply", ProjectId, ReviewId, CommentId, ReplyId);

            this.operations.Verify(operations => operations.UpdateReviewCommentReplyAsync(ProjectId, ReviewId, CommentId, ReplyId,
                It.Is<ThingPatch<Reply>>(patch => (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/{ReplyId}", "updateReviewCommentReply");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch,
                $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/not-a-uuid", StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }
    }
}
