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
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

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

            // The chain can go up to the organization of the project, which has no owner a further identifier could name.
            var organizationId = seed.Organization.Id;

            Assert.That((await this.validator.ValidateAsync(review, CancellationToken.None, organizationId, projectId)).IsError, Is.False);
            AssertContainerNotFound(await this.validator.ValidateAsync(review, CancellationToken.None, otherSeed.Organization.Id, organizationId, projectId));

            // The other classes a nested route serves, each under its owner, then under another stored object of the class of its owner.
            var (organizationMember, projectMember, ownership) = await this.StorePartsAsync(organizationId, projectId, seed.User.Id);

            var policyRead = await this.scope.ServiceProvider.GetRequiredService<IOrganizationPolicyService>()
                .ReadByIdAsync(seed.Organization.Policy, new QueryParameter(), CancellationToken.None);

            var organizationPolicy = policyRead.Value[0];

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.validator.ValidateAsync(organizationMember, CancellationToken.None, organizationId)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(organizationPolicy, CancellationToken.None, organizationId)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(projectMember, CancellationToken.None, projectId)).IsError, Is.False);
                Assert.That((await this.validator.ValidateAsync(ownership, CancellationToken.None, projectId)).IsError, Is.False);
            }

            AssertContainerNotFound(await this.validator.ValidateAsync(organizationMember, CancellationToken.None, otherSeed.Organization.Id));
            AssertContainerNotFound(await this.validator.ValidateAsync(organizationPolicy, CancellationToken.None, otherSeed.Organization.Id));
            AssertContainerNotFound(await this.validator.ValidateAsync(projectMember, CancellationToken.None, otherSeed.Project.Id));
            AssertContainerNotFound(await this.validator.ValidateAsync(ownership, CancellationToken.None, otherSeed.Project.Id));
        }

        private static void AssertContainerNotFound(ErrorOr<Success> result)
        {
            Assert.That(result.IsError, Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Errors, Has.Count.EqualTo(1));
                Assert.That(result.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(result.FirstError.Code, Is.EqualTo(IContainmentChainValidator.ContainerNotFoundCode));
            }
        }

        private async Task<(OrganizationMember OrganizationMember, ProjectMember ProjectMember, Ownership Ownership)> StorePartsAsync(Guid organizationId, Guid projectId,
            Guid userId)
        {
            var organizationMember = PostgreSqlTestHost.BuildOrganizationMember(organizationId, userId);
            var projectMember = PostgreSqlTestHost.BuildProjectMember(projectId, userId, []);
            var ownership = PostgreSqlTestHost.BuildOwnership(projectId, userId);

            await using var transactionScope = await this.scope.ServiceProvider.GetRequiredService<IDatabaseHandler>().BeginTransactionAsync(TransactionMode.ReadWrite,
                CancellationToken.None);

            await PostgreSqlTestHost.StoreAsync<IOrganizationMember>(this.scope.ServiceProvider, transactionScope.Transaction, organizationMember);
            await PostgreSqlTestHost.StoreAsync<IProjectMember>(this.scope.ServiceProvider, transactionScope.Transaction, projectMember);
            await PostgreSqlTestHost.StoreAsync<IOwnership>(this.scope.ServiceProvider, transactionScope.Transaction, ownership);

            var commit = await transactionScope.CommitAsync(CancellationToken.None);

            Assert.That(commit.IsError, Is.False, () => $"The data store refused the parts: {commit.FirstError.Description}");

            return (organizationMember, projectMember, ownership);
        }
    }
}
