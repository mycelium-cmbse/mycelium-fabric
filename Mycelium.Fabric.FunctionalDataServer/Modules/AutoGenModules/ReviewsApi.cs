// ------------------------------------------------------------------------------------------------
//  <copyright file="ReviewsApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.CodeDom.Compiler;
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Routing;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Provides the Reviews routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// The route registration and the request handlers are generated. Each generated handler binds the
    /// request and calls the hand-written implementation of the operations interface of the tag, which
    /// serves it; <see cref="ApiBase" /> writes the response. The handler of an operation that the interface
    /// control document marks as internal is hand-written on the companion partial.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class ReviewsApi : ApiBase, ICarterModule
    {
        /// <summary>
        /// Invoked at startup to add routes to the HTTP pipeline
        /// </summary>
        /// <remarks>Implementations of <see cref="ICarterModule"/> should not inject constructor dependencies. All dependencies should be supplied in the route <see cref="RequestDelegate"/></remarks>
        /// <param name="app">An instance of <see cref="IEndpointRouteBuilder"/></param>
        public void AddRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/mycelium/projects/{projectId:guid}/reviews", GetReviews)
                .WithName("getReviews")
                .WithSummary("Get reviews")
                .WithTags("Reviews");

            app.MapPost("/mycelium/projects/{projectId:guid}/reviews", CreateReview)
                .WithName("createReview")
                .WithSummary("Create review")
                .WithTags("Reviews");

            app.MapGet("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}", GetReview)
                .WithName("getReview")
                .WithSummary("Get review")
                .WithTags("Reviews");

            app.MapDelete("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}", DeleteReview)
                .WithName("deleteReview")
                .WithSummary("Delete review")
                .WithTags("Reviews");

            app.MapPatch("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}", UpdateReview)
                .WithName("updateReview")
                .WithSummary("Update review")
                .WithTags("Reviews");

            app.MapGet("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments", GetReviewComments)
                .WithName("getReviewComments")
                .WithSummary("Get review comments")
                .WithTags("Reviews");

            app.MapPost("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments", AddReviewComment)
                .WithName("addReviewComment")
                .WithSummary("Add review comment")
                .WithTags("Reviews");

            app.MapDelete("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}", DeleteReviewComment)
                .WithName("deleteReviewComment")
                .WithSummary("Delete review comment")
                .WithTags("Reviews");

            app.MapPatch("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}", UpdateReviewComment)
                .WithName("updateReviewComment")
                .WithSummary("Update review comment")
                .WithTags("Reviews");

            app.MapGet("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies", GetReviewCommentReplies)
                .WithName("getReviewCommentReplies")
                .WithSummary("Get review comment replies")
                .WithTags("Reviews");

            app.MapPost("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies", AddReviewCommentReply)
                .WithName("addReviewCommentReply")
                .WithSummary("Add review comment reply")
                .WithTags("Reviews");

            app.MapDelete("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies/{replyId:guid}", DeleteReviewCommentReply)
                .WithName("deleteReviewCommentReply")
                .WithSummary("Delete review comment reply")
                .WithTags("Reviews");

            app.MapPatch("/mycelium/projects/{projectId:guid}/reviews/{reviewId:guid}/comments/{commentId:guid}/replies/{replyId:guid}", UpdateReviewCommentReply)
                .WithName("updateReviewCommentReply")
                .WithSummary("Update review comment reply")
                .WithTags("Reviews");
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/reviews</c>, the <c>getReviews</c> operation: Get reviews.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetReviews(HttpContext context, Guid projectId, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getReviews", logger, 200,
                cancellationToken => operations.GetReviewsAsync(projectId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/reviews</c>, the <c>createReview</c> operation: Create review.
        /// </summary>
        /// <remarks>
        /// Both branches live in the Concurrent Server, so only their identifiers are held here. Refused unless the target branch is protected and every reviewer is a project member.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="review">The request body, bound as the <see cref="Review" /> it carries.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task CreateReview(HttpContext context, Guid projectId, ThingBody<Review> review, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleAsync(context, "createReview", logger, 201, review.Content,
                (content, cancellationToken) => operations.CreateReviewAsync(projectId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/reviews/{reviewId}</c>, the <c>getReview</c> operation: Get review.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetReview(HttpContext context, Guid projectId, Guid reviewId, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getReview", logger, 200,
                cancellationToken => operations.GetReviewAsync(projectId, reviewId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}/reviews/{reviewId}</c>, the <c>deleteReview</c> operation: Delete review.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to every comment thread.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeleteReview(HttpContext context, Guid projectId, Guid reviewId, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleNoContentAsync(context, "deleteReview", logger, 204,
                cancellationToken => operations.DeleteReviewAsync(projectId, reviewId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}/reviews/{reviewId}</c>, the <c>updateReview</c> operation: Update review.
        /// </summary>
        /// <remarks>
        /// Carries the status and the reviewer set, so submitting, approving and requesting changes are all status changes. Refused unless every reviewer of an open review is a project member.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="review">The request body, bound as a patch of an existing <see cref="Review" />.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 409)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateReview(HttpContext context, Guid projectId, Guid reviewId, ThingPatchBody<Review> review, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleAsync(context, "updateReview", logger, 200, review.Content,
                (content, cancellationToken) => operations.UpdateReviewAsync(projectId, reviewId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/reviews/{reviewId}/comments</c>, the <c>getReviewComments</c> operation: Get review comments.
        /// </summary>
        /// <remarks>
        /// Replies are identified rather than nested; includeComposed brings them into the same response.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetReviewComments(HttpContext context, Guid projectId, Guid reviewId, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getReviewComments", logger, 200,
                cancellationToken => operations.GetReviewCommentsAsync(projectId, reviewId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/reviews/{reviewId}/comments</c>, the <c>addReviewComment</c> operation: Add review comment.
        /// </summary>
        /// <remarks>
        /// A quote is a comment carrying the message it quotes; a reply is posted on the comment&apos;s own replies route.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="comment">The request body, bound as the <see cref="Comment" /> it carries.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task AddReviewComment(HttpContext context, Guid projectId, Guid reviewId, ThingBody<Comment> comment, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleAsync(context, "addReviewComment", logger, 201, comment.Content,
                (content, cancellationToken) => operations.AddReviewCommentAsync(projectId, reviewId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}/reviews/{reviewId}/comments/{commentId}</c>, the <c>deleteReviewComment</c> operation: Delete review comment.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to the replies.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeleteReviewComment(HttpContext context, Guid projectId, Guid reviewId, Guid commentId, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleNoContentAsync(context, "deleteReviewComment", logger, 204,
                cancellationToken => operations.DeleteReviewCommentAsync(projectId, reviewId, commentId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}/reviews/{reviewId}/comments/{commentId}</c>, the <c>updateReviewComment</c> operation: Update review comment.
        /// </summary>
        /// <remarks>
        /// Resolving a comment is a status change.
        /// </remarks>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="comment">The request body, bound as a patch of an existing <see cref="Comment" />.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateReviewComment(HttpContext context, Guid projectId, Guid reviewId, Guid commentId, ThingPatchBody<Comment> comment, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleAsync(context, "updateReviewComment", logger, 200, comment.Content,
                (content, cancellationToken) => operations.UpdateReviewCommentAsync(projectId, reviewId, commentId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>GET /mycelium/projects/{projectId}/reviews/{reviewId}/comments/{commentId}/replies</c>, the <c>getReviewCommentReplies</c> operation: Get review comment replies.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task GetReviewCommentReplies(HttpContext context, Guid projectId, Guid reviewId, Guid commentId, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger, bool includeReferenced = false, bool includeComposed = false)
        {
            return HandleAsync(context, "getReviewCommentReplies", logger, 200,
                cancellationToken => operations.GetReviewCommentRepliesAsync(projectId, reviewId, commentId, includeReferenced, includeComposed, cancellationToken));
        }

        /// <summary>
        /// Handles <c>POST /mycelium/projects/{projectId}/reviews/{reviewId}/comments/{commentId}/replies</c>, the <c>addReviewCommentReply</c> operation: Add review comment reply.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="reply">The request body, bound as the <see cref="Reply" /> it carries.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(201)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task AddReviewCommentReply(HttpContext context, Guid projectId, Guid reviewId, Guid commentId, ThingBody<Reply> reply, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleAsync(context, "addReviewCommentReply", logger, 201, reply.Content,
                (content, cancellationToken) => operations.AddReviewCommentReplyAsync(projectId, reviewId, commentId, content, cancellationToken));
        }

        /// <summary>
        /// Handles <c>DELETE /mycelium/projects/{projectId}/reviews/{reviewId}/comments/{commentId}/replies/{replyId}</c>, the <c>deleteReviewCommentReply</c> operation: Delete review comment reply.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="replyId">The identifier of the reply.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(204)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task DeleteReviewCommentReply(HttpContext context, Guid projectId, Guid reviewId, Guid commentId, Guid replyId, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleNoContentAsync(context, "deleteReviewCommentReply", logger, 204,
                cancellationToken => operations.DeleteReviewCommentReplyAsync(projectId, reviewId, commentId, replyId, cancellationToken));
        }

        /// <summary>
        /// Handles <c>PATCH /mycelium/projects/{projectId}/reviews/{reviewId}/comments/{commentId}/replies/{replyId}</c>, the <c>updateReviewCommentReply</c> operation: Update review comment reply.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="replyId">The identifier of the reply.</param>
        /// <param name="reply">The request body, bound as a patch of an existing <see cref="Reply" />.</param>
        /// <param name="operations">The operations of the Reviews tag, which serve the request.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        [ProducesResponseType(200)]
        [ProducesResponseType(typeof(Error), 404)]
        [ProducesResponseType(typeof(Error), 500)]
        private static Task UpdateReviewCommentReply(HttpContext context, Guid projectId, Guid reviewId, Guid commentId, Guid replyId, ThingPatchBody<Reply> reply, [FromServices] IReviewsOperations operations, ILogger<ReviewsApi> logger)
        {
            return HandleAsync(context, "updateReviewCommentReply", logger, 200, reply.Content,
                (content, cancellationToken) => operations.UpdateReviewCommentReplyAsync(projectId, reviewId, commentId, replyId, content, cancellationToken));
        }
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
