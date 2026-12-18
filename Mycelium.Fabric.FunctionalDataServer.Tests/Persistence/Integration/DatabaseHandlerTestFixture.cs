// ------------------------------------------------------------------------------------------------
//  <copyright file="DatabaseHandlerTestFixture.cs" company="Starion Group S.A.">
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

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    [Category("Integration")]
    public class DatabaseHandlerTestFixture
    {
        private ServiceProvider serviceProvider;

        private AsyncServiceScope scope;

        private IDatabaseHandler databaseHandler;

        [SetUp]
        public void SetUp()
        {
            this.serviceProvider = PostgreSqlTestHost.CreateServiceProvider();
            this.scope = this.serviceProvider.CreateAsyncScope();
            this.databaseHandler = this.scope.ServiceProvider.GetRequiredService<IDatabaseHandler>();
        }

        [TearDown]
        public async Task TearDown()
        {
            await this.scope.DisposeAsync();
            await this.serviceProvider.DisposeAsync();
        }

        [Test]
        public async Task BeginTransactionAsync_WithCommitAndRollback_StoresOnlyTheCommittedWrites()
        {
            var committedUser = PostgreSqlTestHost.BuildUser();
            var rolledBackUser = PostgreSqlTestHost.BuildUser();

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None))
            {
                // A user who creates itself is stored before the row it references.
                await transactionScope.Transaction.DeferConstraintsAsync(CancellationToken.None);
                await PostgreSqlTestHost.StoreAsync<IUser>(this.scope.ServiceProvider, transactionScope.Transaction, committedUser);

                var commit = await transactionScope.CommitAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(transactionScope.Mode, Is.EqualTo(TransactionMode.ReadWrite));
                    Assert.That(commit.IsError, Is.False);
                }
            }

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None))
            {
                await transactionScope.Transaction.DeferConstraintsAsync(CancellationToken.None);
                await PostgreSqlTestHost.StoreAsync<IUser>(this.scope.ServiceProvider, transactionScope.Transaction, rolledBackUser);
                await transactionScope.RollbackAsync(CancellationToken.None);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(committedUser.Id), Is.EqualTo(1));
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(rolledBackUser.Id), Is.Zero);
            }
        }

        [Test]
        public async Task BeginTransactionAsync_WhileAScopeIsOpen_ThrowsInvalidOperationException()
        {
            await using (await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None))
            {
                Assert.That(() => this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None), Throws.InvalidOperationException);
            }

            // Disposing the scope releases the handler for the next transaction.
            await using var nextScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None);

            Assert.That(nextScope.Mode, Is.EqualTo(TransactionMode.ReadWrite));
        }

        [Test]
        public async Task BeginTransactionAsync_WithReadOnlyMode_RefusesEveryWrite()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var user = PostgreSqlTestHost.BuildUser(seed.User.Id);

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None))
            {
                var result = await this.scope.ServiceProvider.GetRequiredService<IDao<IUser>>().CreateAsync(transactionScope.Transaction, user, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(transactionScope.Mode, Is.EqualTo(TransactionMode.ReadOnly));
                    Assert.That(result.IsError, Is.True);
                    Assert.That(result.FirstError.Code, Is.EqualTo(DataStoreErrors.ReadOnlyViolatedCode));
                }

                await transactionScope.RollbackAsync(CancellationToken.None);
            }

            Assert.That(await PostgreSqlTestHost.CountThingsAsync(user.Id), Is.Zero);
        }

        [Test]
        public async Task DeferConstraintsAsync_WithProjectAndPolicyNamingEachOther_Commits()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var (project, policy) = PostgreSqlTestHost.BuildProject(seed.Organization.Id, seed.User.Id);
            var projectDao = this.scope.ServiceProvider.GetRequiredService<IDao<IFunctionalProject>>();
            var policyDao = this.scope.ServiceProvider.GetRequiredService<IDao<IFunctionalProjectPolicy>>();

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None))
            {
                await transactionScope.Transaction.DeferConstraintsAsync(CancellationToken.None);

                // The policy is stored first, so that its reference to the project is checked only at commit.
                var policyResult = await policyDao.CreateAsync(transactionScope.Transaction, policy, CancellationToken.None);
                var projectResult = await projectDao.CreateAsync(transactionScope.Transaction, project, CancellationToken.None);
                var commit = await transactionScope.CommitAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(policyResult.IsError, Is.False);
                    Assert.That(projectResult.IsError, Is.False);
                    Assert.That(commit.IsError, Is.False);
                }
            }

            await using var readScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None);

            var storedProject = await projectDao.ReadByIdAsync(readScope.Transaction, project.Id, CancellationToken.None);
            var storedPolicy = await policyDao.ReadByIdAsync(readScope.Transaction, policy.Id, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(storedProject.Policy, Is.EqualTo(policy.Id));
                Assert.That(storedPolicy.OwningProject, Is.EqualTo(project.Id));
            }
        }

        [Test]
        public async Task CommitAsync_WithStoredOrganizationName_ReturnsUniqueViolated()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var (organization, policy) = PostgreSqlTestHost.BuildOrganization(seed.User.Id);

            organization.Name = seed.Organization.Name;

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None))
            {
                await transactionScope.Transaction.DeferConstraintsAsync(CancellationToken.None);
                await PostgreSqlTestHost.StoreAsync<IOrganization>(this.scope.ServiceProvider, transactionScope.Transaction, organization);
                await PostgreSqlTestHost.StoreAsync<IOrganizationPolicy>(this.scope.ServiceProvider, transactionScope.Transaction, policy);

                var commit = await transactionScope.CommitAsync(CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(commit.IsError, Is.True);
                    Assert.That(commit.FirstError.Code, Is.EqualTo(DataStoreErrors.UniqueViolatedCode));
                }
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(organization.Id), Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(policy.Id), Is.Zero);
            }
        }

        [Test]
        public async Task DeleteAsync_WithReferencedObject_ReturnsReferenceViolated()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None))
            {
                // The organization, the project and their policies still name the user as their creator.
                var result = await this.scope.ServiceProvider.GetRequiredService<IDao<IUser>>().DeleteAsync(transactionScope.Transaction, seed.User.Id,
                    CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(result.IsError, Is.True);
                    Assert.That(result.FirstError.Code, Is.EqualTo(DataStoreErrors.ReferenceViolatedCode));
                }

                await transactionScope.RollbackAsync(CancellationToken.None);
            }

            Assert.That(await PostgreSqlTestHost.CountThingsAsync(seed.User.Id), Is.EqualTo(1));
        }
    }
}
