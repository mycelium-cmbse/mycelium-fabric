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
    using System.Net.Http;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [TestFixture]
    public class UsersApiTestFixture
    {
        private static readonly Guid UserId = Guid.Parse("99999999-9999-9999-9999-999999999999");

        private FakeLogger<UsersApi> logger;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();

            this.logger = EndpointHost.Logger<UsersApi>();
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
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/users");

            invocation.AssertNotYetImplemented("getUsers");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getUsers");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/users");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyCreateUser()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Post, "/mycelium/users");

            invocation.AssertNotYetImplemented("createUser");

            EndpointInvocation.VerifyInformationLogged(this.logger, "createUser");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/users");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetUser()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/users/{UserId}");

            invocation.AssertNotYetImplemented("getUser");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getUser", UserId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/users/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyDeleteUser()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, $"/mycelium/users/{UserId}");

            invocation.AssertNotYetImplemented("deleteUser");

            EndpointInvocation.VerifyInformationLogged(this.logger, "deleteUser", UserId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Delete, "/mycelium/users/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyUpdateUser()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, $"/mycelium/users/{UserId}");

            invocation.AssertNotYetImplemented("updateUser");

            EndpointInvocation.VerifyInformationLogged(this.logger, "updateUser", UserId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Patch, "/mycelium/users/not-a-uuid");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }

        [Test]
        public async Task VerifyGetUserProjects()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/mycelium/users/{UserId}/projects");

            invocation.AssertNotYetImplemented("getUserProjects");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getUserProjects", UserId);

            this.logger.Collector.Clear();

            // An identifier that is not a UUID matches no route, so the handler is never invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/users/not-a-uuid/projects");

            invocation.AssertError(StatusCodes.Status404NotFound, "Not Found: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }
    }
}
