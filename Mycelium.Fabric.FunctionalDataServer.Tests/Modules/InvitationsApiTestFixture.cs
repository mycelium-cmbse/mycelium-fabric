// ------------------------------------------------------------------------------------------------
//  <copyright file="InvitationsApiTestFixture.cs" company="Starion Group S.A.">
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
    public class InvitationsApiTestFixture
    {
        private static readonly Guid InvitationId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private FakeLogger<InvitationsApi> logger;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();

            this.logger = EndpointHost.Logger<InvitationsApi>();
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new InvitationsApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(4));
                Assert.That(templates["getInvitations"], Is.EqualTo("/mycelium/invitations"));
                Assert.That(templates["revokeInvitation"], Is.EqualTo("/mycelium/invitations/{invitationId:guid}"));
                Assert.That(templates["acceptInvitation"], Is.EqualTo("/mycelium/invitations/{invitationId:guid}/accept"));
                Assert.That(templates["declineInvitation"], Is.EqualTo("/mycelium/invitations/{invitationId:guid}/decline"));
                Assert.That(app.DeclaredStatusCodes("getInvitations"), Is.EqualTo([200, 500]));
                Assert.That(app.DeclaredStatusCodes("revokeInvitation"), Is.EqualTo([204, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("acceptInvitation"), Is.EqualTo([200, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("declineInvitation"), Is.EqualTo([200, 404, 409, 500]));
            }
        }

        [Test]
        public async Task VerifyGetInvitations()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/invitations");

            invocation.AssertNotYetImplemented("getInvitations");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getInvitations");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/invitations");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyRevokeInvitation()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/invitations/{InvitationId}");

            invocation.AssertNotYetImplemented("revokeInvitation");

            EndpointInvocation.VerifyInformationLogged(this.logger, "revokeInvitation", InvitationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, "/mycelium/invitations/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyAcceptInvitation()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/invitations/{InvitationId}/accept");

            invocation.AssertNotYetImplemented("acceptInvitation");

            EndpointInvocation.VerifyInformationLogged(this.logger, "acceptInvitation", InvitationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/invitations/not-a-uuid/accept");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeclineInvitation()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/invitations/{InvitationId}/decline");

            invocation.AssertNotYetImplemented("declineInvitation");

            EndpointInvocation.VerifyInformationLogged(this.logger, "declineInvitation", InvitationId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/invitations/not-a-uuid/decline");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }
    }
}
