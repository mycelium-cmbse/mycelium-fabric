// ------------------------------------------------------------------------------------------------
//  <copyright file="KeycloakIdentityProviderClient.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Identity
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Net.Http.Json;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Options;

    /// <summary>
    /// The <see cref="IIdentityProviderClient"/> of Keycloak. It signs in to the realm as the confidential client its <see cref="KeycloakOptions"/>
    /// name, keeps the access token until it expires, and creates and deactivates users through the admin routes of the realm. It logs nothing and
    /// retries nothing: a refused or unanswered request is returned as an error of <see cref="IdentityProviderErrors"/>.
    /// </summary>
    public class KeycloakIdentityProviderClient : IIdentityProviderClient
    {
        /// <summary>
        /// The name of the <see cref="HttpClient"/> that calls Keycloak.
        /// </summary>
        public const string HttpClientName = "Keycloak";

        /// <summary>
        /// Initializes a new instance of the <see cref="KeycloakIdentityProviderClient"/> class.
        /// </summary>
        /// <param name="httpClientFactory">The <see cref="IHttpClientFactory"/> that gives the <see cref="HttpClient"/> named <see cref="HttpClientName"/>.</param>
        /// <param name="options">The <see cref="KeycloakOptions"/> that name the realm and the client to sign in as.</param>
        /// <exception cref="ArgumentNullException"><paramref name="httpClientFactory"/> or <paramref name="options"/> is null.</exception>
        public KeycloakIdentityProviderClient(IHttpClientFactory httpClientFactory, IOptions<KeycloakOptions> options)
        {
            ArgumentNullException.ThrowIfNull(httpClientFactory);
            ArgumentNullException.ThrowIfNull(options);

            this.HttpClientFactory = httpClientFactory;
            this.Options = options.Value;
        }

        /// <summary>
        /// Gets the <see cref="IHttpClientFactory"/> that gives the <see cref="HttpClient"/> of each call.
        /// </summary>
        private IHttpClientFactory HttpClientFactory { get; }

        /// <summary>
        /// Gets the <see cref="KeycloakOptions"/>.
        /// </summary>
        private KeycloakOptions Options { get; }

        /// <summary>
        /// Gets or sets the access token of the last sign-in, or null when there is none to reuse. Concurrent calls share it without a lock, so it is
        /// only ever replaced as a whole.
        /// </summary>
        private AccessToken KeptToken { get; set; }

        /// <summary>
        /// Creates an enabled user in the realm. It sets no password and sends no e-mail.
        /// </summary>
        /// <param name="userName">The user name of the user.</param>
        /// <param name="email">The e-mail of the user.</param>
        /// <param name="cancellationToken">The token that cancels the creation.</param>
        /// <returns>The identifier Keycloak gives the user, or an error of <see cref="IdentityProviderErrors"/>.</returns>
        /// <exception cref="ArgumentException"><paramref name="userName"/> or <paramref name="email"/> is null or blank.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        public async Task<ErrorOr<string>> CreateUserAsync(string userName, string email, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userName);
            ArgumentException.ThrowIfNullOrWhiteSpace(email);

            var answer = await this.SendAdminRequestAsync(HttpMethod.Post, null, new { username = userName, email, enabled = true }, cancellationToken);

            if (answer.IsError)
            {
                return answer.FirstError;
            }

            using var response = answer.Value;

            var externalIdentifier = response.StatusCode == HttpStatusCode.Created ? QueryLastSegment(response.Headers.Location) : string.Empty;

            if (string.IsNullOrWhiteSpace(externalIdentifier))
            {
                return IdentityProviderErrors.Unavailable("it answered the creation of a user without the identifier of that user");
            }

            return externalIdentifier;
        }

        /// <summary>
        /// Disables a user of the realm: the user can no longer sign in, and nothing else of the user changes. It removes nothing.
        /// </summary>
        /// <param name="externalIdentifier">The identifier Keycloak gave the user.</param>
        /// <param name="cancellationToken">The token that cancels the deactivation.</param>
        /// <returns><see cref="Result.Success"/>, or an error of <see cref="IdentityProviderErrors"/>.</returns>
        /// <exception cref="ArgumentException"><paramref name="externalIdentifier"/> is null or blank.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        public async Task<ErrorOr<Success>> DeactivateUserAsync(string externalIdentifier, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(externalIdentifier);

            // Escaping keeps these two, which the request address would resolve to the users as a whole and to the realm.
            if (externalIdentifier is "." or "..")
            {
                return IdentityProviderErrors.UserNotFound(externalIdentifier);
            }

            var answer = await this.SendAdminRequestAsync(HttpMethod.Put, externalIdentifier, new { enabled = false }, cancellationToken);

            if (answer.IsError)
            {
                return answer.FirstError;
            }

            using var response = answer.Value;

            return Result.Success;
        }

        /// <summary>
        /// Sends a request and gives a request that gets no answer its error.
        /// </summary>
        /// <param name="httpClient">The <see cref="HttpClient"/> that sends the request.</param>
        /// <param name="request">The request to send.</param>
        /// <param name="cancellationToken">The token that cancels the request.</param>
        /// <returns>
        /// The answer, whatever its status, which the caller disposes, or the error of <see cref="IdentityProviderErrors.UnavailableCode"/> when the
        /// connection fails or the request times out.
        /// </returns>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        private static async Task<ErrorOr<HttpResponseMessage>> SendAsync(HttpClient httpClient, HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                return await httpClient.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException)
            {
                return IdentityProviderErrors.Unavailable("the connection to it failed");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return IdentityProviderErrors.Unavailable("it did not answer in time");
            }
        }

        /// <summary>
        /// Gives the status of a refused admin request its error.
        /// </summary>
        /// <param name="statusCode">The status of the answer, which is not a success.</param>
        /// <param name="externalIdentifier">The identifier of the user the request names, or null when it names none.</param>
        /// <returns>The error of <see cref="IdentityProviderErrors"/>.</returns>
        private static Error QueryAdminError(HttpStatusCode statusCode, string externalIdentifier)
        {
            return statusCode switch
            {
                HttpStatusCode.Conflict => IdentityProviderErrors.UserConflict(),
                HttpStatusCode.NotFound => IdentityProviderErrors.UserNotFound(externalIdentifier),
                HttpStatusCode.BadRequest => IdentityProviderErrors.UserInvalid(),
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => IdentityProviderErrors.AccessDenied($"it answered the request with the status {(int)statusCode}"),
                _ => IdentityProviderErrors.Unavailable($"it answered the request with the status {(int)statusCode}")
            };
        }

        /// <summary>
        /// Gives the status of a refused sign-in its error.
        /// </summary>
        /// <param name="statusCode">The status of the answer, which is not a success.</param>
        /// <returns>The error of <see cref="IdentityProviderErrors"/>.</returns>
        private static Error QuerySignInError(HttpStatusCode statusCode)
        {
            return statusCode switch
            {
                HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    IdentityProviderErrors.AccessDenied($"it answered the sign-in with the status {(int)statusCode}"),
                _ => IdentityProviderErrors.Unavailable($"it answered the sign-in with the status {(int)statusCode}")
            };
        }

        /// <summary>
        /// Reads the last segment of the path of the address of a created user.
        /// </summary>
        /// <param name="location">The <c>Location</c> header of the answer, or null when it has none.</param>
        /// <returns>The unescaped segment, or an empty string when the header is missing, is not an absolute address or ends with a slash.</returns>
        private static string QueryLastSegment(Uri location)
        {
            return location is { IsAbsoluteUri: true } ? Uri.UnescapeDataString(location.AbsolutePath[(location.AbsolutePath.LastIndexOf('/') + 1)..]) : string.Empty;
        }

        /// <summary>
        /// Sends a request to the users of the realm, signed in as the client of the settings. An answer that refuses the access token discards it, so
        /// that the next call signs in again.
        /// </summary>
        /// <param name="method">The method of the request.</param>
        /// <param name="externalIdentifier">The identifier of the user the request names, or null to address the users as a whole.</param>
        /// <param name="payload">The object written as the JSON body of the request.</param>
        /// <param name="cancellationToken">The token that cancels the request.</param>
        /// <returns>The successful answer, which the caller disposes, or an error of <see cref="IdentityProviderErrors"/>.</returns>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        private async Task<ErrorOr<HttpResponseMessage>> SendAdminRequestAsync(HttpMethod method, string externalIdentifier, object payload, CancellationToken cancellationToken)
        {
            var httpClient = this.HttpClientFactory.CreateClient(HttpClientName);
            var accessToken = await this.QueryAccessTokenAsync(httpClient, cancellationToken);

            if (accessToken.IsError)
            {
                return accessToken.FirstError;
            }

            var usersPath = $"admin/realms/{Uri.EscapeDataString(this.Options.Realm)}/users";
            var requestPath = externalIdentifier == null ? usersPath : $"{usersPath}/{Uri.EscapeDataString(externalIdentifier)}";

            using var request = new HttpRequestMessage(method, requestPath);

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Value);
            request.Content = JsonContent.Create(payload);

            var answer = await SendAsync(httpClient, request, cancellationToken);

            if (answer.IsError || answer.Value.IsSuccessStatusCode)
            {
                return answer;
            }

            using var refusal = answer.Value;

            if (refusal.StatusCode == HttpStatusCode.Unauthorized)
            {
                this.KeptToken = null;
            }

            return QueryAdminError(refusal.StatusCode, externalIdentifier);
        }

        /// <summary>
        /// Gives the access token of the client of the settings: the kept one until it expires, otherwise the one of a new sign-in with the
        /// <c>client_credentials</c> grant.
        /// </summary>
        /// <param name="httpClient">The <see cref="HttpClient"/> that sends the sign-in.</param>
        /// <param name="cancellationToken">The token that cancels the sign-in.</param>
        /// <returns>The access token, or an error of <see cref="IdentityProviderErrors"/>.</returns>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        private async Task<ErrorOr<string>> QueryAccessTokenAsync(HttpClient httpClient, CancellationToken cancellationToken)
        {
            var keptToken = this.KeptToken;

            if (keptToken != null && DateTime.UtcNow < keptToken.ExpiresAt)
            {
                return keptToken.Value;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, $"realms/{Uri.EscapeDataString(this.Options.Realm)}/protocol/openid-connect/token");

            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = this.Options.ClientId,
                ["client_secret"] = this.Options.ClientSecret
            });

            var answer = await SendAsync(httpClient, request, cancellationToken);

            if (answer.IsError)
            {
                return answer.FirstError;
            }

            using var response = answer.Value;

            if (!response.IsSuccessStatusCode)
            {
                return QuerySignInError(response.StatusCode);
            }

            SignInAnswer signIn;

            try
            {
                signIn = await response.Content.ReadFromJsonAsync<SignInAnswer>(cancellationToken);
            }
            catch (JsonException)
            {
                signIn = null;
            }

            if (string.IsNullOrWhiteSpace(signIn?.AccessToken))
            {
                return IdentityProviderErrors.Unavailable("it answered the sign-in without an access token");
            }

            this.KeptToken = new AccessToken(signIn.AccessToken, DateTime.UtcNow.AddSeconds(signIn.ExpiresIn));

            return signIn.AccessToken;
        }

        /// <summary>
        /// An access token and the instant it expires.
        /// </summary>
        /// <param name="Value">The access token.</param>
        /// <param name="ExpiresAt">The UTC instant from which the access token is no longer used.</param>
        private sealed record AccessToken(string Value, DateTime ExpiresAt);

        /// <summary>
        /// The part of the answer to a sign-in that the client reads.
        /// </summary>
        /// <param name="AccessToken">The access token, or null when the answer has none.</param>
        /// <param name="ExpiresIn">The number of seconds the access token lasts.</param>
        private sealed record SignInAnswer([property: JsonPropertyName("access_token")] string AccessToken, [property: JsonPropertyName("expires_in")] int ExpiresIn);
    }
}
