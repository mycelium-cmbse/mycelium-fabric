// ------------------------------------------------------------------------------------------------
//  <copyright file="KeycloakIdentityProviderClientTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Identity
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Identity;

    using NUnit.Framework;

    using RichardSzalay.MockHttp;

    [TestFixture]
    public class KeycloakIdentityProviderClientTestFixture
    {
        private const string ClientSecret = "dummy-client-secret";

        private const string Token = "dummy-access-token";

        private const string RenewedToken = "dummy-renewed-token";

        private const string UserName = "test-user";

        private const string Email = "test-user@example.test";

        private const string ExternalIdentifier = "5a0f3c1e-2f0b-4d43-9f0e-0c6b8a7d1e11";

        private const string TokenUri = "http://keycloak.test/prefix/realms/test-realm/protocol/openid-connect/token";

        private const string UsersUri = "http://keycloak.test/prefix/admin/realms/test-realm/users";

        // The refusal of the token comes last, since it makes the next call sign in again.
        private static readonly (HttpStatusCode StatusCode, ErrorType Type, string Code)[] RefusedAdminRequests =
        [
            (HttpStatusCode.Conflict, ErrorType.Conflict, IdentityProviderErrors.UserConflictCode),
            (HttpStatusCode.NotFound, ErrorType.NotFound, IdentityProviderErrors.UserNotFoundCode),
            (HttpStatusCode.BadRequest, ErrorType.Validation, IdentityProviderErrors.UserInvalidCode),
            (HttpStatusCode.Forbidden, ErrorType.Unexpected, IdentityProviderErrors.AccessDeniedCode),
            (HttpStatusCode.MethodNotAllowed, ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode),
            (HttpStatusCode.InternalServerError, ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode),
            (HttpStatusCode.ServiceUnavailable, ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode),
            (HttpStatusCode.Unauthorized, ErrorType.Unexpected, IdentityProviderErrors.AccessDeniedCode)
        ];

        private MockHttpMessageHandler keycloak;

        private ServiceProvider serviceProvider;

        private IIdentityProviderClient client;

        [SetUp]
        public void SetUp()
        {
            this.keycloak = new MockHttpMessageHandler();

            var settings = new Dictionary<string, string>
            {
                ["Keycloak:BaseAddress"] = "http://keycloak.test/prefix",
                ["Keycloak:Realm"] = "test-realm",
                ["Keycloak:ClientId"] = "test-client",
                ["Keycloak:ClientSecret"] = ClientSecret,
                ["Keycloak:TimeoutSeconds"] = "1"
            };

            var services = new ServiceCollection();

            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
            services.AddFunctionalDataIdentity();
            services.AddHttpClient(KeycloakIdentityProviderClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => this.keycloak);

            this.serviceProvider = services.BuildServiceProvider();
            this.client = this.serviceProvider.GetRequiredService<IIdentityProviderClient>();
        }

        [TearDown]
        public void TearDown()
        {
            this.serviceProvider.Dispose();
            this.keycloak.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            var httpClientFactory = new Mock<IHttpClientFactory>();
            var options = Options.Create(new KeycloakOptions());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new KeycloakIdentityProviderClient(null, options), Throws.ArgumentNullException);
                Assert.That(() => new KeycloakIdentityProviderClient(httpClientFactory.Object, null), Throws.ArgumentNullException);
                Assert.That(() => new KeycloakIdentityProviderClient(httpClientFactory.Object, options), Throws.Nothing);
            }

            httpClientFactory.Verify(factory => factory.CreateClient(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public async Task VerifyCreateUserAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.client.CreateUserAsync(null, Email, CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(() => this.client.CreateUserAsync(" ", Email, CancellationToken.None), Throws.ArgumentException);
                Assert.That(() => this.client.CreateUserAsync(UserName, null, CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(() => this.client.CreateUserAsync(UserName, " ", CancellationToken.None), Throws.ArgumentException);
            }

            this.ExpectSignIn(Token, 3600);
            this.ExpectCreation().Respond(_ => CreatedAt($"{UsersUri}/{ExternalIdentifier}"));

            var created = await this.client.CreateUserAsync(UserName, Email, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.IsError, Is.False);
                Assert.That(created.Value, Is.EqualTo(ExternalIdentifier));
                Assert.That(this.keycloak.VerifyNoOutstandingExpectation, Throws.Nothing);
            }

            string[] unusableLocations = [null, $"{UsersUri}/", "relative"];

            foreach (var unusableLocation in unusableLocations)
            {
                this.ExpectCreation().Respond(_ => CreatedAt(unusableLocation));

                AssertError(await this.client.CreateUserAsync(UserName, Email, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode);
            }

            this.ExpectCreation().Respond(HttpStatusCode.NoContent);

            AssertError(await this.client.CreateUserAsync(UserName, Email, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode);

            foreach (var (statusCode, errorType, errorCode) in RefusedAdminRequests)
            {
                this.ExpectCreation().Respond(statusCode, "application/json", $$"""{"errorMessage":"{{UserName}} {{Email}}"}""");

                AssertError(await this.client.CreateUserAsync(UserName, Email, CancellationToken.None), errorType, errorCode);
            }

            Assert.That(this.keycloak.VerifyNoOutstandingExpectation, Throws.Nothing);
        }

        [Test]
        public async Task VerifyDeactivateUserAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.client.DeactivateUserAsync(null, CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(() => this.client.DeactivateUserAsync(" ", CancellationToken.None), Throws.ArgumentException);
            }

            // An identifier the request address would not keep names no user, and is refused without a request, the sign-in included.
            var httpClientFactory = new Mock<IHttpClientFactory>();
            var unconnectedClient = new KeycloakIdentityProviderClient(httpClientFactory.Object, Options.Create(new KeycloakOptions()));

            string[] relativeSegments = [".", ".."];

            foreach (var relativeSegment in relativeSegments)
            {
                AssertError(await unconnectedClient.DeactivateUserAsync(relativeSegment, CancellationToken.None), ErrorType.NotFound, IdentityProviderErrors.UserNotFoundCode);
            }

            httpClientFactory.Verify(factory => factory.CreateClient(It.IsAny<string>()), Times.Never);

            this.ExpectSignIn(Token, 3600);

            HttpStatusCode[] successes = [HttpStatusCode.NoContent, HttpStatusCode.OK];

            foreach (var statusCode in successes)
            {
                this.ExpectDeactivation(Token).Respond(statusCode);

                var deactivated = await this.client.DeactivateUserAsync(ExternalIdentifier, CancellationToken.None);

                Assert.That(deactivated.IsError, Is.False);
            }

            this.keycloak.Expect(HttpMethod.Put, "*").With(request => request.RequestUri?.AbsoluteUri == $"{UsersUri}/first%2Fsecond%3Fthird").Respond(HttpStatusCode.NoContent);

            var escaped = await this.client.DeactivateUserAsync("first/second?third", CancellationToken.None);

            Assert.That(escaped.IsError, Is.False);

            foreach (var (statusCode, errorType, errorCode) in RefusedAdminRequests)
            {
                this.ExpectDeactivation(Token).Respond(statusCode);

                AssertError(await this.client.DeactivateUserAsync(ExternalIdentifier, CancellationToken.None), errorType, errorCode);
            }

            Assert.That(this.keycloak.VerifyNoOutstandingExpectation, Throws.Nothing);
        }

        [Test]
        public async Task DeactivateUserAsync_WithKeptToken_SignsInAgainOnlyOnceTheTokenExpiresOrIsRefused()
        {
            // The expectations are ordered: a sign-in that is not expected at its place fails the call.
            this.ExpectSignIn(Token, 0);
            this.ExpectDeactivation(Token).Respond(HttpStatusCode.NoContent);
            this.ExpectSignIn(RenewedToken, 3600);
            this.ExpectDeactivation(RenewedToken).Respond(HttpStatusCode.NoContent);
            this.ExpectDeactivation(RenewedToken).Respond(HttpStatusCode.NoContent);

            for (var callCount = 0; callCount < 3; callCount++)
            {
                var deactivated = await this.client.DeactivateUserAsync(ExternalIdentifier, CancellationToken.None);

                Assert.That(deactivated.IsError, Is.False);
            }

            this.ExpectDeactivation(RenewedToken).Respond(HttpStatusCode.Unauthorized);

            AssertError(await this.client.DeactivateUserAsync(ExternalIdentifier, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.AccessDeniedCode);

            this.ExpectSignIn(Token, 3600);
            this.ExpectDeactivation(Token).Respond(HttpStatusCode.NoContent);

            var deactivatedAgain = await this.client.DeactivateUserAsync(ExternalIdentifier, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deactivatedAgain.IsError, Is.False);
                Assert.That(this.keycloak.VerifyNoOutstandingExpectation, Throws.Nothing);
            }
        }

        [Test]
        public async Task DeactivateUserAsync_WithRefusedSignIn_ReturnsTheErrorOfTheSignIn()
        {
            (HttpStatusCode StatusCode, string Code)[] refusedSignIns =
            [
                (HttpStatusCode.BadRequest, IdentityProviderErrors.AccessDeniedCode),
                (HttpStatusCode.Unauthorized, IdentityProviderErrors.AccessDeniedCode),
                (HttpStatusCode.Forbidden, IdentityProviderErrors.AccessDeniedCode),
                (HttpStatusCode.NotFound, IdentityProviderErrors.UnavailableCode),
                (HttpStatusCode.InternalServerError, IdentityProviderErrors.UnavailableCode)
            ];

            foreach (var (statusCode, errorCode) in refusedSignIns)
            {
                this.keycloak.Expect(HttpMethod.Post, TokenUri).Respond(statusCode, "application/json", $$"""{"error_description":"{{ClientSecret}}"}""");

                AssertError(await this.client.DeactivateUserAsync(ExternalIdentifier, CancellationToken.None), ErrorType.Unexpected, errorCode);
            }

            string[] answersWithoutToken = ["{}", "null", """{"access_token":" ","expires_in":3600}""", string.Empty, $"<html>{ClientSecret}</html>"];

            foreach (var answerWithoutToken in answersWithoutToken)
            {
                this.keycloak.Expect(HttpMethod.Post, TokenUri).Respond("application/json", answerWithoutToken);

                AssertError(await this.client.DeactivateUserAsync(ExternalIdentifier, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode);
            }

            Assert.That(this.keycloak.VerifyNoOutstandingExpectation, Throws.Nothing);
        }

        [Test]
        public async Task CreateUserAsync_WithoutAnswer_ReturnsUnavailableUnlessTheCallerCancels()
        {
            this.keycloak.Expect(HttpMethod.Post, TokenUri).Throw(new HttpRequestException(ClientSecret));

            AssertError(await this.client.CreateUserAsync(UserName, Email, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode);

            this.keycloak.Expect(HttpMethod.Post, TokenUri).Respond(NeverAnswerAsync);

            AssertError(await this.client.CreateUserAsync(UserName, Email, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode);

            this.ExpectSignIn(Token, 3600);
            this.ExpectCreation().Throw(new HttpRequestException(Token));

            AssertError(await this.client.CreateUserAsync(UserName, Email, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode);

            this.ExpectCreation().Respond(NeverAnswerAsync);

            AssertError(await this.client.CreateUserAsync(UserName, Email, CancellationToken.None), ErrorType.Unexpected, IdentityProviderErrors.UnavailableCode);

            using var cancellation = new CancellationTokenSource();

            this.ExpectCreation().Respond(async () =>
            {
                await cancellation.CancelAsync();

                return await NeverAnswerAsync();
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.client.CreateUserAsync(UserName, Email, cancellation.Token), Throws.InstanceOf<OperationCanceledException>());
                Assert.That(this.keycloak.VerifyNoOutstandingExpectation, Throws.Nothing);
            }
        }

        private static async Task<HttpResponseMessage> NeverAnswerAsync()
        {
            await Task.Delay(Timeout.Infinite);

            return null;
        }

        private static HttpResponseMessage CreatedAt(string location)
        {
            var response = new HttpResponseMessage(HttpStatusCode.Created);

            response.Headers.Location = location == null ? null : new Uri(location, UriKind.RelativeOrAbsolute);

            return response;
        }

        private static void AssertError<TValue>(ErrorOr<TValue> result, ErrorType expectedType, string expectedCode)
        {
            Assert.That(result.IsError, Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Errors, Has.Count.EqualTo(1));
                Assert.That(result.FirstError.Type, Is.EqualTo(expectedType));
                Assert.That(result.FirstError.Code, Is.EqualTo(expectedCode));
                Assert.That(result.FirstError.Description, Is.Not.Empty);

                string[] withheldValues = [ClientSecret, Token, RenewedToken, UserName, Email];

                foreach (var withheldValue in withheldValues)
                {
                    Assert.That(result.FirstError.Description, Does.Not.Contain(withheldValue));
                }
            }
        }

        private void ExpectSignIn(string token, int secondsToExpiry)
        {
            this.keycloak.Expect(HttpMethod.Post, TokenUri)
                .WithExactFormData($"grant_type=client_credentials&client_id=test-client&client_secret={ClientSecret}")
                .Respond("application/json", $$"""{"access_token":"{{token}}","expires_in":{{secondsToExpiry}},"token_type":"Bearer"}""");
        }

        private MockedRequest ExpectCreation()
        {
            return this.keycloak.Expect(HttpMethod.Post, UsersUri)
                .WithHeaders("Authorization", $"Bearer {Token}")
                .WithHeaders("Content-Type", "application/json; charset=utf-8")
                .WithContent($$"""{"username":"{{UserName}}","email":"{{Email}}","enabled":true}""");
        }

        private MockedRequest ExpectDeactivation(string token)
        {
            return this.keycloak.Expect(HttpMethod.Put, $"{UsersUri}/{ExternalIdentifier}")
                .WithHeaders("Authorization", $"Bearer {token}")
                .WithHeaders("Content-Type", "application/json; charset=utf-8")
                .WithContent("""{"enabled":false}""");
        }
    }
}
