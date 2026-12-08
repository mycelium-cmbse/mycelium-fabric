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
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [TestFixture]
    public class SessionApiTestFixture
    {
        private FakeLogger<SessionApi> logger;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();

            this.logger = EndpointHost.Logger<SessionApi>();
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
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/mycelium/session");

            invocation.AssertNotYetImplemented("getSession");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getSession");

            this.logger.Collector.Clear();

            // A verb the route does not map is refused before any handler is invoked.
            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Put, "/mycelium/session");

            invocation.AssertError(StatusCodes.Status405MethodNotAllowed, "Method Not Allowed: ");

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));
        }
    }
}
