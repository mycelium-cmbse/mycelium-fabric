// ------------------------------------------------------------------------------------------------
//  <copyright file="PostgreSqlTestHost.cs" company="Starion Group S.A.">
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

    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.AspNetCore.TestHost;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.Fabric.Testing;
    using Mycelium.SDK.DTO;

    using Npgsql;

    using NUnit.Framework;

    [SetUpFixture]
    public class PostgreSqlTestHost
    {
        private PostgreSqlContainerHost containerHost;

        public static NpgsqlDataSource DataSource { get; private set; }

        [OneTimeSetUp]
        public async Task StartAsync()
        {
            this.containerHost = new PostgreSqlContainerHost();

            await this.containerHost.StartAsync(CancellationToken.None);

            DataSource = NpgsqlDataSource.Create(this.containerHost.ConnectionString);

            var configuration = new ConfigurationBuilder().AddInMemoryCollection([]).Build();

            await new FunctionalDataInitializer(DataSource, configuration, new FakeLogger<FunctionalDataInitializer>()).InitializeAsync(CancellationToken.None);
        }

        [OneTimeTearDown]
        public async Task StopAsync()
        {
            if (DataSource != null)
            {
                await DataSource.DisposeAsync();
            }

            if (this.containerHost != null)
            {
                await this.containerHost.DisposeAsync();
            }
        }

        public static ServiceProvider CreateServiceProvider()
        {
            var services = new ServiceCollection();

            services.AddSingleton(DataSource);
            services.AddLogging();
            services.AddFunctionalDataAccess();
            services.AddFunctionalDataServices();

            return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        }

        // The application host serving the data store of this host. The instance is registered, so that the application does not dispose the data source.
        public static WebApplicationFactory<ApiBase> ServeDataStore(FunctionalDataApplicationFactory applicationFactory)
        {
            return applicationFactory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<NpgsqlDataSource>();
                services.AddSingleton(DataSource);
            }));
        }

        public static async Task<T> ReadValueAsync<T>(string sql, params NpgsqlParameter[] parameters)
        {
            await using var command = DataSource.CreateCommand(sql);

            command.Parameters.AddRange(parameters);

            await using var reader = await command.ExecuteReaderAsync();

            return await reader.ReadAsync() ? reader.GetFieldValue<T>(0) : default;
        }

        public static Task<long> CountThingsAsync(Guid id)
        {
            return ReadValueAsync<long>("SELECT count(*) FROM fabric.thing WHERE id = @id", new NpgsqlParameter("id", id));
        }

        public static User BuildUser(Guid? creatorId = null)
        {
            var id = Guid.NewGuid();

            return new User
            {
                Id = id,
                CreatedBy = creatorId ?? id,
                UpdatedBy = creatorId ?? id,
                UserName = $"user-{id}",
                Email = $"{id}@example.test",
                ExternalIdentifier = $"external-{id}"
            };
        }

        public static (Organization Organization, OrganizationPolicy Policy) BuildOrganization(Guid userId)
        {
            var organization = new Organization
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Name = $"organization-{Guid.NewGuid()}",
                Description = "the organization"
            };

            var policy = new OrganizationPolicy
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                OwningOrganization = organization.Id
            };

            organization.Policy = policy.Id;

            return (organization, policy);
        }

        public static OrganizationMember BuildOrganizationMember(Guid organizationId, Guid userId)
        {
            return new OrganizationMember
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                OwningOrganization = organizationId,
                User = userId
            };
        }

        public static (FunctionalProject Project, FunctionalProjectPolicy Policy) BuildProject(Guid organizationId, Guid userId)
        {
            var project = new FunctionalProject
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Name = $"project-{Guid.NewGuid()}",
                Description = "the project",
                OwningOrganization = organizationId
            };

            var policy = new FunctionalProjectPolicy
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                OwningProject = project.Id
            };

            project.Policy = policy.Id;

            return (project, policy);
        }

        public static Ownership BuildOwnership(Guid projectId, Guid userId)
        {
            return new Ownership
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Name = $"ownership-{Guid.NewGuid()}",
                ShortName = "own",
                Description = "the ownership",
                OwningProject = projectId
            };
        }

        public static ProjectMember BuildProjectMember(Guid projectId, Guid userId, Guid[] owns)
        {
            return new ProjectMember
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                OwningProject = projectId,
                User = userId,
                Owns = [.. owns]
            };
        }

        public static async Task<TDto> StoreAsync<TDto>(IServiceProvider serviceProvider, IDataStoreTransaction transaction, TDto dto) where TDto : class, IThing
        {
            var result = await serviceProvider.GetRequiredService<IDao<TDto>>().CreateAsync(transaction, dto, CancellationToken.None);

            Assert.That(result.IsError, Is.False, () => $"The data store refused {dto.GetType().Name} {dto.Id}: {result.FirstError.Description}");

            return result.Value;
        }

        public static async Task<(User User, Organization Organization, FunctionalProject Project)> SeedProjectAsync(IServiceProvider serviceProvider)
        {
            var user = BuildUser();
            var (organization, organizationPolicy) = BuildOrganization(user.Id);
            var (project, projectPolicy) = BuildProject(organization.Id, user.Id);

            await using var scope = serviceProvider.CreateAsyncScope();
            await using var transactionScope = await scope.ServiceProvider.GetRequiredService<IDatabaseHandler>().BeginTransactionAsync(TransactionMode.ReadWrite,
                CancellationToken.None);

            // The user references itself, and the organization and the project reference their policies, which reference them back.
            await transactionScope.Transaction.DeferConstraintsAsync(CancellationToken.None);

            await StoreAsync<IUser>(scope.ServiceProvider, transactionScope.Transaction, user);
            await StoreAsync<IOrganization>(scope.ServiceProvider, transactionScope.Transaction, organization);
            await StoreAsync<IOrganizationPolicy>(scope.ServiceProvider, transactionScope.Transaction, organizationPolicy);
            await StoreAsync<IFunctionalProject>(scope.ServiceProvider, transactionScope.Transaction, project);
            await StoreAsync<IFunctionalProjectPolicy>(scope.ServiceProvider, transactionScope.Transaction, projectPolicy);

            var commit = await transactionScope.CommitAsync(CancellationToken.None);

            Assert.That(commit.IsError, Is.False, () => $"The data store refused the seed: {commit.FirstError.Description}");

            return (user, organization, project);
        }

        public static async Task<(Review Review, Comment Comment, Reply Reply)> SeedMessagesAsync(IServiceProvider serviceProvider, Guid projectId, Guid userId)
        {
            var review = new Review
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Title = "the review",
                Description = "the review",
                OwningProject = projectId
            };

            var comment = new Comment
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Content = "the comment",
                OwningReview = review.Id
            };

            var reply = new Reply
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Content = "the reply",
                OwningComment = comment.Id
            };

            await using var scope = serviceProvider.CreateAsyncScope();
            await using var transactionScope = await scope.ServiceProvider.GetRequiredService<IDatabaseHandler>().BeginTransactionAsync(TransactionMode.ReadWrite,
                CancellationToken.None);

            await StoreAsync<IReview>(scope.ServiceProvider, transactionScope.Transaction, review);
            await StoreAsync<IComment>(scope.ServiceProvider, transactionScope.Transaction, comment);
            await StoreAsync<IReply>(scope.ServiceProvider, transactionScope.Transaction, reply);

            var commit = await transactionScope.CommitAsync(CancellationToken.None);

            Assert.That(commit.IsError, Is.False, () => $"The data store refused the messages: {commit.FirstError.Description}");

            return (review, comment, reply);
        }
    }
}
