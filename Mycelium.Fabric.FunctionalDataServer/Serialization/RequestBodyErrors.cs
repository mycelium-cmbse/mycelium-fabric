// ------------------------------------------------------------------------------------------------
//  <copyright file="RequestBodyErrors.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using System;

    using ErrorOr;

    /// <summary>
    /// The catalogue of the errors that reading a request body or applying the patch it carries returns. Every one is a
    /// <see cref="ErrorType.Validation"/> error: the request is answered <c>400</c>.
    /// </summary>
    public static class RequestBodyErrors
    {
        /// <summary>
        /// The code of the error of a request that carries no body where the route expects one.
        /// </summary>
        public const string BodyMissingCode = "body.missing";

        /// <summary>
        /// The code of the error of a request body that is not the JSON the route expects.
        /// </summary>
        public const string BodyInvalidCode = "body.invalid";

        /// <summary>
        /// The code of the error of a patch whose <c>@id</c> is not the identifier of the stored object.
        /// </summary>
        public const string PatchIdMismatchCode = "patch.id.mismatch";

        /// <summary>
        /// The code of the error of a patch whose <c>@type</c> is not the type of the stored object.
        /// </summary>
        public const string PatchTypeMismatchCode = "patch.type.mismatch";

        /// <summary>
        /// The code of the error of a patch whose members, applied to the stored object, do not make an object that can be read.
        /// </summary>
        public const string PatchInvalidCode = "patch.invalid";

        /// <summary>
        /// Gives the error of a request that carries no body where the route expects one.
        /// </summary>
        /// <returns>The error, with the code <see cref="BodyMissingCode"/>.</returns>
        public static Error BodyMissing()
        {
            return Error.Validation(BodyMissingCode, "The request carries no body");
        }

        /// <summary>
        /// Gives the error of a request body that is not the JSON the route expects.
        /// </summary>
        /// <param name="detail">What is wrong with the body.</param>
        /// <returns>The error, with the code <see cref="BodyInvalidCode"/>.</returns>
        public static Error BodyInvalid(string detail)
        {
            return Error.Validation(BodyInvalidCode, $"The request body is not the JSON the route expects: {detail}");
        }

        /// <summary>
        /// Gives the error of a patch whose <c>@id</c> is not the identifier of the stored object.
        /// </summary>
        /// <param name="storedId">The identifier of the stored object.</param>
        /// <param name="carriedId">The JSON of the <c>@id</c> the patch carries.</param>
        /// <returns>The error, with the code <see cref="PatchIdMismatchCode"/>.</returns>
        public static Error PatchIdMismatch(Guid storedId, string carriedId)
        {
            return Error.Validation(PatchIdMismatchCode, $"The patch carries the @id {carriedId}, which is not the identifier {storedId} of the object it updates");
        }

        /// <summary>
        /// Gives the error of a patch whose <c>@type</c> is not the type of the stored object.
        /// </summary>
        /// <param name="storedType">The <c>@type</c> of the stored object.</param>
        /// <param name="carriedType">The JSON of the <c>@type</c> the patch carries.</param>
        /// <returns>The error, with the code <see cref="PatchTypeMismatchCode"/>.</returns>
        public static Error PatchTypeMismatch(string storedType, string carriedType)
        {
            return Error.Validation(PatchTypeMismatchCode, $"The patch carries the @type {carriedType}, which is not the type {storedType} of the object it updates");
        }

        /// <summary>
        /// Gives the error of a patch whose members, applied to the stored object, do not make an object that can be read.
        /// </summary>
        /// <param name="storedType">The <c>@type</c> of the stored object.</param>
        /// <param name="storedId">The identifier of the stored object.</param>
        /// <param name="detail">What prevents reading the patched object.</param>
        /// <returns>The error, with the code <see cref="PatchInvalidCode"/>.</returns>
        public static Error PatchInvalid(string storedType, Guid storedId, string detail)
        {
            return Error.Validation(PatchInvalidCode, $"The patch of {storedType} {storedId} does not make an object that can be read: {detail}");
        }
    }
}
