// ------------------------------------------------------------------------------------------------
//  <copyright file="OperationErrors.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;

    using ErrorOr;

    /// <summary>
    /// The catalogue of the errors that the operations classes return themselves, rather than pass on from the service layer. The frame of
    /// <see cref="ApiBase"/> prefixes their description with the operation identifier.
    /// </summary>
    public static class OperationErrors
    {
        /// <summary>
        /// The code of the error of a request body that does not carry the objects the operation creates.
        /// </summary>
        public const string BodyInvalidCode = "operation.body.invalid";

        /// <summary>
        /// The code of the error of an operation that the server registers but does not implement yet.
        /// </summary>
        public const string NotImplementedCode = "operation.notImplemented";

        /// <summary>
        /// The code of the error of a request body whose owner reference names another object than the parent the route names.
        /// </summary>
        public const string OwnerMismatchCode = "operation.owner.mismatch";

        /// <summary>
        /// The code of the error of a route that names, as the parent of an object, another object than the one its owner reference names.
        /// </summary>
        public const string PartNotFoundCode = "operation.part.notFound";

        /// <summary>
        /// Gives the <see cref="ErrorType.Validation"/> error of a request body that does not carry the objects the operation creates, which is
        /// answered <c>400</c>.
        /// </summary>
        /// <param name="detail">The rule the body breaks, with the classes and the identifiers of the objects that break it.</param>
        /// <returns>The error, with the code <see cref="BodyInvalidCode"/>.</returns>
        public static Error BodyInvalid(string detail)
        {
            return Error.Validation(BodyInvalidCode, $"The request body does not carry the objects the operation creates: {detail}");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Unexpected"/> error of an operation that the server registers but does not implement yet, which is answered
        /// <c>500</c>.
        /// </summary>
        /// <returns>The error, with the code <see cref="NotImplementedCode"/>.</returns>
        public static Error NotImplemented()
        {
            return Error.Unexpected(NotImplementedCode, "the operation is registered but is not yet implemented by this server.");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Validation"/> error of a request body whose owner reference names another object than the parent the route
        /// names, which is answered <c>400</c>.
        /// </summary>
        /// <param name="partId">The identifier of the object the body carries.</param>
        /// <param name="ownerId">The identifier its owner reference names.</param>
        /// <param name="parentId">The identifier of the parent the route names.</param>
        /// <returns>The error, with the code <see cref="OwnerMismatchCode"/>.</returns>
        public static Error OwnerMismatch(Guid partId, Guid ownerId, Guid parentId)
        {
            return Error.Validation(OwnerMismatchCode, $"The object {partId} references the owner {ownerId}, where the route names the parent {parentId}");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.NotFound"/> error of a route that names, as the parent of an object, another object than the one its owner
        /// reference names, which is answered <c>404</c>.
        /// </summary>
        /// <param name="partId">The identifier of the object the route names.</param>
        /// <param name="parentId">The identifier of the parent the route names.</param>
        /// <returns>The error, with the code <see cref="PartNotFoundCode"/>.</returns>
        public static Error PartNotFound(Guid partId, Guid parentId)
        {
            return Error.NotFound(PartNotFoundCode, $"The object {partId} is not a part of the object {parentId}");
        }
    }
}
