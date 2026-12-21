// ------------------------------------------------------------------------------------------------
//  <copyright file="IReviewsOperations.cs" company="Starion Group S.A.">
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
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Defines the operations of the Reviews tag of the interface control document of
    /// the Mycelium Functional Data Service, which the generated handlers of
    /// <see cref="ReviewsApi" /> call and a hand-written class implements.
    /// </summary>
    [GeneratedCode("Mycelium.SDK", "latest")]
    public interface IReviewsOperations
    {
        /// <summary>
        /// Get reviews.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The reviews, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewsAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Create review.
        /// </summary>
        /// <remarks>
        /// Both branches live in the Concurrent Server, so only their identifiers are held here. Refused unless the target branch is protected and every reviewer is a project member.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="review">The <see cref="Review" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The review, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateReviewAsync(Guid projectId, Review review, CancellationToken cancellationToken);

        /// <summary>
        /// Get review.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The review, followed by the Things it includes when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewAsync(Guid projectId, Guid reviewId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Delete review.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to every comment thread.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> DeleteReviewAsync(Guid projectId, Guid reviewId, CancellationToken cancellationToken);

        /// <summary>
        /// Update review.
        /// </summary>
        /// <remarks>
        /// Carries the status and the reviewer set, so submitting, approving and requesting changes are all status changes. Refused unless every reviewer of an open review is a project member.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="review">The patch of the <see cref="Review" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The review, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateReviewAsync(Guid projectId, Guid reviewId, ThingPatch<Review> review, CancellationToken cancellationToken);

        /// <summary>
        /// Get review comments.
        /// </summary>
        /// <remarks>
        /// Replies are identified rather than nested; includeComposed brings them into the same response.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The comments, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewCommentsAsync(Guid projectId, Guid reviewId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Add review comment.
        /// </summary>
        /// <remarks>
        /// A quote is a comment carrying the message it quotes; a reply is posted on the comment&apos;s own replies route.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="comment">The <see cref="Comment" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The comment, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> AddReviewCommentAsync(Guid projectId, Guid reviewId, Comment comment, CancellationToken cancellationToken);

        /// <summary>
        /// Delete review comment.
        /// </summary>
        /// <remarks>
        /// Composition carries the delete down to the replies.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> DeleteReviewCommentAsync(Guid projectId, Guid reviewId, Guid commentId, CancellationToken cancellationToken);

        /// <summary>
        /// Update review comment.
        /// </summary>
        /// <remarks>
        /// Resolving a comment is a status change.
        /// </remarks>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="comment">The patch of the <see cref="Comment" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The comment, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateReviewCommentAsync(Guid projectId, Guid reviewId, Guid commentId, ThingPatch<Comment> comment, CancellationToken cancellationToken);

        /// <summary>
        /// Get review comment replies.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The replies, followed by the Things they include when an include parameter is set. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewCommentRepliesAsync(Guid projectId, Guid reviewId, Guid commentId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken);

        /// <summary>
        /// Add review comment reply.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="reply">The <see cref="Reply" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The reply, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> AddReviewCommentReplyAsync(Guid projectId, Guid reviewId, Guid commentId, Reply reply, CancellationToken cancellationToken);

        /// <summary>
        /// Delete review comment reply.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="replyId">The identifier of the reply.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// A <see cref="Deleted" /> result once the operation has completed; otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<Deleted>> DeleteReviewCommentReplyAsync(Guid projectId, Guid reviewId, Guid commentId, Guid replyId, CancellationToken cancellationToken);

        /// <summary>
        /// Update review comment reply.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="replyId">The identifier of the reply.</param>
        /// <param name="reply">The patch of the <see cref="Reply" /> that the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The reply, as a one-element array. Otherwise, the errors that prevented the operation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateReviewCommentReplyAsync(Guid projectId, Guid reviewId, Guid commentId, Guid replyId, ThingPatch<Reply> reply, CancellationToken cancellationToken);
    }
}

// ------------------------------------------------------------------------------------------------
// --------THIS IS AN AUTOMATICALLY GENERATED FILE. ANY MANUAL CHANGES WILL BE OVERWRITTEN!--------
// ------------------------------------------------------------------------------------------------
