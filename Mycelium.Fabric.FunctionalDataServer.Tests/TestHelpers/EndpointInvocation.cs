// ------------------------------------------------------------------------------------------------
//  <copyright file="EndpointInvocation.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers
{
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;

    using NUnit.Framework;

    internal sealed record EndpointInvocation(int StatusCode, string ContentType, string Body)
    {
        internal static async Task<EndpointInvocation> SendAsync(HttpClient client, HttpMethod method, string pathAndQuery, IReadOnlyDictionary<string, string> headers = null)
        {
            using var request = new HttpRequestMessage(method, pathAndQuery);

            foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await client.SendAsync(request);

            return new EndpointInvocation((int)response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsStringAsync());
        }

        internal static void VerifyInformationLogged(FakeLogger logger, string operationId, params object[] identifiers)
        {
            var record = logger.LatestRecord;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(logger.Collector.Count, Is.EqualTo(1));
                Assert.That(record.Level, Is.EqualTo(LogLevel.Information));
                Assert.That(record.Message, Does.StartWith($"{operationId} invoked"));

                foreach (var identifier in identifiers)
                {
                    Assert.That(record.Message, Does.Contain(identifier.ToString()));
                }
            }
        }

        internal string ErrorDescription => this.Payload().GetProperty("description").GetString();

        internal JsonElement Payload()
        {
            return JsonDocument.Parse(this.Body).RootElement;
        }

        internal void AssertNotYetImplemented(string operationId)
        {
            this.AssertError(StatusCodes.Status500InternalServerError, $"{operationId}: ");

            Assert.That(this.ErrorDescription, Does.Contain("not yet implemented"));
        }

        internal void AssertError(int statusCode, string descriptionPrefix)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.StatusCode, Is.EqualTo(statusCode));
                Assert.That(this.ContentType, Is.EqualTo(JsonResponseNegotiator.MediaType));
                Assert.That(this.Payload().GetProperty("@type").GetString(), Is.EqualTo("Error"));
                Assert.That(this.ErrorDescription, Does.StartWith(descriptionPrefix));
            }
        }
    }
}
