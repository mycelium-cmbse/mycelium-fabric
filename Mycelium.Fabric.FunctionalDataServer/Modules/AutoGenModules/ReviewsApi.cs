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
    using System.CodeDom.Compiler;

    using Carter;

    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Routing;

    /// <summary>
    /// Provides the Reviews routes that the interface control document of the
    /// Mycelium Functional Data Service requires the platform to expose.
    /// </summary>
    /// <remarks>
    /// Only the route registration is generated. Each route is mapped onto a hand-written static handler of
    /// the same name declared on the companion partial. A Carter module carries no dependencies of its own:
    /// the handler receives whatever services it needs from dependency injection through minimal-API
    /// parameter binding, and reads query parameters from the request.
    /// </remarks>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public partial class ReviewsApi : ICarterModule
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
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
