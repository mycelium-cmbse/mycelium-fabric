// ------------------------------------------------------------------------------------------------
//  <copyright file="SessionApiTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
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

    using NUnit.Framework;

    [TestFixture]
    public class SessionApiTestFixture
    {
        private FakeLogger<SessionApi> logger;

        private Mock<ISessionOperations> operations;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();
            EndpointHost.ResetMocks();

            this.logger = EndpointHost.Logger<SessionApi>();
            this.operations = EndpointHost.Operations<ISessionOperations>();
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new SessionApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(1));
                Assert.That(templates["getSession"], Is.EqualTo("/mycelium/session"));
                Assert.That(app.DeclaredStatusCodes("getSession"), Is.EqualTo([200, 500]));
            }
        }

        [Test]
        public async Task VerifyGetSession()
        {
            // The response negotiator writes no Session, so the route is exercised through the error the operation returns.
            this.operations.Setup(operations => operations.GetSessionAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unauthorized("actingUser.missing", "no acting user is recorded"));

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/session");

            invocation.AssertError(StatusCodes.Status401Unauthorized, "getSession: no acting user is recorded");
            EndpointInvocation.VerifyFailureLogged(this.logger, "getSession", LogLevel.Warning, "actingUser.missing");
            this.operations.Verify(operations => operations.GetSessionAsync(It.IsAny<CancellationToken>()), Times.Once);

            // The subject of the token the client sends reaches the resolver as the token carries it.
            EndpointHost.ActingUserResolver.Verify(resolver => resolver.ResolveAsync("test-account", It.IsAny<CancellationToken>()), Times.Once);

            // A verb the route does not map is refused before any handler is invoked.
            await EndpointInvocation.VerifyRefusedAsync(EndpointHost.Client, this.logger, HttpMethod.Put, "/mycelium/session", StatusCodes.Status405MethodNotAllowed,
                "Method Not Allowed: ");

            this.operations.VerifyNoOtherCalls();
            EndpointHost.ActingUserResolver.VerifyNoOtherCalls();
        }
    }
}
