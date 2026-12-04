// ------------------------------------------------------------------------------------------------
//  <copyright file="AuthApiTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;

    using NUnit.Framework;

    [TestFixture]
    public class AuthApiTestFixture
    {
        private static readonly Dictionary<string, string> CheckedRequest = new()
        {
            ["X-Original-URI"] = "/mycelium/projects",
            ["X-Original-Method"] = "POST"
        };

        private FakeLogger<AuthApi> logger;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetLoggers();

            this.logger = EndpointHost.Logger<AuthApi>();
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new AuthApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(1));
                Assert.That(templates["checkAccess"], Is.EqualTo("/internal/auth"));
                Assert.That(app.DeclaredStatusCodes("checkAccess"), Is.EqualTo([200, 400, 401, 403, 500]));
            }
        }

        [Test]
        public async Task VerifyCheckAccess()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/internal/auth", CheckedRequest);

            invocation.AssertNotYetImplemented("checkAccess");

            EndpointInvocation.VerifyInformationLogged(this.logger, "checkAccess");

            // Both headers are required, so a request missing either is rejected.
            foreach (var header in CheckedRequest.Keys)
            {
                this.logger.Collector.Clear();

                var headers = CheckedRequest.Where(entry => entry.Key != header).ToDictionary();

                invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/internal/auth", headers);

                invocation.AssertError(StatusCodes.Status400BadRequest, "checkAccess: ");

                EndpointInvocation.VerifyInformationLogged(this.logger, "checkAccess");
            }
        }
    }
}
