// ------------------------------------------------------------------------------------------------
//  <copyright file="OrganizationRoutesTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence.Integration
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.AspNetCore.TestHost;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;

    using Npgsql;

    using NUnit.Framework;

    // Serves the organization routes from the application host, over the data store of the PostgreSqlTestHost.
    [TestFixture]
    [Category("Integration")]
    public class OrganizationRoutesTestFixture
    {
        private const string OrganizationsPath = "/mycelium/organizations";

        private FunctionalDataApplicationFactory applicationFactory;

        private WebApplicationFactory<ApiBase> factory;

        private ServiceProvider serviceProvider;

        private (User User, Organization Organization, FunctionalProject Project) seed;

        private OrganizationMember organizationMember;

        [OneTimeSetUp]
        public void StartHost()
        {
            this.applicationFactory = new FunctionalDataApplicationFactory();

            // The instance is registered, so that the host does not dispose the data source the PostgreSqlTestHost owns.
            this.factory = this.applicationFactory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<NpgsqlDataSource>();
                services.AddSingleton(PostgreSqlTestHost.DataSource);
            }));

            this.serviceProvider = PostgreSqlTestHost.CreateServiceProvider();
        }

        [OneTimeTearDown]
        public async Task StopHostAsync()
        {
            await this.factory.DisposeAsync();
            await this.applicationFactory.DisposeAsync();
            await this.serviceProvider.DisposeAsync();
        }

        [SetUp]
        public async Task SetUpAsync()
        {
            this.seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            this.organizationMember = PostgreSqlTestHost.BuildOrganizationMember(this.seed.Organization.Id, this.seed.User.Id);

            await using var scope = this.serviceProvider.CreateAsyncScope();
            await using var transactionScope = await scope.ServiceProvider.GetRequiredService<IDatabaseHandler>().BeginTransactionAsync(TransactionMode.ReadWrite,
                CancellationToken.None);

            // The validator of an organization requires an involved user, which the organization reads back from its stored members.
            await PostgreSqlTestHost.StoreAsync<IOrganizationMember>(scope.ServiceProvider, transactionScope.Transaction, this.organizationMember);

            var commit = await transactionScope.CommitAsync(CancellationToken.None);

            Assert.That(commit.IsError, Is.False, () => $"The data store refused the organization member: {commit.FirstError.Description}");
        }

        [Test]
        public async Task VerifyGetOrganizations()
        {
            using var client = CreateClient(this.factory);

            var invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Get, OrganizationsPath);

            Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status200OK));

            var ids = Ids(invocation);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ids, Does.Contain(this.seed.Organization.Id));
                Assert.That(ids, Does.Not.Contain(this.seed.Organization.Policy));
                Assert.That(ids, Does.Not.Contain(this.seed.Project.Id));
            }

            // Composition brings in the policy, the projects and the policies of the projects.
            invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Get, $"{OrganizationsPath}?includeComposed=true");

            Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status200OK));

            Assert.That(Ids(invocation), Is.SupersetOf([this.seed.Organization.Id, this.seed.Organization.Policy, this.seed.Project.Id, this.seed.Project.Policy]));
        }

        [Test]
        public async Task VerifyGetOrganization()
        {
            using var client = CreateClient(this.factory);

            var invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Get, this.OrganizationPath());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status200OK));
                Assert.That(Ids(invocation), Is.EqualTo([this.seed.Organization.Id]));
            }

            // The requested organization comes first, followed by its parts.
            invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Get, $"{this.OrganizationPath()}?includeComposed=true");

            var ids = Ids(invocation);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status200OK));
                Assert.That(ids[0], Is.EqualTo(this.seed.Organization.Id));
                Assert.That(ids, Is.EquivalentTo([this.seed.Organization.Id, this.seed.Organization.Policy, this.organizationMember.Id, this.seed.Project.Id,
                    this.seed.Project.Policy]));
            }

            invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Get, $"{OrganizationsPath}/{Guid.NewGuid()}");

            invocation.AssertError(StatusCodes.Status404NotFound, "getOrganization: ");
        }

        [Test]
        public async Task VerifyDeleteOrganization()
        {
            using var client = CreateClient(this.factory);

            var invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Delete, this.OrganizationPath());

            invocation.AssertNoContent();

            Assert.That(await PostgreSqlTestHost.CountThingsAsync(this.seed.Organization.Id), Is.Zero);

            invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Get, this.OrganizationPath());

            invocation.AssertError(StatusCodes.Status404NotFound, "getOrganization: ");

            invocation = await EndpointInvocation.SendAsync(client, HttpMethod.Delete, this.OrganizationPath());

            invocation.AssertError(StatusCodes.Status404NotFound, "deleteOrganization: ");
        }

        [Test]
        public async Task VerifyCreateOrganization()
        {
            var (organization, policy) = PostgreSqlTestHost.BuildOrganization(this.seed.User.Id);
            var member = PostgreSqlTestHost.BuildOrganizationMember(organization.Id, this.seed.User.Id);

            organization.InvolvedUser = [member.Id];

            var body = EndpointInvocation.Serialized([organization, policy, member]);

            // No acting user is recorded in production yet, so the creation is refused and nothing is written.
            using (var client = CreateClient(this.factory))
            {
                var refused = await EndpointInvocation.SendAsync(client, HttpMethod.Post, OrganizationsPath, body: body);

                refused.AssertError(StatusCodes.Status401Unauthorized, "createOrganization: ");
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(organization.Id), Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(policy.Id), Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(member.Id), Is.Zero);
            }

            await using var actingFactory = this.CreateActingUserFactory();
            using var actingClient = CreateClient(actingFactory);

            var invocation = await EndpointInvocation.SendAsync(actingClient, HttpMethod.Post, OrganizationsPath, body: body);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status201Created));
                Assert.That(Ids(invocation), Is.SupersetOf([organization.Id, policy.Id, member.Id]));
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(organization.Id), Is.EqualTo(1));
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(policy.Id), Is.EqualTo(1));
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(member.Id), Is.EqualTo(1));
            }
        }

        [Test]
        public async Task VerifyUpdateOrganization()
        {
            const string patch = """{"name":"renamed"}""";

            // No acting user is recorded in production yet, so the update is refused and the stored name is kept.
            using (var client = CreateClient(this.factory))
            {
                var refused = await EndpointInvocation.SendAsync(client, HttpMethod.Patch, this.OrganizationPath(), body: patch);

                refused.AssertError(StatusCodes.Status401Unauthorized, "updateOrganization: ");

                var stored = await EndpointInvocation.SendAsync(client, HttpMethod.Get, this.OrganizationPath());

                Assert.That(Name(stored), Is.EqualTo(this.seed.Organization.Name));
            }

            await using var actingFactory = this.CreateActingUserFactory();
            using var actingClient = CreateClient(actingFactory);

            var invocation = await EndpointInvocation.SendAsync(actingClient, HttpMethod.Patch, this.OrganizationPath(), body: patch);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status200OK));
                Assert.That(Ids(invocation), Is.EqualTo([this.seed.Organization.Id]));
                Assert.That(Name(invocation), Is.EqualTo("renamed"));
            }

            invocation = await EndpointInvocation.SendAsync(actingClient, HttpMethod.Get, this.OrganizationPath());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Name(invocation), Is.EqualTo("renamed"));
                Assert.That(invocation.Payload()[0].GetProperty("description").GetString(), Is.EqualTo(this.seed.Organization.Description));
            }

            invocation = await EndpointInvocation.SendAsync(actingClient, HttpMethod.Patch, $"{OrganizationsPath}/{Guid.NewGuid()}", body: patch);

            invocation.AssertError(StatusCodes.Status404NotFound, "updateOrganization: ");
        }

        private static HttpClient CreateClient(WebApplicationFactory<ApiBase> webApplicationFactory)
        {
            var client = webApplicationFactory.CreateClient();

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FunctionalDataApplicationFactory.IssueToken(DateTime.UtcNow.AddHours(1)));

            return client;
        }

        private static List<Guid> Ids(EndpointInvocation invocation)
        {
            return [.. invocation.Payload().EnumerateArray().Select(thing => thing.GetProperty("@id").GetGuid())];
        }

        private static string Name(EndpointInvocation invocation)
        {
            return invocation.Payload()[0].GetProperty("name").GetString();
        }

        private WebApplicationFactory<ApiBase> CreateActingUserFactory()
        {
            var actingUserId = this.seed.User.Id;
            var managedValueProvider = new Mock<IManagedValueProvider>();

            managedValueProvider.Setup(provider => provider.TryQueryActingUserId(out actingUserId)).Returns(true);

            // A test double records the stored user as the acting user, which production does not do yet.
            return this.factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IManagedValueProvider>();
                services.AddSingleton(managedValueProvider.Object);
            }));
        }

        private string OrganizationPath()
        {
            return $"{OrganizationsPath}/{this.seed.Organization.Id}";
        }
    }
}
