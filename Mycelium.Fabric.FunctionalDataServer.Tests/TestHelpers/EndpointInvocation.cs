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
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    internal sealed record EndpointInvocation(int StatusCode, string ContentType, string Body)
    {
        internal static async Task<EndpointInvocation> SendAsync(HttpClient client, HttpMethod method, string pathAndQuery, IReadOnlyDictionary<string, string> headers = null,
            string body = null)
        {
            using var request = new HttpRequestMessage(method, pathAndQuery);

            foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            if (body != null)
            {
                request.Content = new StringContent(body, Encoding.UTF8, JsonResponseNegotiator.MediaType);
            }

            using var response = await client.SendAsync(request);

            return new EndpointInvocation((int)response.StatusCode, response.Content.Headers.ContentType?.MediaType, await response.Content.ReadAsStringAsync());
        }

        // A request outside the test host, whose body is the given JSON, or no body when it is null or empty.
        internal static HttpRequest JsonRequest(string body)
        {
            var bytes = Encoding.UTF8.GetBytes(body ?? string.Empty);

            var context = new DefaultHttpContext
            {
                Request =
                {
                    Body = new MemoryStream(bytes),
                    ContentLength = bytes.Length
                }
            };

            return context.Request;
        }

        internal static string ThingJson(string typeName, Guid id)
        {
            return $$"""{"@type":"{{typeName}}","@id":"{{id}}"}""";
        }

        internal static string Serialized(IReadOnlyList<IThing> things)
        {
            using var stream = new MemoryStream();

            new Serializer().Serialize(things, stream, new JsonWriterOptions());

            return Encoding.UTF8.GetString(stream.ToArray());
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

        internal static void VerifyFailureLogged(FakeLogger logger, string operationId, LogLevel level, string errorCode)
        {
            var records = logger.Collector.GetSnapshot();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(records, Has.Count.EqualTo(2));
                Assert.That(records[0].Level, Is.EqualTo(LogLevel.Information));
                Assert.That(records[0].Message, Does.StartWith($"{operationId} invoked"));
                Assert.That(records[1].Level, Is.EqualTo(level));
                Assert.That(records[1].Message, Does.StartWith($"{operationId} failed"));
                Assert.That(records[1].Message, Does.Contain(errorCode));
            }
        }

        // A request refused by routing never reaches the handler, so nothing is logged.
        internal static async Task VerifyRefusedAsync(HttpClient client, FakeLogger logger, HttpMethod method, string pathAndQuery, int statusCode, string descriptionPrefix)
        {
            logger.Collector.Clear();

            var invocation = await SendAsync(client, method, pathAndQuery);

            invocation.AssertError(statusCode, descriptionPrefix);

            Assert.That(logger.Collector.Count, Is.EqualTo(0));
        }

        // A request without the body its route expects is answered 400 without calling the operation.
        internal static async Task VerifyBodyMissingAsync(HttpClient client, FakeLogger logger, HttpMethod method, string pathAndQuery, string operationId)
        {
            logger.Collector.Clear();

            var invocation = await SendAsync(client, method, pathAndQuery);

            invocation.AssertError(StatusCodes.Status400BadRequest, $"{operationId}: The request carries no body");

            VerifyFailureLogged(logger, operationId, LogLevel.Warning, RequestBodyErrors.BodyMissingCode);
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

        internal void AssertPayload(int statusCode, IReadOnlyList<IThing> things)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.StatusCode, Is.EqualTo(statusCode));
                Assert.That(this.ContentType, Is.EqualTo(JsonResponseNegotiator.MediaType));
                Assert.That(this.Body, Is.EqualTo(Serialized(things)));
            }
        }

        internal void AssertNoContent()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.StatusCode, Is.EqualTo(StatusCodes.Status204NoContent));
                Assert.That(this.Body, Is.Empty);
            }
        }
    }
}
