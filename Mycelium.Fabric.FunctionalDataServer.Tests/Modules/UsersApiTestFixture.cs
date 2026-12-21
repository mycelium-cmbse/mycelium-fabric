// ------------------------------------------------------------------------------------------------
//  <copyright file="UsersApiTestFixture.cs" company="Starion Group S.A.">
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
    public class UsersApiTestFixture
    {
        private const string PatchBody = """{"name":"renamed"}""";

        private static readonly Guid UserId = Guid.Parse("99999999-9999-9999-9999-999999999999");

        private static readonly IReadOnlyList<IThing> Things = [new User { Id = UserId }];

        private static readonly ErrorOr<IReadOnlyList<IThing>> ReturnedThings = ErrorOrFactory.From(Things);

        private FakeLogger<UsersApi> logger;

        private Mock<IUsersOperations> operations;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();
            EndpointHost.ResetMocks();

            this.logger = EndpointHost.Logger<UsersApi>();
            this.operations = EndpointHost.Operations<IUsersOperations>();
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new UsersApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(6));
                Assert.That(templates["getUsers"], Is.EqualTo("/mycelium/users"));
                Assert.That(templates["createUser"], Is.EqualTo("/mycelium/users"));
                Assert.That(templates["getUser"], Is.EqualTo("/mycelium/users/{userId:guid}"));
                Assert.That(templates["deleteUser"], Is.EqualTo("/mycelium/users/{userId:guid}"));
                Assert.That(templates["updateUser"], Is.EqualTo("/mycelium/users/{userId:guid}"));
                Assert.That(templates["getUserProjects"], Is.EqualTo("/mycelium/users/{userId:guid}/projects"));
                Assert.That(app.DeclaredStatusCodes("getUsers"), Is.EqualTo([200, 500]));
                Assert.That(app.DeclaredStatusCodes("createUser"), Is.EqualTo([201, 500]));
                Assert.That(app.DeclaredStatusCodes("getUser"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("deleteUser"), Is.EqualTo([204, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("updateUser"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("getUserProjects"), Is.EqualTo([200, 404, 500]));
            }
        }

        [Test]
        public async Task VerifyGetUsers()
        {
            this.operations.Setup(operations => operations.GetUsersAsync(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/users?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getUsers");
            this.operations.Verify(operations => operations.GetUsersAsync(false, true, It.IsAny<CancellationToken>()), Times.Once);

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/users", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateUser()
        {
            this.operations.Setup(operations => operations.CreateUserAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/users", body: EndpointInvocation.ThingJson("User", UserId));

            invocation.AssertPayload(StatusCodes.Status201Created, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "createUser");

            this.operations.Verify(operations => operations.CreateUserAsync(It.Is<IReadOnlyList<IThing>>(things => things.Count == 1 && things[0] is User && things[0].Id == UserId),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Post, "/mycelium/users", "createUser");

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/users", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetUser()
        {
            this.operations.Setup(operations => operations.GetUserAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/users/{UserId}?includeReferenced=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getUser", UserId);
            this.operations.Verify(operations => operations.GetUserAsync(UserId, true, false, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/users/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteUser()
        {
            this.operations.Setup(operations => operations.DeleteUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/users/{UserId}");

            invocation.AssertNoContent();
            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteUser", UserId);
            this.operations.Verify(operations => operations.DeleteUserAsync(UserId, It.IsAny<CancellationToken>()), Times.Once);

            // An error of the operation is answered with the status of its type.
            this.logger.Collector.Clear();

            this.operations.Setup(operations => operations.DeleteUserAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Forbidden("user.forbidden", "the requesting user may not delete this user"));

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/users/{UserId}");

            invocation.AssertError(StatusCodes.Status403Forbidden, "deleteUser: the requesting user may not delete this user");
            EndpointInvocation.VerifyFailureLogged(this.logger, "deleteUser", LogLevel.Warning, "user.forbidden");
            this.operations.Verify(operations => operations.DeleteUserAsync(UserId, It.IsAny<CancellationToken>()), Times.Exactly(2));

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Delete, "/mycelium/users/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateUser()
        {
            this.operations.Setup(operations => operations.UpdateUserAsync(It.IsAny<Guid>(), It.IsAny<ThingPatch<User>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/users/{UserId}", body: PatchBody);

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "updateUser", UserId);

            this.operations.Verify(operations => operations.UpdateUserAsync(UserId, It.Is<ThingPatch<User>>(patch => (string)patch.Members["name"] == "renamed"),
                It.IsAny<CancellationToken>()), Times.Once);

            await EndpointInvocation.VerifyBodyMissingAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, $"/mycelium/users/{UserId}", "updateUser");

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Patch, "/mycelium/users/not-a-uuid", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetUserProjects()
        {
            this.operations.Setup(operations => operations.GetUserProjectsAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ReturnedThings);

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/users/{UserId}/projects?includeComposed=true");

            invocation.AssertPayload(StatusCodes.Status200OK, Things);
            EndpointInvocation.VerifyInformationLogged(this.logger, "getUserProjects", UserId);
            this.operations.Verify(operations => operations.GetUserProjectsAsync(UserId, false, true, It.IsAny<CancellationToken>()), Times.Once);

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Get, "/mycelium/users/not-a-uuid/projects", StatusCodes.Status404NotFound,
                "Not Found: ");

            this.operations.VerifyNoOtherCalls();
        }
    }
}
