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
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Security.Cryptography;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging.Testing;
    using Microsoft.IdentityModel.Tokens;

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

        private static Dictionary<string, string> Authorized(string token)
        {
            return new Dictionary<string, string>(CheckedRequest) { ["Authorization"] = $"Bearer {token}" };
        }

        [Test]
        public async Task VerifyCheckAccess()
        {
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/internal/auth", CheckedRequest);

            invocation.AssertNotYetImplemented("checkAccess");

            EndpointInvocation.VerifyInformationLogged(this.logger, "checkAccess");

            // The fallback authorization policy rejects a request without a valid bearer token before the handler runs: absent, expired, signed by an
            // untrusted key, or not a token at all.
            Dictionary<string, string>[] unauthenticatedRequests =
            [
                CheckedRequest,
                Authorized(FunctionalDataApplicationFactory.IssueToken(DateTime.UtcNow.AddHours(-1))),
                Authorized(FunctionalDataApplicationFactory.IssueToken(DateTime.UtcNow.AddHours(1), new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)))),
                Authorized("not-a-token")
            ];

            foreach (var unauthenticatedRequest in unauthenticatedRequests)
            {
                this.logger.Collector.Clear();

                invocation = await EndpointInvocation.SendAsync(EndpointHost.AnonymousClient, HttpMethod.Get, "/internal/auth", unauthenticatedRequest);

                invocation.AssertError(StatusCodes.Status401Unauthorized, "Unauthorized: GET /internal/auth");

                Assert.That(this.logger.Collector.Count, Is.Zero);
            }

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
