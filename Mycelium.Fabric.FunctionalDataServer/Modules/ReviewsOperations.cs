// ------------------------------------------------------------------------------------------------
//  <copyright file="ReviewsOperations.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;

    /// <summary>
    /// Serves the operations of the Reviews tag of the interface control document through the service layer: the reviews of a project, the
    /// comments of a review and the replies to a comment. A route is served only when the review belongs to the project, the comment to the review
    /// and the reply to the comment that it names.
    /// </summary>
    public sealed class ReviewsOperations : OperationsBase, IReviewsOperations
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ReviewsOperations"/> class.
        /// </summary>
        /// <param name="functionalProjectService">The service of the functional projects.</param>
        /// <param name="reviewService">The service of the reviews.</param>
        /// <param name="commentService">The service of the comments.</param>
        /// <param name="replyService">The service of the replies.</param>
        /// <param name="thingPatcher">The <see cref="IThingPatcher"/> that applies the patch of an update.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public ReviewsOperations(IFunctionalProjectService functionalProjectService, IReviewService reviewService, ICommentService commentService,
            IReplyService replyService, IThingPatcher thingPatcher)
        {
            this.FunctionalProjectService = functionalProjectService ?? throw new ArgumentNullException(nameof(functionalProjectService));
            this.ReviewService = reviewService ?? throw new ArgumentNullException(nameof(reviewService));
            this.CommentService = commentService ?? throw new ArgumentNullException(nameof(commentService));
            this.ReplyService = replyService ?? throw new ArgumentNullException(nameof(replyService));
            this.ThingPatcher = thingPatcher ?? throw new ArgumentNullException(nameof(thingPatcher));
        }

        /// <summary>
        /// Gets the service of the functional projects.
        /// </summary>
        private IFunctionalProjectService FunctionalProjectService { get; }

        /// <summary>
        /// Gets the service of the reviews.
        /// </summary>
        private IReviewService ReviewService { get; }

        /// <summary>
        /// Gets the service of the comments.
        /// </summary>
        private ICommentService CommentService { get; }

        /// <summary>
        /// Gets the service of the replies.
        /// </summary>
        private IReplyService ReplyService { get; }

        /// <summary>
        /// Gets the <see cref="IThingPatcher"/> that applies the patch of an update.
        /// </summary>
        private IThingPatcher ThingPatcher { get; }

        /// <summary>
        /// Reads the reviews of a project: those its stored list of reviews names.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>The reviews, followed by the Things they include; a not-found error of the project; or the errors of a read.</returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewsAsync(Guid projectId, bool includeReferenced, bool includeComposed, CancellationToken cancellationToken)
        {
            return GetPartsAsync(token => ReadAsync(this.FunctionalProjectService, projectId, token), project => project.Reviews, this.ReviewService,
                includeReferenced, includeComposed, cancellationToken);
        }

        /// <summary>
        /// Creates a review in a project; a review whose owning project is empty is given the project of the route.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="review">The review the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The review, as a one-element array; a not-found error of the project; an <see cref="OperationErrors.OwnerMismatch"/> error; or the errors
        /// of the creation.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="review"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> CreateReviewAsync(Guid projectId, Review review, CancellationToken cancellationToken)
        {
            return CreatePartAsync(token => ReadAsync(this.FunctionalProjectService, projectId, token), this.ReviewService, review,
                created => created.OwningProject, (created, ownerId) => created.OwningProject = ownerId, projectId, cancellationToken);
        }

        /// <summary>
        /// Reads one review of a project, in one read.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The review, followed by the Things it includes; a not-found error of the review, or an <see cref="OperationErrors.PartNotFound"/> error
        /// when it is not a review of the project; or the errors of the read.
        /// </returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewAsync(Guid projectId, Guid reviewId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return GetPartAsync(this.ReviewService, reviewId, stored => stored.OwningProject, projectId, includeReferenced, includeComposed, cancellationToken);
        }

        /// <summary>
        /// Deletes one review of a project; composition carries the delete down to its comments.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error of the review, or an <see cref="OperationErrors.PartNotFound"/> error when it is not a review of
        /// the project; or the errors of the deletion.
        /// </returns>
        public Task<ErrorOr<Deleted>> DeleteReviewAsync(Guid projectId, Guid reviewId, CancellationToken cancellationToken)
        {
            return DeletePartAsync(this.ReviewService, reviewId, stored => stored.OwningProject, projectId, cancellationToken);
        }

        /// <summary>
        /// Updates one review of a project with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="review">The patch of the review the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The review, as a one-element array; a not-found error of the review, or an <see cref="OperationErrors.PartNotFound"/> error when it is not
        /// a review of the project; an <see cref="OperationErrors.OwnerMismatch"/> error when the patch moves it to another project; or the errors of
        /// the patch or of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="review"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateReviewAsync(Guid projectId, Guid reviewId, ThingPatch<Review> review, CancellationToken cancellationToken)
        {
            return PatchPartAsync(this.ReviewService, this.ThingPatcher, reviewId, review, stored => stored.OwningProject, projectId, cancellationToken);
        }

        /// <summary>
        /// Reads the comments of a review of a project: those the stored list of comments of the review names.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The comments, followed by the Things they include; a not-found error of the review, or an <see cref="OperationErrors.PartNotFound"/> error
        /// when it is not a review of the project; or the errors of a read.
        /// </returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewCommentsAsync(Guid projectId, Guid reviewId, bool includeReferenced, bool includeComposed,
            CancellationToken cancellationToken)
        {
            return GetPartsAsync(token => this.ReadReviewAsync(projectId, reviewId, token), stored => stored.Comments, this.CommentService, includeReferenced,
                includeComposed, cancellationToken);
        }

        /// <summary>
        /// Adds a comment to a review of a project; a comment whose owning review is empty is given the review of the route.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="comment">The comment the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The comment, as a one-element array; a not-found error of the review, or an <see cref="OperationErrors.PartNotFound"/> error when it is not
        /// a review of the project; an <see cref="OperationErrors.OwnerMismatch"/> error; or the errors of the creation.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="comment"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> AddReviewCommentAsync(Guid projectId, Guid reviewId, Comment comment, CancellationToken cancellationToken)
        {
            return CreatePartAsync(token => this.ReadReviewAsync(projectId, reviewId, token), this.CommentService, comment, created => created.OwningReview,
                (created, ownerId) => created.OwningReview = ownerId, reviewId, cancellationToken);
        }

        /// <summary>
        /// Deletes a comment of a review of a project; composition carries the delete down to its replies.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error of the review or of the comment, or an <see cref="OperationErrors.PartNotFound"/> error when the
        /// route does not hold; or the errors of the deletion.
        /// </returns>
        public Task<ErrorOr<Deleted>> DeleteReviewCommentAsync(Guid projectId, Guid reviewId, Guid commentId, CancellationToken cancellationToken)
        {
            return DeletePartAsync(token => this.ReadReviewAsync(projectId, reviewId, token), this.CommentService, commentId, stored => stored.OwningReview, reviewId,
                cancellationToken);
        }

        /// <summary>
        /// Updates a comment of a review of a project with the patch the request body carries: the members it omits keep their stored value.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="comment">The patch of the comment the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The comment, as a one-element array; a not-found error of the review or of the comment, or an <see cref="OperationErrors.PartNotFound"/>
        /// error when the route does not hold; an <see cref="OperationErrors.OwnerMismatch"/> error when the patch moves it to another review; or the
        /// errors of the patch or of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="comment"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateReviewCommentAsync(Guid projectId, Guid reviewId, Guid commentId, ThingPatch<Comment> comment,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(comment);

            return this.ReadReviewAsync(projectId, reviewId, cancellationToken).ThenAsync(_ => PatchPartAsync(this.CommentService, this.ThingPatcher, commentId,
                comment, stored => stored.OwningReview, reviewId, cancellationToken));
        }

        /// <summary>
        /// Reads the replies to a comment of a review of a project: those the stored list of replies of the comment names.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="includeReferenced">Adds every Thing referenced, other than by composition, by a returned Thing.</param>
        /// <param name="includeComposed">Adds every Thing composed, directly or transitively, into a returned Thing.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The replies, followed by the Things they include; a not-found error of the review or of the comment, or an
        /// <see cref="OperationErrors.PartNotFound"/> error when the route does not hold; or the errors of a read.
        /// </returns>
        public Task<ErrorOr<IReadOnlyList<IThing>>> GetReviewCommentRepliesAsync(Guid projectId, Guid reviewId, Guid commentId, bool includeReferenced,
            bool includeComposed, CancellationToken cancellationToken)
        {
            return GetPartsAsync(token => this.ReadCommentAsync(projectId, reviewId, commentId, token), stored => stored.Replies, this.ReplyService, includeReferenced,
                includeComposed, cancellationToken);
        }

        /// <summary>
        /// Adds a reply to a comment of a review of a project; a reply whose owning comment is empty is given the comment of the route.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="reply">The reply the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The reply, as a one-element array; a not-found error of the review or of the comment, or an <see cref="OperationErrors.PartNotFound"/>
        /// error when the route does not hold; an <see cref="OperationErrors.OwnerMismatch"/> error; or the errors of the creation.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="reply"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> AddReviewCommentReplyAsync(Guid projectId, Guid reviewId, Guid commentId, Reply reply, CancellationToken cancellationToken)
        {
            return CreatePartAsync(token => this.ReadCommentAsync(projectId, reviewId, commentId, token), this.ReplyService, reply, created => created.OwningComment,
                (created, ownerId) => created.OwningComment = ownerId, commentId, cancellationToken);
        }

        /// <summary>
        /// Deletes a reply to a comment of a review of a project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="replyId">The identifier of the reply.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error of the review, of the comment or of the reply, or an <see cref="OperationErrors.PartNotFound"/>
        /// error when the route does not hold; or the errors of the deletion.
        /// </returns>
        public Task<ErrorOr<Deleted>> DeleteReviewCommentReplyAsync(Guid projectId, Guid reviewId, Guid commentId, Guid replyId, CancellationToken cancellationToken)
        {
            return DeletePartAsync(token => this.ReadCommentAsync(projectId, reviewId, commentId, token), this.ReplyService, replyId, stored => stored.OwningComment,
                commentId, cancellationToken);
        }

        /// <summary>
        /// Updates a reply to a comment of a review of a project with the patch the request body carries: the members it omits keep their stored
        /// value.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="replyId">The identifier of the reply.</param>
        /// <param name="reply">The patch of the reply the request body carries.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The reply, as a one-element array; a not-found error of the review, of the comment or of the reply, or an
        /// <see cref="OperationErrors.PartNotFound"/> error when the route does not hold; an <see cref="OperationErrors.OwnerMismatch"/> error when
        /// the patch moves it to another comment; or the errors of the patch or of the update.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="reply"/> is null.</exception>
        public Task<ErrorOr<IReadOnlyList<IThing>>> UpdateReviewCommentReplyAsync(Guid projectId, Guid reviewId, Guid commentId, Guid replyId, ThingPatch<Reply> reply,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(reply);

            return this.ReadCommentAsync(projectId, reviewId, commentId, cancellationToken).ThenAsync(_ => PatchPartAsync(this.ReplyService, this.ThingPatcher,
                replyId, reply, stored => stored.OwningComment, commentId, cancellationToken));
        }

        /// <summary>
        /// Reads, with no includes, a comment of a review of a project, and checks that the review belongs to the project and the comment to the
        /// review.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="commentId">The identifier of the comment.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The comment; a not-found error of the review or of the comment; or an <see cref="OperationErrors.PartNotFound"/> error when the route does
        /// not hold.
        /// </returns>
        private Task<ErrorOr<IComment>> ReadCommentAsync(Guid projectId, Guid reviewId, Guid commentId, CancellationToken cancellationToken)
        {
            return ReadPartAsync(token => this.ReadReviewAsync(projectId, reviewId, token), this.CommentService, commentId, stored => stored.OwningReview, reviewId,
                cancellationToken);
        }

        /// <summary>
        /// Reads, with no includes, a review of a project, and checks that it belongs to the project.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="reviewId">The identifier of the review.</param>
        /// <param name="cancellationToken">The token that cancels the operation.</param>
        /// <returns>
        /// The review; a not-found error of the review; or an <see cref="OperationErrors.PartNotFound"/> error when it is not a review of the
        /// project.
        /// </returns>
        private Task<ErrorOr<IReview>> ReadReviewAsync(Guid projectId, Guid reviewId, CancellationToken cancellationToken)
        {
            return ReadPartAsync(this.ReviewService, reviewId, stored => stored.OwningProject, projectId, cancellationToken);
        }
    }
}
