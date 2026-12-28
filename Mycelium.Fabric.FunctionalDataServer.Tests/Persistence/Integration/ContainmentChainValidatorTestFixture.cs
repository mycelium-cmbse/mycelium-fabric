// ------------------------------------------------------------------------------------------------
//  <copyright file="ContainmentChainValidatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence.Integration
{
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Services;

    using NUnit.Framework;

    [TestFixture]
    [Category("Integration")]
    public class ContainmentChainValidatorTestFixture
    {
        private ServiceProvider serviceProvider;

        private AsyncServiceScope scope;

        private IContainmentChainValidator validator;

        [SetUp]
        public void SetUp()
        {
            this.serviceProvider = PostgreSqlTestHost.CreateServiceProvider();
            this.scope = this.serviceProvider.CreateAsyncScope();
            this.validator = this.scope.ServiceProvider.GetRequiredService<IContainmentChainValidator>();
        }

        [TearDown]
        public async Task TearDown()
        {
            await this.scope.DisposeAsync();
            await this.serviceProvider.DisposeAsync();
        }

        [Test]
        public async Task VerifyValidateAsync()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var otherSeed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var (review, comment, reply) = await PostgreSqlTestHost.SeedMessagesAsync(this.serviceProvider, seed.Project.Id, seed.User.Id);
            var (otherReview, otherComment, _) = await PostgreSqlTestHost.SeedMessagesAsync(this.serviceProvider, otherSeed.Project.Id, otherSeed.User.Id);
            var projectId = seed.Project.Id;

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.validator.ValidateAsync(review, CancellationToken.None, projectId)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(comment, CancellationToken.None, projectId, review.Id)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(comment, CancellationToken.None, review.Id)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(reply, CancellationToken.None, projectId, review.Id, comment.Id)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(reply, CancellationToken.None, review.Id, comment.Id)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(reply, CancellationToken.None, comment.Id)).IsError, Is.False);
            }

            // The chain of the reply is broken at one level at a time, by a stored object of the class of that level.
            AssertContainerNotFound(await this.validator.ValidateAsync(reply, CancellationToken.None, projectId, review.Id, otherComment.Id));
            AssertContainerNotFound(await this.validator.ValidateAsync(reply, CancellationToken.None, projectId, otherReview.Id, comment.Id));
            AssertContainerNotFound(await this.validator.ValidateAsync(reply, CancellationToken.None, otherSeed.Project.Id, review.Id, comment.Id));
        }

        private static void AssertContainerNotFound(ErrorOr<Success> result)
        {
            Assert.That(result.IsError, Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Errors, Has.Count.EqualTo(1));
                Assert.That(result.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(result.FirstError.Code, Is.EqualTo("thing.container.notFound"));
            }
        }
    }
}
