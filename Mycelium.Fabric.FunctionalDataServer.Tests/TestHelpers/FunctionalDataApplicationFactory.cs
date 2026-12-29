// ------------------------------------------------------------------------------------------------
//  <copyright file="FunctionalDataApplicationFactory.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers
{
    using System;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Security.Claims;
    using System.Security.Cryptography;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Authentication.JwtBearer;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.AspNetCore.TestHost;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.IdentityModel.JsonWebTokens;
    using Microsoft.IdentityModel.Tokens;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Persistence;

    public class FunctionalDataApplicationFactory : WebApplicationFactory<ApiBase>
    {
        private const string Issuer = "https://identity.test";

        private const string Audience = "mycelium-functional-data";

        // The bearer scheme trusts this key in place of an identity provider, so tests can issue the tokens it validates.
        private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

        public FunctionalDataApplicationFactory()
        {
            this.Initializer.Setup(initializer => initializer.InitializeAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        public Mock<IFunctionalDataInitializer> Initializer { get; } = new();

        internal static string IssueToken(DateTime expires, SecurityKey signingKey = null)
        {
            var descriptor = new SecurityTokenDescriptor
            {
                Issuer = Issuer,
                Audience = Audience,
                Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, "test-account")]),
                NotBefore = expires.AddHours(-2),
                IssuedAt = expires.AddHours(-2),
                Expires = expires,
                SigningCredentials = new SigningCredentials(signingKey ?? SigningKey, SecurityAlgorithms.HmacSha256)
            };

            return new JsonWebTokenHandler().CreateToken(descriptor);
        }

        internal static HttpClient CreateAuthorizedClient(WebApplicationFactory<ApiBase> applicationFactory)
        {
            var client = applicationFactory.CreateClient();

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", IssueToken(DateTime.UtcNow.AddHours(1)));

            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // The connection string is never opened, since the initializer that would use it is mocked.
            builder.UseSetting($"ConnectionStrings:{FunctionalDataInitializer.ConnectionStringName}", "Host=localhost;Database=unused")
                .ConfigureTestServices(services =>
                {
                    services.AddSingleton(this.Initializer.Object);

                    services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options => options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidIssuer = Issuer,
                        ValidAudience = Audience,
                        IssuerSigningKey = SigningKey
                    });
                });
        }
    }
}
