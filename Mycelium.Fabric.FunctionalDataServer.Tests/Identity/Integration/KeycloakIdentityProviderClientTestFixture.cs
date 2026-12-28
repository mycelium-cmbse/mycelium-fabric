// ------------------------------------------------------------------------------------------------
//  <copyright file="KeycloakIdentityProviderClientTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Identity.Integration
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Net.Http.Json;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;

    using Mycelium.Fabric.FunctionalDataServer.Identity;

    using NUnit.Framework;

    // Runs the client against the Keycloak of the KeycloakTestHost, which imports the committed realm file.
    [TestFixture]
    [Category("Integration")]
    public class KeycloakIdentityProviderClientTestFixture
    {
        private ServiceProvider serviceProvider;

        private IIdentityProviderClient client;

        private HttpClient keycloak;

        private string userName;

        private string email;

        [SetUp]
        public void SetUp()
        {
            this.serviceProvider = KeycloakTestHost.CreateServiceProvider();
            this.client = this.serviceProvider.GetRequiredService<IIdentityProviderClient>();
            this.keycloak = new HttpClient { BaseAddress = new Uri(KeycloakTestHost.BaseAddress) };

            this.userName = $"user-{Guid.NewGuid():N}";
            this.email = $"{this.userName}@example.org";
        }

        [TearDown]
        public void TearDown()
        {
            this.keycloak.Dispose();
            this.serviceProvider.Dispose();
        }

        [Test]
        public async Task VerifyCreateUserAsync()
        {
            var externalIdentifier = await this.CreateUserAsync();

            this.AssertUser(await this.ReadUserAsync(externalIdentifier), true);
        }

        [Test]
        public async Task VerifyDeactivateUserAsync()
        {
            var externalIdentifier = await this.CreateUserAsync();

            var deactivated = await this.client.DeactivateUserAsync(externalIdentifier, CancellationToken.None);

            Assert.That(deactivated.IsError, Is.False, () => deactivated.FirstError.Description);

            this.AssertUser(await this.ReadUserAsync(externalIdentifier), false);
        }

        private async Task<string> CreateUserAsync()
        {
            var created = await this.client.CreateUserAsync(this.userName, this.email, CancellationToken.None);

            Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

            return created.Value;
        }

        private void AssertUser(JsonElement user, bool expectedEnabled)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(user.GetProperty("username").GetString(), Is.EqualTo(this.userName));
                Assert.That(user.GetProperty("email").GetString(), Is.EqualTo(this.email));
                Assert.That(user.GetProperty("enabled").GetBoolean(), Is.EqualTo(expectedEnabled));
            }
        }

        private async Task<JsonElement> ReadUserAsync(string externalIdentifier)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"admin/realms/{KeycloakTestHost.Realm}/users/{externalIdentifier}");

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.SignInAsync());

            using var response = await this.keycloak.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        private async Task<string> SignInAsync()
        {
            var options = this.serviceProvider.GetRequiredService<IOptions<KeycloakOptions>>().Value;

            using var credentials = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = options.ClientId,
                ["client_secret"] = options.ClientSecret
            });

            using var response = await this.keycloak.PostAsync($"realms/{KeycloakTestHost.Realm}/protocol/openid-connect/token", credentials);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString();
        }
    }
}
