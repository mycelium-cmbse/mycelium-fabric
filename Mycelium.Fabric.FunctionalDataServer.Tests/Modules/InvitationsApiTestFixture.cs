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
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    public class InvitationsApiTestFixture
    {
        private static readonly Guid InvitationId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly IReadOnlyList<IThing> Things = [new OrganizationInvitation { Id = InvitationId }];

        private static readonly ErrorOr<IReadOnlyList<IThing>> ReturnedThings = ErrorOrFactory.From(Things);

        private FakeLogger<InvitationsApi> logger;

        private Mock<IInvitationsOperations> operations;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();
            EndpointHost.ResetMocks();

            this.logger = EndpointHost.Logger<InvitationsApi>();
            this.operations = EndpointHost.Operations<IInvitationsOperations>();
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
            this.operations.Setup(operations => operations.GetInvitationsAsync(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/invitations?includeReferenced=true&includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getInvitations");
            this.operations.Verify(operations => operations.GetInvitationsAsync(true, true, It.IsAny<CancellationToken>()), Times.Once);

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/invitations", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyRevokeInvitation()
        {
            this.operations.Setup(operations => operations.RevokeInvitationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/invitations/{InvitationId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "revokeInvitation", InvitationId);
            this.operations.Verify(operations => operations.RevokeInvitationAsync(InvitationId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, "/mycelium/invitations/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAcceptInvitation()
        {
            this.operations.Setup(operations => operations.AcceptInvitationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/invitations/{InvitationId}/accept");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "acceptInvitation", InvitationId);
            this.operations.Verify(operations => operations.AcceptInvitationAsync(InvitationId, It.IsAny<CancellationToken>()), Times.Once);

            // A conflict the operation reports is answered 409.
            this.logger.Collector.Clear();

            this.operations.Setup(operations => operations.AcceptInvitationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Conflict("invitation.answered", "the invitation is already answered"));

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/invitations/{InvitationId}/accept");

            invocation.AssertError(StatusCodes.Status409Conflict, "acceptInvitation: the invitation is already answered");
            EndpointInvocation.VerifyFailureLogged(this.logger, "acceptInvitation", LogLevel.Warning, "invitation.answered");
            this.operations.Verify(operations => operations.AcceptInvitationAsync(InvitationId, It.IsAny<CancellationToken>()), Times.Exactly(2));

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/invitations/not-a-uuid/accept",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeclineInvitation()
        {
            this.operations.Setup(operations => operations.DeclineInvitationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/invitations/{InvitationId}/decline");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "declineInvitation", InvitationId);
            this.operations.Verify(operations => operations.DeclineInvitationAsync(InvitationId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/invitations/not-a-uuid/decline",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }
    }
}
