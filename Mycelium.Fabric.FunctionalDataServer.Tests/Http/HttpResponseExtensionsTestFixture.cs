// ------------------------------------------------------------------------------------------------
//  <copyright file="HttpResponseExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Http
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class HttpResponseExtensionsTestFixture
    {
        [Test]
        public async Task VerifyNegotiateErrorAsync()
        {
            await Assert.ThatAsync(() => ((HttpResponse)null).NegotiateErrorAsync(StatusCodes.Status404NotFound, "missing"), Throws.TypeOf<ArgumentNullException>());

            var context = new DefaultHttpContext
            {
                RequestServices = new ServiceCollection().AddSingleton<IResponseNegotiator>(new JsonResponseNegotiator(new Serializer())).BuildServiceProvider(),
                Response =
                {
                    Body = new MemoryStream()
                }
            };

            await context.Response.NegotiateErrorAsync(StatusCodes.Status404NotFound, "getUser: no such user");

            context.Response.Body.Seek(0, SeekOrigin.Begin);

            var error = (await JsonDocument.ParseAsync(context.Response.Body)).RootElement;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status404NotFound));
                Assert.That(context.Response.ContentType, Is.EqualTo(JsonResponseNegotiator.MediaType));
                Assert.That(error.GetProperty("@type").GetString(), Is.EqualTo("Error"));
                Assert.That(error.GetProperty("description").GetString(), Is.EqualTo("getUser: no such user"));
            }
        }
    }
}
