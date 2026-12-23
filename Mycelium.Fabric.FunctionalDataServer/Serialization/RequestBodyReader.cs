// ------------------------------------------------------------------------------------------------
//  <copyright file="RequestBodyReader.cs" company="Starion Group S.A.">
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
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Http.Features;

    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    /// <summary>
    /// Reads the JSON body of a request through the Mycelium <see cref="IDeSerializer"/>, as the objects, or the patch, that its route expects. It is
    /// stateless, so a single instance serves every request.
    /// </summary>
    public sealed class RequestBodyReader : IRequestBodyReader
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="RequestBodyReader"/> class.
        /// </summary>
        /// <param name="deSerializer">The Mycelium JSON deserializer.</param>
        /// <exception cref="ArgumentNullException"><paramref name="deSerializer"/> is null.</exception>
        public RequestBodyReader(IDeSerializer deSerializer)
        {
            this.DeSerializer = deSerializer ?? throw new ArgumentNullException(nameof(deSerializer));
        }

        /// <summary>
        /// Gets the Mycelium JSON deserializer.
        /// </summary>
        private IDeSerializer DeSerializer { get; }

        /// <summary>
        /// Reads a body that carries one object.
        /// </summary>
        /// <typeparam name="TThing">The class of the object the body is expected to carry; for <see cref="IThing"/>, any class.</typeparam>
        /// <param name="request">The <see cref="HttpRequest"/> whose body is read.</param>
        /// <returns>
        /// The object; a <see cref="RequestBodyErrors.BodyMissingCode"/> error when the request carries no body; or a
        /// <see cref="RequestBodyErrors.BodyInvalidCode"/> error when the body is not JSON objects of the Mycelium model, carries more or fewer than
        /// one, or carries one of another class.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
        public async Task<ErrorOr<TThing>> ReadThingAsync<TThing>(HttpRequest request) where TThing : class, IThing
        {
            var things = await this.ReadThingsAsync<TThing>(request);

            if (things.IsError)
            {
                return things.Errors;
            }

            return things.Value.Count == 1
                ? await ErrorOrFactory.FromAsync(things.Value[0])
                : RequestBodyErrors.BodyInvalid($"it carries {things.Value.Count} objects, where one is expected");
        }

        /// <summary>
        /// Reads a body that carries a list of objects.
        /// </summary>
        /// <typeparam name="TThing">The class of the objects the body is expected to carry; for <see cref="IThing"/>, any class.</typeparam>
        /// <param name="request">The <see cref="HttpRequest"/> whose body is read.</param>
        /// <returns>
        /// The objects, in body order; a <see cref="RequestBodyErrors.BodyMissingCode"/> error when the request carries no body; or a
        /// <see cref="RequestBodyErrors.BodyInvalidCode"/> error when the body is not JSON objects of the Mycelium model, or carries an object of
        /// another class.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
        public async Task<ErrorOr<IReadOnlyList<TThing>>> ReadThingsAsync<TThing>(HttpRequest request) where TThing : class, IThing
        {
            var things = await ReadAsync(request, this.DeSerializeAsync);

            if (things.IsError)
            {
                return things.Errors;
            }

            Guid[] otherIds = [.. things.Value.Where(thing => thing is not TThing).Select(thing => thing.Id)];

            return otherIds.Length == 0
                ? await ErrorOrFactory.FromAsync<IReadOnlyList<TThing>>([.. things.Value.Cast<TThing>()])
                : RequestBodyErrors.BodyInvalid($"the objects {string.Join(", ", otherIds)} are not of the class the route expects");
        }

        /// <summary>
        /// Reads a body that carries the patch of an object: a JSON object whose members replace those of the stored object.
        /// </summary>
        /// <typeparam name="TThing">The class of the object the patch updates.</typeparam>
        /// <param name="request">The <see cref="HttpRequest"/> whose body is read.</param>
        /// <returns>
        /// The patch; a <see cref="RequestBodyErrors.BodyMissingCode"/> error when the request carries no body; or a
        /// <see cref="RequestBodyErrors.BodyInvalidCode"/> error when the body is not JSON, repeats a member of an object, or is not a JSON object.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
        public Task<ErrorOr<ThingPatch<TThing>>> ReadPatchAsync<TThing>(HttpRequest request) where TThing : class, IThing
        {
            return ReadAsync(request, ParsePatchAsync<TThing>);
        }

        /// <summary>
        /// Tells whether a request carries a body, including a chunked one that declares no <c>Content-Length</c>.
        /// </summary>
        /// <param name="request">The <see cref="HttpRequest"/> inspected.</param>
        /// <returns><c>true</c> unless the request declares or is known to have no body.</returns>
        private static bool HasBody(HttpRequest request)
        {
            return request.ContentLength != 0 && request.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>() is not { CanHaveBody: false };
        }

        /// <summary>
        /// Reads the body of a request, translating the exceptions that the Mycelium deserializer and the JSON parser document for malformed input
        /// into a <see cref="RequestBodyErrors.BodyInvalidCode"/> error; every other exception propagates.
        /// </summary>
        /// <typeparam name="TResult">The type of the content read.</typeparam>
        /// <param name="request">The <see cref="HttpRequest"/> whose body is read.</param>
        /// <param name="read">The read of the body stream.</param>
        /// <returns>The content read, or the error that prevented reading it.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
        private static async Task<ErrorOr<TResult>> ReadAsync<TResult>(HttpRequest request, Func<Stream, CancellationToken, Task<ErrorOr<TResult>>> read)
        {
            ArgumentNullException.ThrowIfNull(request);

            if (!HasBody(request))
            {
                return RequestBodyErrors.BodyMissing();
            }

            try
            {
                return await read(request.Body, request.HttpContext.RequestAborted);
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException)
            {
                return RequestBodyErrors.BodyInvalid(exception.Message);
            }
        }

        /// <summary>
        /// Parses a body stream as the patch of an object. The parser refuses a repeated member, which it would otherwise accept and which would only
        /// fail when the members of the patch are first read.
        /// </summary>
        /// <typeparam name="TThing">The class of the object the patch updates.</typeparam>
        /// <param name="body">The body stream.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> of the request.</param>
        /// <returns>The patch, or a <see cref="RequestBodyErrors.BodyInvalidCode"/> error when the body is not a JSON object.</returns>
        /// <exception cref="JsonException">The body is not JSON, or an object it carries repeats a member.</exception>
        private static async Task<ErrorOr<ThingPatch<TThing>>> ParsePatchAsync<TThing>(Stream body, CancellationToken cancellationToken) where TThing : class, IThing
        {
            var documentOptions = new JsonDocumentOptions { AllowDuplicateProperties = false };

            return await JsonNode.ParseAsync(body, documentOptions: documentOptions, cancellationToken: cancellationToken) is JsonObject members
                ? await ErrorOrFactory.FromAsync(new ThingPatch<TThing>(members))
                : RequestBodyErrors.BodyInvalid("the patch must be a JSON object");
        }

        /// <summary>
        /// Deserializes a body stream as the objects of the Mycelium model it carries.
        /// </summary>
        /// <param name="body">The body stream.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> of the request.</param>
        /// <returns>The objects, in body order.</returns>
        /// <exception cref="JsonException">The body is not JSON objects of the Mycelium model.</exception>
        /// <exception cref="NotSupportedException">An object carries an <c>@type</c> that is not a class of the Mycelium model.</exception>
        private async Task<ErrorOr<IReadOnlyList<IThing>>> DeSerializeAsync(Stream body, CancellationToken cancellationToken)
        {
            var things = await this.DeSerializer.DeSerializeAsync(body, cancellationToken);

            return await ErrorOrFactory.FromAsync<IReadOnlyList<IThing>>([.. things]);
        }
    }
}
