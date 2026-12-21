// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectsApiTestFixture.cs" company="Starion Group S.A.">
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
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    public class ProjectsApiTestFixture
    {
        private const string PatchBody = """{"name":"renamed"}""";

        private static readonly Guid InvitationId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid MemberId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OtherRuleId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

        private static readonly Guid OwnershipId = Guid.Parse("55555555-5555-5555-5555-555555555555");

        private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid RuleId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        private static readonly IReadOnlyList<IThing> Things = [new FunctionalProject { Id = ProjectId }];

        private static readonly ErrorOr<IReadOnlyList<IThing>> ReturnedThings = ErrorOrFactory.From(Things);

        private FakeLogger<ProjectsApi> logger;

        private Mock<IProjectsOperations> operations;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();
            EndpointHost.ResetMocks();

            this.logger = EndpointHost.Logger<ProjectsApi>();
            this.operations = EndpointHost.Operations<IProjectsOperations>();
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new ProjectsApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(17));
                Assert.That(templates["getProjects"], Is.EqualTo("/mycelium/projects"));
                Assert.That(templates["createProject"], Is.EqualTo("/mycelium/projects"));
                Assert.That(templates["getProject"], Is.EqualTo("/mycelium/projects/{projectId:guid}"));
                Assert.That(templates["deleteProject"], Is.EqualTo("/mycelium/projects/{projectId:guid}"));
                Assert.That(templates["updateProject"], Is.EqualTo("/mycelium/projects/{projectId:guid}"));
                Assert.That(templates["getBranchProtectionRules"], Is.EqualTo("/mycelium/projects/{projectId:guid}/branch-protection-rules"));
                Assert.That(templates["replaceBranchProtectionRules"], Is.EqualTo("/mycelium/projects/{projectId:guid}/branch-protection-rules"));
                Assert.That(templates["getProjectInvitations"], Is.EqualTo("/mycelium/projects/{projectId:guid}/invitations"));
                Assert.That(templates["createProjectInvitation"], Is.EqualTo("/mycelium/projects/{projectId:guid}/invitations"));
                Assert.That(templates["getProjectMembers"], Is.EqualTo("/mycelium/projects/{projectId:guid}/members"));
                Assert.That(templates["addProjectMember"], Is.EqualTo("/mycelium/projects/{projectId:guid}/members"));
                Assert.That(templates["removeProjectMember"], Is.EqualTo("/mycelium/projects/{projectId:guid}/members/{memberId:guid}"));
                Assert.That(templates["updateProjectMember"], Is.EqualTo("/mycelium/projects/{projectId:guid}/members/{memberId:guid}"));
                Assert.That(templates["getProjectOwnerships"], Is.EqualTo("/mycelium/projects/{projectId:guid}/ownerships"));
                Assert.That(templates["createProjectOwnership"], Is.EqualTo("/mycelium/projects/{projectId:guid}/ownerships"));
                Assert.That(templates["deleteProjectOwnership"], Is.EqualTo("/mycelium/projects/{projectId:guid}/ownerships/{ownershipId:guid}"));
                Assert.That(templates["updateProjectOwnership"], Is.EqualTo("/mycelium/projects/{projectId:guid}/ownerships/{ownershipId:guid}"));
                Assert.That(app.DeclaredStatusCodes("getProjects"), Is.EqualTo([200, 500]));
                Assert.That(app.DeclaredStatusCodes("createProject"), Is.EqualTo([201, 500]));
                Assert.That(app.DeclaredStatusCodes("getProject"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("deleteProject"), Is.EqualTo([204, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("updateProject"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("getBranchProtectionRules"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("replaceBranchProtectionRules"), Is.EqualTo([200, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("getProjectInvitations"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("createProjectInvitation"), Is.EqualTo([201, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("getProjectMembers"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("addProjectMember"), Is.EqualTo([201, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("removeProjectMember"), Is.EqualTo([204, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("updateProjectMember"), Is.EqualTo([200, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("getProjectOwnerships"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("createProjectOwnership"), Is.EqualTo([201, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("deleteProjectOwnership"), Is.EqualTo([204, 404, 409, 500]));
                Assert.That(app.DeclaredStatusCodes("updateProjectOwnership"), Is.EqualTo([200, 404, 500]));
            }
        }

        [Test]
        public async Task VerifyGetProjects()
        {
            this.operations.Setup(operations => operations.GetProjectsAsync(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects?includeReferenced=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjects");
            this.operations.Verify(operations => operations.GetProjectsAsync(true, false, It.IsAny<CancellationToken>()), Times.Once);

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/projects", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateProject()
        {
            this.operations.Setup(operations => operations.CreateProjectAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/projects",
                body: $"[{EndpointInvocation.ThingJson("FunctionalProject", ProjectId)}]");

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "createProject");

            this.operations.Verify(operations => operations.CreateProjectAsync(
                It.Is<IReadOnlyList<IThing>>(things => things.Count == 1 && things[0] is FunctionalProject && things[0].Id == ProjectId), It.IsAny<CancellationToken>()),
                Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/projects", "createProject");

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/projects", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetProject()
        {
            this.operations.Setup(operations => operations.GetProjectAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getProject", ProjectId);
            this.operations.Verify(operations => operations.GetProjectAsync(ProjectId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/projects/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteProject()
        {
            this.operations.Setup(operations => operations.DeleteProjectAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteProject", ProjectId);
            this.operations.Verify(operations => operations.DeleteProjectAsync(ProjectId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, "/mycelium/projects/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateProject()
        {
            this.operations.Setup(operations => operations.UpdateProjectAsync(It.IsAny<Guid>(), It.IsAny<ThingPatch<FunctionalProject>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}", body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateProject", ProjectId);

            this.operations.Verify(operations => operations.UpdateProjectAsync(ProjectId,
                It.Is<ThingPatch<FunctionalProject>>(patch => (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}", "updateProject");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, "/mycelium/projects/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetBranchProtectionRules()
        {
            this.operations.Setup(operations => operations.GetBranchProtectionRulesAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/branch-protection-rules?includeReferenced=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getBranchProtectionRules", ProjectId);
            this.operations.Verify(operations => operations.GetBranchProtectionRulesAsync(ProjectId, true, false, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/projects/not-a-uuid/branch-protection-rules",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyReplaceBranchProtectionRules()
        {
            this.operations.Setup(operations => operations.ReplaceBranchProtectionRulesAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<BranchProtectionRule>>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var body = $"[{EndpointInvocation.ThingJson("BranchProtectionRule", RuleId)},{EndpointInvocation.ThingJson("BranchProtectionRule", OtherRuleId)}]";

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, $"/mycelium/projects/{ProjectId}/branch-protection-rules", body: body);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "replaceBranchProtectionRules", ProjectId);

            this.operations.Verify(operations => operations.ReplaceBranchProtectionRulesAsync(ProjectId,
                It.Is<IReadOnlyList<BranchProtectionRule>>(rules => rules.Count == 2 && rules[0].Id == RuleId && rules[1].Id == OtherRuleId), It.IsAny<CancellationToken>()),
                Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Put, $"/mycelium/projects/{ProjectId}/branch-protection-rules",
                "replaceBranchProtectionRules");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/projects/not-a-uuid/branch-protection-rules",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetProjectInvitations()
        {
            this.operations.Setup(operations => operations.GetProjectInvitationsAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/invitations?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjectInvitations", ProjectId);
            this.operations.Verify(operations => operations.GetProjectInvitationsAsync(ProjectId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/projects/not-a-uuid/invitations",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateProjectInvitation()
        {
            this.operations.Setup(operations => operations.CreateProjectInvitationAsync(It.IsAny<Guid>(), It.IsAny<ProjectInvitation>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/invitations",
                body: EndpointInvocation.ThingJson("ProjectInvitation", InvitationId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "createProjectInvitation", ProjectId);

            this.operations.Verify(operations => operations.CreateProjectInvitationAsync(ProjectId, It.Is<ProjectInvitation>(invitation => invitation.Id == InvitationId),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/invitations",
                "createProjectInvitation");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/projects/not-a-uuid/invitations",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetProjectMembers()
        {
            this.operations.Setup(operations => operations.GetProjectMembersAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/members?includeReferenced=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjectMembers", ProjectId);
            this.operations.Verify(operations => operations.GetProjectMembersAsync(ProjectId, true, false, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/projects/not-a-uuid/members",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddProjectMember()
        {
            this.operations.Setup(operations => operations.AddProjectMemberAsync(It.IsAny<Guid>(), It.IsAny<ProjectMember>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/members",
                body: EndpointInvocation.ThingJson("ProjectMember", MemberId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "addProjectMember", ProjectId);

            this.operations.Verify(operations => operations.AddProjectMemberAsync(ProjectId, It.Is<ProjectMember>(member => member.Id == MemberId),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/members", "addProjectMember");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/projects/not-a-uuid/members",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyRemoveProjectMember()
        {
            this.operations.Setup(operations => operations.RemoveProjectMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/members/{MemberId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "removeProjectMember", ProjectId, MemberId);
            this.operations.Verify(operations => operations.RemoveProjectMemberAsync(ProjectId, MemberId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/members/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateProjectMember()
        {
            this.operations.Setup(operations => operations.UpdateProjectMemberAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ThingPatch<ProjectMember>>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/members/{MemberId}", body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateProjectMember", ProjectId, MemberId);

            this.operations.Verify(operations => operations.UpdateProjectMemberAsync(ProjectId, MemberId,
                It.Is<ThingPatch<ProjectMember>>(patch => (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/members/{MemberId}",
                "updateProjectMember");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/members/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetProjectOwnerships()
        {
            this.operations.Setup(operations => operations.GetProjectOwnershipsAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/ownerships?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjectOwnerships", ProjectId);
            this.operations.Verify(operations => operations.GetProjectOwnershipsAsync(ProjectId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/projects/not-a-uuid/ownerships",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateProjectOwnership()
        {
            this.operations.Setup(operations => operations.CreateProjectOwnershipAsync(It.IsAny<Guid>(), It.IsAny<Ownership>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/ownerships",
                body: EndpointInvocation.ThingJson("Ownership", OwnershipId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "createProjectOwnership", ProjectId);

            this.operations.Verify(operations => operations.CreateProjectOwnershipAsync(ProjectId, It.Is<Ownership>(ownership => ownership.Id == OwnershipId),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/ownerships",
                "createProjectOwnership");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/projects/not-a-uuid/ownerships",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteProjectOwnership()
        {
            this.operations.Setup(operations => operations.DeleteProjectOwnershipAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/ownerships/{OwnershipId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteProjectOwnership", ProjectId, OwnershipId);
            this.operations.Verify(operations => operations.DeleteProjectOwnershipAsync(ProjectId, OwnershipId, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/ownerships/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateProjectOwnership()
        {
            this.operations.Setup(operations => operations.UpdateProjectOwnershipAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ThingPatch<Ownership>>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/ownerships/{OwnershipId}",
                body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateProjectOwnership", ProjectId, OwnershipId);

            this.operations.Verify(operations => operations.UpdateProjectOwnershipAsync(ProjectId, OwnershipId,
                It.Is<ThingPatch<Ownership>>(patch => (string)patch.Members["name"] == "renamed"), It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/ownerships/{OwnershipId}",
                "updateProjectOwnership");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/ownerships/not-a-uuid",
                StatusCodes.Status404NotFound, "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }
    }
}
