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
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    public class OrganizationsApiTestFixture
    {
        private const string PatchBody = """{"name":"renamed"}""";

        private static readonly Guid InvitationId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid MemberId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid PolicyId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        private static readonly IReadOnlyList<IThing> Things = [new Organization { Id = OrganizationId, Name = "organization" }];

        private static readonly ErrorOr<IReadOnlyList<IThing>> ReturnedThings = ErrorOrFactory.From(Things);

        private FakeLogger<OrganizationsApi> logger;

        private Mock<IOrganizationsOperations> operations;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();
            EndpointHost.ResetMocks();

            this.logger = EndpointHost.Logger<OrganizationsApi>();
            this.operations = EndpointHost.Operations<IOrganizationsOperations>();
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
            this.operations.Setup(operations => operations.GetOrganizationsAsync(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/organizations?includeReferenced=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizations");
            this.operations.Verify(operations => operations.GetOrganizationsAsync(true, false, It.IsAny<CancellationToken>()), Times.Once);

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/organizations", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateOrganization()
        {
            this.operations.Setup(operations => operations.CreateOrganizationAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var body = $"[{EndpointInvocation.ThingJson("Organization", OrganizationId)},{EndpointInvocation.ThingJson("OrganizationPolicy", PolicyId)}]";

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/organizations", body: body);

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "createOrganization");

            this.operations.Verify(operations => operations.CreateOrganizationAsync(
                It.Is<IReadOnlyList<IThing>>(things => things.Count == 2 && things[0] is Organization && things[0].Id == OrganizationId && things[1] is OrganizationPolicy),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/organizations", "createOrganization");

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/organizations", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetOrganization()
        {
            this.operations.Setup(operations => operations.GetOrganizationAsync(OrganizationId, true, true, It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get,
                $"/mycelium/organizations/{OrganizationId}?includeReferenced=true&includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganization", OrganizationId);
            this.operations.Verify(operations => operations.GetOrganizationAsync(OrganizationId, true, true, It.IsAny<CancellationToken>()), Times.Once);

            // An error of the operation is answered with the status of its type.
            this.logger.Collector.Clear();

            this.operations.Setup(operations => operations.GetOrganizationAsync(OrganizationId, false, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("organization.notFound", "the organization does not exist"));

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}");

            invocation.AssertError(StatusCodes.Status404NotFound, "getOrganization: the organization does not exist");
            EndpointInvocation.VerifyFailureLogged(this.logger, "getOrganization", LogLevel.Warning, "organization.notFound");
            this.operations.Verify(operations => operations.GetOrganizationAsync(OrganizationId, false, false, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/organizations/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteOrganization()
        {
            this.operations.Setup(operations => operations.DeleteOrganizationAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/organizations/{OrganizationId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteOrganization", OrganizationId);
            this.operations.Verify(operations => operations.DeleteOrganizationAsync(OrganizationId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, "/mycelium/organizations/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateOrganization()
        {
            this.operations.Setup(operations => operations.UpdateOrganizationAsync(It.IsAny<Guid>(), It.IsAny<ThingPatch<Organization>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}", body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateOrganization", OrganizationId);

            this.operations.Verify(operations => operations.UpdateOrganizationAsync(OrganizationId,
                It.Is<ThingPatch<Organization>>(patch => patch.Members.Count == 1 && (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}", "updateOrganization");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, "/mycelium/organizations/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetOrganizationInvitations()
        {
            this.operations.Setup(operations => operations.GetOrganizationInvitationsAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}/invitations?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizationInvitations", OrganizationId);
            this.operations.Verify(operations => operations.GetOrganizationInvitationsAsync(OrganizationId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/organizations/not-a-uuid/invitations",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateOrganizationInvitation()
        {
            this.operations.Setup(operations => operations.CreateOrganizationInvitationAsync(It.IsAny<Guid>(), It.IsAny<OrganizationInvitation>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/organizations/{OrganizationId}/invitations",
                body: EndpointInvocation.ThingJson("OrganizationInvitation", InvitationId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "createOrganizationInvitation", OrganizationId);

            this.operations.Verify(operations => operations.CreateOrganizationInvitationAsync(OrganizationId,
                It.Is<OrganizationInvitation>(invitation => invitation.Id == InvitationId), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/organizations/{OrganizationId}/invitations",
                "createOrganizationInvitation");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/organizations/not-a-uuid/invitations",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetOrganizationMembers()
        {
            this.operations.Setup(operations => operations.GetOrganizationMembersAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}/members?includeReferenced=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizationMembers", OrganizationId);
            this.operations.Verify(operations => operations.GetOrganizationMembersAsync(OrganizationId, true, false, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/organizations/not-a-uuid/members",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddOrganizationMember()
        {
            this.operations.Setup(operations => operations.AddOrganizationMemberAsync(It.IsAny<Guid>(), It.IsAny<OrganizationMember>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/organizations/{OrganizationId}/members",
                body: EndpointInvocation.ThingJson("OrganizationMember", MemberId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "addOrganizationMember", OrganizationId);

            this.operations.Verify(operations => operations.AddOrganizationMemberAsync(OrganizationId, It.Is<OrganizationMember>(member => member.Id == MemberId),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/organizations/{OrganizationId}/members",
                "addOrganizationMember");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/organizations/not-a-uuid/members",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyRemoveOrganizationMember()
        {
            this.operations.Setup(operations => operations.RemoveOrganizationMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/organizations/{OrganizationId}/members/{MemberId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "removeOrganizationMember", OrganizationId, MemberId);
            this.operations.Verify(operations => operations.RemoveOrganizationMemberAsync(OrganizationId, MemberId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, $"/mycelium/organizations/{OrganizationId}/members/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateOrganizationMember()
        {
            this.operations.Setup(operations => operations.UpdateOrganizationMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ThingPatch<OrganizationMember>>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/members/{MemberId}",
                body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateOrganizationMember", OrganizationId, MemberId);

            this.operations.Verify(operations => operations.UpdateOrganizationMemberAsync(OrganizationId, MemberId,
                It.Is<ThingPatch<OrganizationMember>>(patch => (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/members/{MemberId}",
                "updateOrganizationMember");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/members/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetOrganizationPolicy()
        {
            this.operations.Setup(operations => operations.GetOrganizationPolicyAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/organizations/{OrganizationId}/policy?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getOrganizationPolicy", OrganizationId);
            this.operations.Verify(operations => operations.GetOrganizationPolicyAsync(OrganizationId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/organizations/not-a-uuid/policy",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateOrganizationPolicy()
        {
            this.operations.Setup(operations => operations.UpdateOrganizationPolicyAsync(It.IsAny<Guid>(), It.IsAny<ThingPatch<OrganizationPolicy>>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/policy", body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateOrganizationPolicy", OrganizationId);

            this.operations.Verify(operations => operations.UpdateOrganizationPolicyAsync(OrganizationId,
                It.Is<ThingPatch<OrganizationPolicy>>(patch => (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/organizations/{OrganizationId}/policy",
                "updateOrganizationPolicy");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, "/mycelium/organizations/not-a-uuid/policy",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }
    }
}
