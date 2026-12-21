// ------------------------------------------------------------------------------------------------
//  <copyright file="JsonResponseNegotiator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Carter;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Net.Http.Headers;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    /// <summary>
    /// Writes responses as the JSON of the Mycelium Functional Data Service interface control document, through the Mycelium <see cref="ISerializer"/>.
    /// </summary>
    /// <remarks>
    /// Also serves wildcard <c>Accept</c> entries, which Carter's reflection-based default would otherwise answer.
    /// </remarks>
    public class JsonResponseNegotiator : IResponseNegotiator
    {
        /// <summary>
        /// The JSON media type.
        /// </summary>
        public const string MediaType = "application/json";

        /// <summary>
        /// The options every response is written with.
        /// </summary>
        private static readonly JsonWriterOptions JsonWriterOptions = new() { Indented = false, SkipValidation = false };

        /// <summary>
        /// Initializes a new instance of the <see cref="JsonResponseNegotiator"/> class.
        /// </summary>
        /// <param name="serializer">The Mycelium JSON serializer.</param>
        /// <exception cref="ArgumentNullException"><paramref name="serializer"/> is null.</exception>
        public JsonResponseNegotiator(ISerializer serializer)
        {
            ArgumentNullException.ThrowIfNull(serializer);

            this.Serializer = serializer;
        }

        /// <summary>
        /// Gets the Mycelium JSON serializer.
        /// </summary>
        private ISerializer Serializer { get; }

        /// <summary>
        /// Asserts whether an <c>Accept</c> entry names or ranges over <see cref="MediaType"/>.
        /// </summary>
        /// <param name="accept">One <c>Accept</c> entry.</param>
        /// <returns>True when this negotiator serves the entry.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="accept"/> is null.</exception>
        [SuppressMessage("Minor Code Smell", "S2325:Methods and properties that don't access instance data should be static",
            Justification = "CanHandle implements IResponseNegotiator, which Carter calls on the registered instance, so it cannot be static.")]
        public bool CanHandle(MediaTypeHeaderValue accept)
        {
            ArgumentNullException.ThrowIfNull(accept);

            return accept.MatchesAllTypes
                   || (accept.MatchesAllSubTypes && accept.Type.Equals("application", StringComparison.OrdinalIgnoreCase))
                   || accept.MediaType.Equals(MediaType, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Writes an <see cref="Error"/>, a data transfer object, or a collection of data transfer objects.
        /// </summary>
        /// <typeparam name="T">The static type of the model.</typeparam>
        /// <param name="req">The request.</param>
        /// <param name="res">The response.</param>
        /// <param name="model">The model to write.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A <see cref="Task"/> that completes once the payload is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="res"/> or <paramref name="model"/> is null.</exception>
        /// <exception cref="NotSupportedException">The model is not a payload of the interface control document.</exception>
        public Task Handle<T>(HttpRequest req, HttpResponse res, T model, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(res);
            ArgumentNullException.ThrowIfNull(model);

            res.ContentType = MediaType;

            return model switch
            {
                Error error => WriteErrorAsync(error, res.Body, cancellationToken),
                IThing thing => WriteBufferedAsync(buffer => this.Serializer.Serialize(thing, buffer, JsonWriterOptions), res.Body, cancellationToken),
                IEnumerable<IThing> things => WriteBufferedAsync(buffer => this.Serializer.Serialize(things, buffer, JsonWriterOptions), res.Body, cancellationToken),
                _ => throw new NotSupportedException($"A {model.GetType().Name} is not a payload of the Functional Data Service.")
            };
        }

        /// <summary>
        /// Serializes a payload into a memory buffer, then copies the buffer to the response body asynchronously. The payload is buffered because the
        /// writer of the Mycelium <see cref="ISerializer"/> flushes its stream synchronously when it is disposed, and the response body refuses
        /// synchronous writes.
        /// </summary>
        /// <param name="serialize">The serialization of the payload into the buffer it is given.</param>
        /// <param name="stream">The response body the payload is written to.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A <see cref="Task"/> that completes once the payload is written.</returns>
        private static async Task WriteBufferedAsync(Action<Stream> serialize, Stream stream, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();

            serialize(buffer);

            buffer.Position = 0;

            await buffer.CopyToAsync(stream, cancellationToken);
        }

        /// <summary>
        /// Writes an <see cref="Error"/> as the <c>Error</c> schema of the interface control document: its <c>@type</c> and its <c>description</c>.
        /// </summary>
        /// <param name="error">The error to write.</param>
        /// <param name="stream">The stream the payload is written to.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A <see cref="Task"/> that completes once the payload is written.</returns>
        private static async Task WriteErrorAsync(Error error, Stream stream, CancellationToken cancellationToken)
        {
            await using var writer = new Utf8JsonWriter(stream, JsonWriterOptions);

            writer.WriteStartObject();
            writer.WriteString("@type", Error.TypeName);
            writer.WriteString("description", error.Description);
            writer.WriteEndObject();

            await writer.FlushAsync(cancellationToken);
        }
    }
}
