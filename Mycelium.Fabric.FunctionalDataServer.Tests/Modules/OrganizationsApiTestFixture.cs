// ------------------------------------------------------------------------------------------------
//  <copyright file="OrganizationsApiTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
    using System;
    using System.Net.Http;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [TestFixture]
    public class OrganizationsApiTestFixture
    {
        private static readonly Guid MemberId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private FakeLogger<OrganizationsApi> logger;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();

            this.logger = EndpointHost.Logger<OrganizationsApi>();
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new OrganizationsApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(13));
                Assert.That(templates["getOrganizations"], Is.EqualTo("/mycelium/organizations"));
                Assert.That(templates["createOrganization"], Is.EqualTo("/mycelium/organizations"));
                Assert.That(templates["getOrganization"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}"));
                Assert.That(templates["deleteOrganization"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}"));
                Assert.That(templates["updateOrganization"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}"));
                Assert.That(templates["getOrganizationInvitations"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/invitations"));
                Assert.That(templates["createOrganizationInvitation"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/invitations"));
                Assert.That(templates["getOrganizationMembers"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/members"));
                Assert.That(templates["addOrganizationMember"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/members"));
                Assert.That(templates["removeOrganizationMember"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/members/{memberId:guid}"));
                Assert.That(templates["updateOrganizationMember"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/members/{memberId:guid}"));
                Assert.That(templates["getOrganizationPolicy"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/policy"));
                Assert.That(templates["updateOrganizationPolicy"], Is.EqualTo("/mycelium/organizations/{organizationId:guid}/policy"));
                Assert.That(app.DeclaredStatusCodes("getOrganizations"), Is.EqualTo([200, 500]));
                Assert.That(app.DeclaredStatusCodes("createOrganization"), Is.EqualTo([201, 500]));
                Assert.That(app.DeclaredStatusCodes("getOrganization"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("deleteOrganization"), Is.EqualTo([204, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("updateOrganization"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("getOrganizationInvitations"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("createOrganizationInvitation"), Is.EqualTo([201, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("getOrganizationMembers"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("addOrganizationMember"), Is.EqualTo([201, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("removeOrganizationMember"), Is.EqualTo([204, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("updateOrganizationMember"), Is.EqualTo([200, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("getOrganizationPolicy"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("updateOrganizationPolicy"), Is.EqualTo([200, 404, 500]));
            }
        }

        [Test]
        public async Task VerifyGetOrganizations()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/organizations");

            invocation.AssertNotYetImplemented("getOrganizations");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizations");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/organizations");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyCreateOrganization()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/organizations");

            invocation.AssertNotYetImplemented("createOrganization");

            EndpointInvocation.VerifyInformationLogged(this.logger, "createOrganization");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/organizations");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetOrganization()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}");

            invocation.AssertNotYetImplemented("getOrganization");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganization", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/organizations/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeleteOrganization()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/organizations/{OrganizationId}");

            invocation.AssertNotYetImplemented("deleteOrganization");

            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteOrganization", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, "/mycelium/organizations/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateOrganization()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}");

            invocation.AssertNotYetImplemented("updateOrganization");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateOrganization", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, "/mycelium/organizations/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetOrganizationInvitations()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}/invitations");

            invocation.AssertNotYetImplemented("getOrganizationInvitations");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizationInvitations", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/organizations/not-a-uuid/invitations");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyCreateOrganizationInvitation()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/organizations/{OrganizationId}/invitations");

            invocation.AssertNotYetImplemented("createOrganizationInvitation");

            EndpointInvocation.VerifyInformationLogged(this.logger, "createOrganizationInvitation", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/organizations/not-a-uuid/invitations");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetOrganizationMembers()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}/members");

            invocation.AssertNotYetImplemented("getOrganizationMembers");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizationMembers", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/organizations/not-a-uuid/members");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyAddOrganizationMember()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/organizations/{OrganizationId}/members");

            invocation.AssertNotYetImplemented("addOrganizationMember");

            EndpointInvocation.VerifyInformationLogged(this.logger, "addOrganizationMember", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/organizations/not-a-uuid/members");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyRemoveOrganizationMember()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/organizations/{OrganizationId}/members/{MemberId}");

            invocation.AssertNotYetImplemented("removeOrganizationMember");

            EndpointInvocation.VerifyInformationLogged(this.logger, "removeOrganizationMember", OrganizationId, MemberId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/organizations/{OrganizationId}/members/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateOrganizationMember()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/members/{MemberId}");

            invocation.AssertNotYetImplemented("updateOrganizationMember");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateOrganizationMember", OrganizationId, MemberId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/members/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetOrganizationPolicy()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}/policy");

            invocation.AssertNotYetImplemented("getOrganizationPolicy");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizationPolicy", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/organizations/not-a-uuid/policy");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateOrganizationPolicy()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/policy");

            invocation.AssertNotYetImplemented("updateOrganizationPolicy");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateOrganizationPolicy", OrganizationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, "/mycelium/organizations/not-a-uuid/policy");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }
    }
}
