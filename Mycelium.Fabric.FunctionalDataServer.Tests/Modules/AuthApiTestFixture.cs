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

        private static Dictionary<string, string> Authorized(Dictionary<string, string> headers, string token)
        {
            return new Dictionary<string, string>(headers) { ["Authorization"] = $"Bearer {token}" };
        }

        [Test]
        public async Task VerifyCheckAccess()
        {
            var validToken = FunctionalDataApplicationFactory.IssueToken(DateTime.UtcNow.AddHours(1));

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/internal/auth", Authorized(CheckedRequest, validToken));

            invocation.AssertNotYetImplemented("checkAccess");

            EndpointInvocation.VerifyInformationLogged(this.logger, "checkAccess");

            // A request without a valid bearer token is not authenticated: absent, expired, signed by an untrusted key, or not a token at all.
            Dictionary<string, string>[] unauthenticatedRequests =
            [
                CheckedRequest,
                Authorized(CheckedRequest, FunctionalDataApplicationFactory.IssueToken(DateTime.UtcNow.AddHours(-1))),
                Authorized(CheckedRequest, FunctionalDataApplicationFactory.IssueToken(DateTime.UtcNow.AddHours(1), new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)))),
                Authorized(CheckedRequest, "not-a-token")
            ];

            foreach (var unauthenticatedRequest in unauthenticatedRequests)
            {
                this.logger.Collector.Clear();

                invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/internal/auth", unauthenticatedRequest);

                invocation.AssertError(StatusCodes.Status401Unauthorized, "checkAccess: ");

                EndpointInvocation.VerifyInformationLogged(this.logger, "checkAccess");
            }

            // Both headers are required, so a request missing either is rejected even when it is authenticated.
            foreach (var header in CheckedRequest.Keys)
            {
                this.logger.Collector.Clear();

                var headers = Authorized(CheckedRequest.Where(entry => entry.Key != header).ToDictionary(), validToken);

                invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, "/internal/auth", headers);

                invocation.AssertError(StatusCodes.Status400BadRequest, "checkAccess: ");

                EndpointInvocation.VerifyInformationLogged(this.logger, "checkAccess");
            }
        }
    }
}
