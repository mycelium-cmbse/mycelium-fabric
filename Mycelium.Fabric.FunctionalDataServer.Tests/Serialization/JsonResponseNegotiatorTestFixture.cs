// ------------------------------------------------------------------------------------------------
//  <copyright file="JsonResponseNegotiatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Serialization
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Net.Http.Headers;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class JsonResponseNegotiatorTestFixture
    {
        private static readonly Guid Identifier = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private JsonResponseNegotiator negotiator;

        [SetUp]
        public void SetUp()
        {
            this.negotiator = new JsonResponseNegotiator(new Serializer());
        }

        private static HttpResponse Response()
        {
            var context = new DefaultHttpContext
            {
                Response =
                {
                    Body = new MemoryStream()
                }
            };

            return context.Response;
        }

        private static JsonElement Written(HttpResponse response)
        {
            response.Body.Seek(0, SeekOrigin.Begin);

            return JsonDocument.Parse(response.Body).RootElement;
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new JsonResponseNegotiator(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(new JsonResponseNegotiator(new Serializer()), Is.Not.Null);
            }
        }

        [Test]
        public void VerifyCanHandle()
        {
            Assert.That(() => this.negotiator.CanHandle(null), Throws.TypeOf<ArgumentNullException>());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.negotiator.CanHandle(MediaTypeHeaderValue.Parse("application/json")), Is.True);
                Assert.That(this.negotiator.CanHandle(MediaTypeHeaderValue.Parse("APPLICATION/JSON")), Is.True);
                Assert.That(this.negotiator.CanHandle(MediaTypeHeaderValue.Parse("application/json; charset=utf-8")), Is.True);
                Assert.That(this.negotiator.CanHandle(MediaTypeHeaderValue.Parse("*/*")), Is.True);
                Assert.That(this.negotiator.CanHandle(MediaTypeHeaderValue.Parse("application/*")), Is.True);
                Assert.That(this.negotiator.CanHandle(MediaTypeHeaderValue.Parse("application/xml")), Is.False);
                Assert.That(this.negotiator.CanHandle(MediaTypeHeaderValue.Parse("text/*")), Is.False);
            }
        }

        [Test]
        public async Task VerifyHandle()
        {
            using (Assert.EnterMultipleScope())
            {
                await Assert.ThatAsync(() => this.negotiator.Handle(null, null, new User(), CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                await Assert.ThatAsync(() => this.negotiator.Handle<User>(null, Response(), null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                await Assert.ThatAsync(() => this.negotiator.Handle(null, Response(), "not a payload of the service", CancellationToken.None), Throws.TypeOf<NotSupportedException>());
            }

            // An error is written as the Error schema of the interface control document.
            var response = Response();

            await this.negotiator.Handle(null, response, new Error { Description = "getUser: not found" }, CancellationToken.None);

            var error = Written(response);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.ContentType, Is.EqualTo(JsonResponseNegotiator.MediaType));
                Assert.That(error.GetProperty("@type").GetString(), Is.EqualTo("Error"));
                Assert.That(error.GetProperty("description").GetString(), Is.EqualTo("getUser: not found"));
            }

            // A data transfer object, alone or in a collection, reaches the Mycelium serializer.
            response = Response();

            await this.negotiator.Handle<IThing>(null, response, new User { Id = Identifier }, CancellationToken.None);

            var thing = Written(response);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(thing.GetProperty("@type").GetString(), Is.EqualTo("User"));
                Assert.That(thing.GetProperty("@id").GetGuid(), Is.EqualTo(Identifier));
            }

            response = Response();

            await this.negotiator.Handle<IReadOnlyList<IThing>>(null, response, [new User { Id = Identifier }], CancellationToken.None);

            var things = Written(response);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(things.ValueKind, Is.EqualTo(JsonValueKind.Array));
                Assert.That(things.GetArrayLength(), Is.EqualTo(1));
            }
        }
    }
}
