// ------------------------------------------------------------------------------------------------
//  <copyright file="NegotiatedExceptionHandlerTestFixture.cs" company="Starion Group S.A.">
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
    using System.Threading;
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class NegotiatedExceptionHandlerTestFixture
    {
        private FakeLogger<NegotiatedExceptionHandler> logger;

        private NegotiatedExceptionHandler handler;

        [SetUp]
        public void SetUp()
        {
            this.logger = new FakeLogger<NegotiatedExceptionHandler>();

            this.handler = new NegotiatedExceptionHandler(this.logger);
        }

        private static DefaultHttpContext Context()
        {
            return new DefaultHttpContext
            {
                RequestServices = new ServiceCollection().AddSingleton<IResponseNegotiator>(new JsonResponseNegotiator(new Serializer())).BuildServiceProvider(),
                Request =
                {
                    Method = "POST",
                    Path = "/mycelium/projects"
                },
                Response =
                {
                    Body = new MemoryStream()
                }
            };
        }

        private static async Task<JsonElement> WrittenAsync(DefaultHttpContext context)
        {
            context.Response.Body.Seek(0, SeekOrigin.Begin);

            return (await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: context.RequestAborted)).RootElement;
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new NegotiatedExceptionHandler(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(new NegotiatedExceptionHandler(new FakeLogger<NegotiatedExceptionHandler>()), Is.Not.Null);
            }
        }

        [Test]
        public async Task VerifyTryHandleAsync()
        {
            var exception = new InvalidOperationException("the store is unreachable");

            await Assert.ThatAsync(async () => await this.handler.TryHandleAsync(null, exception, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            var context = Context();

            var handled = await this.handler.TryHandleAsync(context, exception, CancellationToken.None);

            var error = await WrittenAsync(context);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(handled, Is.True);
                Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status500InternalServerError));
                Assert.That(error.GetProperty("@type").GetString(), Is.EqualTo("Error"));

                // The cause is recorded in the log, not put on the wire.
                Assert.That(error.GetProperty("description").GetString(), Does.Not.Contain("the store is unreachable"));
                Assert.That(this.logger.Collector.Count, Is.EqualTo(1));
                Assert.That(this.logger.LatestRecord.Level, Is.EqualTo(LogLevel.Error));
                Assert.That(this.logger.LatestRecord.Exception, Is.SameAs(exception));
                Assert.That(this.logger.LatestRecord.Message, Does.Contain("Unrouted request"));
            }

            // A rejected request keeps its own status and is not an unexpected failure.
            context = Context();

            handled = await this.handler.TryHandleAsync(context, new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge),
                CancellationToken.None);

            error = await WrittenAsync(context);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(handled, Is.True);
                Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status413PayloadTooLarge));
                Assert.That(error.GetProperty("description").GetString(), Is.EqualTo("Payload Too Large: POST /mycelium/projects"));
            }

            // A client that has gone needs no answer.
            context = Context();

            using var aborted = new CancellationTokenSource();
            await aborted.CancelAsync();
            context.RequestAborted = aborted.Token;

            handled = await this.handler.TryHandleAsync(context, new OperationCanceledException(aborted.Token), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(handled, Is.True);
                Assert.That(context.Response.Body.Length, Is.EqualTo(0));
                Assert.That(this.logger.Collector.Count, Is.EqualTo(1));
            }
        }
    }
}
