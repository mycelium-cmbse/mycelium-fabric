// ------------------------------------------------------------------------------------------------
//  <copyright file="ReviewRoutesTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence.Integration
{
    using System;
    using System.Net.Http;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    // Serves the nested review routes from the application host, over the data store of the PostgreSqlTestHost.
    [TestFixture]
    [Category("Integration")]
    public class ReviewRoutesTestFixture
    {
        private FunctionalDataApplicationFactory applicationFactory;

        private WebApplicationFactory<ApiBase> factory;

        private ServiceProvider serviceProvider;

        private HttpClient client;

        private Guid projectId;

        private Guid otherProjectId;

        private (Review Review, Comment Comment, Reply Reply) messages;

        private (Review Review, Comment Comment, Reply Reply) otherMessages;

        [OneTimeSetUp]
        public void StartHost()
        {
            this.applicationFactory = new FunctionalDataApplicationFactory();
            this.factory = PostgreSqlTestHost.ServeDataStore(this.applicationFactory);
            this.client = FunctionalDataApplicationFactory.CreateAuthorizedClient(this.factory);
            this.serviceProvider = PostgreSqlTestHost.CreateServiceProvider();
        }

        [OneTimeTearDown]
        public async Task StopHostAsync()
        {
            this.client.Dispose();
            await this.factory.DisposeAsync();
            await this.applicationFactory.DisposeAsync();
            await this.serviceProvider.DisposeAsync();
        }

        [SetUp]
        public async Task SetUpAsync()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var otherSeed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);

            this.projectId = seed.Project.Id;
            this.otherProjectId = otherSeed.Project.Id;
            this.messages = await PostgreSqlTestHost.SeedMessagesAsync(this.serviceProvider, this.projectId, seed.User.Id);
            this.otherMessages = await PostgreSqlTestHost.SeedMessagesAsync(this.serviceProvider, this.otherProjectId, otherSeed.User.Id);
        }

        [Test]
        public async Task VerifyGetReview()
        {
            var reviewId = this.messages.Review.Id;

            var invocation = await EndpointInvocation.SendAsync(this.client, HttpMethod.Get, ReviewPath(this.projectId, reviewId));

            Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status200OK));

            var payload = invocation.Payload();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(payload.GetArrayLength(), Is.EqualTo(1));
                Assert.That(payload[0].GetProperty("@id").GetGuid(), Is.EqualTo(reviewId));
            }

            invocation = await EndpointInvocation.SendAsync(this.client, HttpMethod.Get, ReviewPath(this.otherProjectId, reviewId));

            invocation.AssertError(StatusCodes.Status404NotFound, "getReview: ");
        }

        [Test]
        public async Task VerifyDeleteReviewCommentReply()
        {
            var (review, comment, reply) = this.messages;

            // The route names, at one level at a time, another stored object of the class of that level.
            string[] brokenPaths =
            [
                ReplyPath(this.otherProjectId, review.Id, comment.Id, reply.Id),
                ReplyPath(this.projectId, this.otherMessages.Review.Id, comment.Id, reply.Id),
                ReplyPath(this.projectId, review.Id, this.otherMessages.Comment.Id, reply.Id)
            ];

            foreach (var brokenPath in brokenPaths)
            {
                var refused = await EndpointInvocation.SendAsync(this.client, HttpMethod.Delete, brokenPath);

                refused.AssertError(StatusCodes.Status404NotFound, "deleteReviewCommentReply: ");

                Assert.That(await PostgreSqlTestHost.CountThingsAsync(reply.Id), Is.EqualTo(1));
            }

            var invocation = await EndpointInvocation.SendAsync(this.client, HttpMethod.Delete, ReplyPath(this.projectId, review.Id, comment.Id, reply.Id));

            invocation.AssertNoContent();

            Assert.That(await PostgreSqlTestHost.CountThingsAsync(reply.Id), Is.Zero);
        }

        private static string ReviewPath(Guid projectId, Guid reviewId)
        {
            return $"/mycelium/projects/{projectId}/reviews/{reviewId}";
        }

        private static string ReplyPath(Guid projectId, Guid reviewId, Guid commentId, Guid replyId)
        {
            return $"{ReviewPath(projectId, reviewId)}/comments/{commentId}/replies/{replyId}";
        }
    }
}
