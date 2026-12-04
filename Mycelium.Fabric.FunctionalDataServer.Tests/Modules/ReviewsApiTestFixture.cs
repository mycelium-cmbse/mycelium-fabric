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
    using System.Net.Http;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [TestFixture]
    public class ReviewsApiTestFixture
    {
        private static readonly Guid CommentId = Guid.Parse("77777777-7777-7777-7777-777777777777");

        private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid ReplyId = Guid.Parse("88888888-8888-8888-8888-888888888888");

        private static readonly Guid ReviewId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        private FakeLogger<ReviewsApi> logger;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();

            this.logger = EndpointHost.Logger<ReviewsApi>();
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
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews");

            invocation.AssertNotYetImplemented("getReviews");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getReviews", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects/not-a-uuid/reviews");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyCreateReview()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews");

            invocation.AssertNotYetImplemented("createReview");

            EndpointInvocation.VerifyInformationLogged(this.logger, "createReview", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/projects/not-a-uuid/reviews");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetReview()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}");

            invocation.AssertNotYetImplemented("getReview");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getReview", ProjectId, ReviewId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeleteReview()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}");

            invocation.AssertNotYetImplemented("deleteReview");

            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteReview", ProjectId, ReviewId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateReview()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}");

            invocation.AssertNotYetImplemented("updateReview");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateReview", ProjectId, ReviewId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetReviewComments()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments");

            invocation.AssertNotYetImplemented("getReviewComments");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getReviewComments", ProjectId, ReviewId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid/comments");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyAddReviewComment()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments");

            invocation.AssertNotYetImplemented("addReviewComment");

            EndpointInvocation.VerifyInformationLogged(this.logger, "addReviewComment", ProjectId, ReviewId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews/not-a-uuid/comments");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeleteReviewComment()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}");

            invocation.AssertNotYetImplemented("deleteReviewComment");

            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteReviewComment", ProjectId, ReviewId, CommentId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateReviewComment()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}");

            invocation.AssertNotYetImplemented("updateReviewComment");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateReviewComment", ProjectId, ReviewId, CommentId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetReviewCommentReplies()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies");

            invocation.AssertNotYetImplemented("getReviewCommentReplies");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getReviewCommentReplies", ProjectId, ReviewId, CommentId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid/replies");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyAddReviewCommentReply()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies");

            invocation.AssertNotYetImplemented("addReviewCommentReply");

            EndpointInvocation.VerifyInformationLogged(this.logger, "addReviewCommentReply", ProjectId, ReviewId, CommentId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/not-a-uuid/replies");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeleteReviewCommentReply()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/{ReplyId}");

            invocation.AssertNotYetImplemented("deleteReviewCommentReply");

            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteReviewCommentReply", ProjectId, ReviewId, CommentId, ReplyId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateReviewCommentReply()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/{ReplyId}");

            invocation.AssertNotYetImplemented("updateReviewCommentReply");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateReviewCommentReply", ProjectId, ReviewId, CommentId, ReplyId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/reviews/{ReviewId}/comments/{CommentId}/replies/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }
    }
}
