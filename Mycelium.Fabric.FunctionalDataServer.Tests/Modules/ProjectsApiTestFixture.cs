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
    using System.Net.Http;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [TestFixture]
    public class ProjectsApiTestFixture
    {
        private static readonly Guid MemberId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OwnershipId = Guid.Parse("55555555-5555-5555-5555-555555555555");

        private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private FakeLogger<ProjectsApi> logger;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();

            this.logger = EndpointHost.Logger<ProjectsApi>();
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
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects");

            invocation.AssertNotYetImplemented("getProjects");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjects");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/projects");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyCreateProject()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/projects");

            invocation.AssertNotYetImplemented("createProject");

            EndpointInvocation.VerifyInformationLogged(this.logger, "createProject");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/projects");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetProject()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}");

            invocation.AssertNotYetImplemented("getProject");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getProject", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeleteProject()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}");

            invocation.AssertNotYetImplemented("deleteProject");

            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteProject", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, "/mycelium/projects/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateProject()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}");

            invocation.AssertNotYetImplemented("updateProject");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateProject", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, "/mycelium/projects/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetBranchProtectionRules()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/branch-protection-rules");

            invocation.AssertNotYetImplemented("getBranchProtectionRules");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getBranchProtectionRules", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects/not-a-uuid/branch-protection-rules");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyReplaceBranchProtectionRules()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, $"/mycelium/projects/{ProjectId}/branch-protection-rules");

            invocation.AssertNotYetImplemented("replaceBranchProtectionRules");

            EndpointInvocation.VerifyInformationLogged(this.logger, "replaceBranchProtectionRules", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/projects/not-a-uuid/branch-protection-rules");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetProjectInvitations()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/invitations");

            invocation.AssertNotYetImplemented("getProjectInvitations");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjectInvitations", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects/not-a-uuid/invitations");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyCreateProjectInvitation()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/invitations");

            invocation.AssertNotYetImplemented("createProjectInvitation");

            EndpointInvocation.VerifyInformationLogged(this.logger, "createProjectInvitation", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/projects/not-a-uuid/invitations");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetProjectMembers()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/members");

            invocation.AssertNotYetImplemented("getProjectMembers");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjectMembers", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects/not-a-uuid/members");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyAddProjectMember()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/members");

            invocation.AssertNotYetImplemented("addProjectMember");

            EndpointInvocation.VerifyInformationLogged(this.logger, "addProjectMember", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/projects/not-a-uuid/members");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyRemoveProjectMember()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/members/{MemberId}");

            invocation.AssertNotYetImplemented("removeProjectMember");

            EndpointInvocation.VerifyInformationLogged(this.logger, "removeProjectMember", ProjectId, MemberId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/members/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateProjectMember()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/members/{MemberId}");

            invocation.AssertNotYetImplemented("updateProjectMember");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateProjectMember", ProjectId, MemberId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/members/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetProjectOwnerships()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/projects/{ProjectId}/ownerships");

            invocation.AssertNotYetImplemented("getProjectOwnerships");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjectOwnerships", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/projects/not-a-uuid/ownerships");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyCreateProjectOwnership()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, $"/mycelium/projects/{ProjectId}/ownerships");

            invocation.AssertNotYetImplemented("createProjectOwnership");

            EndpointInvocation.VerifyInformationLogged(this.logger, "createProjectOwnership", ProjectId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/projects/not-a-uuid/ownerships");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeleteProjectOwnership()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/ownerships/{OwnershipId}");

            invocation.AssertNotYetImplemented("deleteProjectOwnership");

            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteProjectOwnership", ProjectId, OwnershipId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/projects/{ProjectId}/ownerships/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateProjectOwnership()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/ownerships/{OwnershipId}");

            invocation.AssertNotYetImplemented("updateProjectOwnership");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateProjectOwnership", ProjectId, OwnershipId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/projects/{ProjectId}/ownerships/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }
    }
}
