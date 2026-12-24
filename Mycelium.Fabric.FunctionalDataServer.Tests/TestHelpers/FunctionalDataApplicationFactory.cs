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

    using Mycelium.Fabric.FunctionalDataServer.Identity;
    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Persistence;

    public class FunctionalDataApplicationFactory : WebApplicationFactory<ApiBase>
    {
        internal const string Subject = "test-account";

        private const string Issuer = "https://identity.test";

        private const string Audience = "mycelium-functional-data";

        // The bearer scheme trusts this key in place of an identity provider, so tests can issue the tokens it validates.
        private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

        public FunctionalDataApplicationFactory()
        {
            this.Initializer.Setup(initializer => initializer.InitializeAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        public Mock<IFunctionalDataInitializer> Initializer { get; } = new();

        internal static string IssueToken(DateTime expires, SecurityKey signingKey = null, string subject = Subject)
        {
            var descriptor = new SecurityTokenDescriptor
            {
                Issuer = Issuer,
                Audience = Audience,
                Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, subject)]),
                NotBefore = expires.AddHours(-2),
                IssuedAt = expires.AddHours(-2),
                Expires = expires,
                SigningCredentials = new SigningCredentials(signingKey ?? SigningKey, SecurityAlgorithms.HmacSha256)
            };

            return new JsonWebTokenHandler().CreateToken(descriptor);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // The connection string is never opened, since the initializer that would use it is mocked, and no route calls Keycloak.
            builder.UseSetting($"ConnectionStrings:{FunctionalDataInitializer.ConnectionStringName}", "Host=localhost;Database=unused")
                .UseSetting($"{KeycloakOptions.SectionName}:{nameof(KeycloakOptions.BaseAddress)}", "http://keycloak.test")
                .UseSetting($"{KeycloakOptions.SectionName}:{nameof(KeycloakOptions.Realm)}", "unused-realm")
                .UseSetting($"{KeycloakOptions.SectionName}:{nameof(KeycloakOptions.ClientId)}", "unused-client")
                .UseSetting($"{KeycloakOptions.SectionName}:{nameof(KeycloakOptions.ClientSecret)}", "unused-dummy-secret")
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
