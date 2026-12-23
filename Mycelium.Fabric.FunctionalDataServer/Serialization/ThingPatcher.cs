// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingPatcher.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;

    using ErrorOr;

    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    /// <summary>
    /// Applies the patch that a <c>PATCH</c> request carries to the stored object it updates, through the JSON of the Mycelium serializers, so that it
    /// names no class or property of the model: the stored object is serialized, the members of the patch replace those of the JSON object, and the
    /// result is deserialized. It is stateless, so a single instance serves every request.
    /// </summary>
    public sealed class ThingPatcher : IThingPatcher
    {
        /// <summary>
        /// The JSON member carrying the identifier of an object.
        /// </summary>
        private const string IdMember = "@id";

        /// <summary>
        /// The JSON member carrying the class of an object.
        /// </summary>
        private const string TypeMember = "@type";

        /// <summary>
        /// The options the stored object is serialized with.
        /// </summary>
        private static readonly JsonWriterOptions JsonWriterOptions = new() { Indented = false, SkipValidation = false };

        /// <summary>
        /// Initializes a new instance of the <see cref="ThingPatcher"/> class.
        /// </summary>
        /// <param name="serializer">The Mycelium JSON serializer.</param>
        /// <param name="deSerializer">The Mycelium JSON deserializer.</param>
        /// <exception cref="ArgumentNullException"><paramref name="serializer"/> or <paramref name="deSerializer"/> is null.</exception>
        public ThingPatcher(ISerializer serializer, IDeSerializer deSerializer)
        {
            this.Serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            this.DeSerializer = deSerializer ?? throw new ArgumentNullException(nameof(deSerializer));
        }

        /// <summary>
        /// Gets the Mycelium JSON serializer.
        /// </summary>
        private ISerializer Serializer { get; }

        /// <summary>
        /// Gets the Mycelium JSON deserializer.
        /// </summary>
        private IDeSerializer DeSerializer { get; }

        /// <summary>
        /// Applies a patch to a stored object: every member the patch carries replaces that of the stored object, and every member it omits keeps
        /// its stored value.
        /// </summary>
        /// <typeparam name="TThing">The class of the object the patch updates.</typeparam>
        /// <param name="stored">The stored object, which is not changed.</param>
        /// <param name="patch">The patch to apply.</param>
        /// <returns>
        /// The patched object, a new instance; a <see cref="RequestBodyErrors.PatchIdMismatchCode"/> error when the patch carries an <c>@id</c> other
        /// than the identifier of the stored object; a <see cref="RequestBodyErrors.PatchTypeMismatchCode"/> error when it carries an <c>@type</c>
        /// other than that of the stored object; or a <see cref="RequestBodyErrors.PatchInvalidCode"/> error when the patched JSON object is not an
        /// object of the Mycelium model.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="stored"/> or <paramref name="patch"/> is null.</exception>
        public ErrorOr<TThing> Apply<TThing>(TThing stored, ThingPatch<TThing> patch) where TThing : class, IThing
        {
            ArgumentNullException.ThrowIfNull(stored);
            ArgumentNullException.ThrowIfNull(patch);

            var document = this.Serialize(stored);
            var storedType = document[TypeMember].GetValue<string>();

            if (patch.Members.TryGetPropertyValue(IdMember, out var carriedId)
                && !(carriedId is JsonValue idValue && idValue.TryGetValue<string>(out var idText) && Guid.TryParse(idText, out var id) && id == stored.Id))
            {
                return RequestBodyErrors.PatchIdMismatch(stored.Id, Describe(carriedId));
            }

            if (patch.Members.TryGetPropertyValue(TypeMember, out var carriedType)
                && !(carriedType is JsonValue typeValue && typeValue.TryGetValue<string>(out var typeText) && typeText == storedType))
            {
                return RequestBodyErrors.PatchTypeMismatch(storedType, Describe(carriedType));
            }

            foreach (var (name, value) in patch.Members)
            {
                document[name] = value?.DeepClone();
            }

            try
            {
                return ErrorOrFactory.From((TThing)this.DeSerialize(document));
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException)
            {
                return RequestBodyErrors.PatchInvalid(storedType, stored.Id, exception.Message);
            }
        }

        /// <summary>
        /// Gives the JSON of a member that a patch carries, as an error describes it.
        /// </summary>
        /// <param name="member">The member, which is null for the JSON <c>null</c>.</param>
        /// <returns>The JSON text of the member.</returns>
        private static string Describe(JsonNode member)
        {
            return member?.ToJsonString() ?? "null";
        }

        /// <summary>
        /// Serializes an object as a JSON object, through the Mycelium serializer.
        /// </summary>
        /// <param name="thing">The object to serialize.</param>
        /// <returns>The JSON object.</returns>
        /// <exception cref="NotSupportedException">The class of <paramref name="thing"/> is not a class of the Mycelium model.</exception>
        private JsonObject Serialize(IThing thing)
        {
            using var stream = new MemoryStream();

            this.Serializer.Serialize(thing, stream, JsonWriterOptions);

            stream.Position = 0;

            return JsonNode.Parse(stream).AsObject();
        }

        /// <summary>
        /// Deserializes a JSON object as the object of the Mycelium model it describes, through the Mycelium deserializer.
        /// </summary>
        /// <param name="document">The JSON object.</param>
        /// <returns>The object.</returns>
        /// <exception cref="JsonException">The JSON object is not an object of the Mycelium model.</exception>
        /// <exception cref="NotSupportedException">The <c>@type</c> of the JSON object is not a class of the Mycelium model.</exception>
        private IThing DeSerialize(JsonObject document)
        {
            using var stream = new MemoryStream();

            using (var writer = new Utf8JsonWriter(stream, JsonWriterOptions))
            {
                document.WriteTo(writer);
            }

            stream.Position = 0;

            return this.DeSerializer.DeSerialize(stream).Single();
        }
    }
}
