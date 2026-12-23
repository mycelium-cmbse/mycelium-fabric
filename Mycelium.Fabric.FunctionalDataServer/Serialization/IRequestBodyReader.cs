// ------------------------------------------------------------------------------------------------
//  <copyright file="IRequestBodyReader.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using System.Collections.Generic;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// Reads the JSON body of a request as the objects, or the patch, that its route expects. A body that is missing or that is not that JSON is
    /// returned as a <see cref="RequestBodyErrors"/> validation error; the objects read are not validated.
    /// </summary>
    public interface IRequestBodyReader
    {
        /// <summary>
        /// Reads a body that carries one object.
        /// </summary>
        /// <typeparam name="TThing">The class of the object the body is expected to carry; for <see cref="IThing"/>, any class.</typeparam>
        /// <param name="request">The <see cref="HttpRequest"/> whose body is read.</param>
        /// <returns>The object, or the error that prevented reading it.</returns>
        Task<ErrorOr<TThing>> ReadThingAsync<TThing>(HttpRequest request) where TThing : class, IThing;

        /// <summary>
        /// Reads a body that carries a list of objects.
        /// </summary>
        /// <typeparam name="TThing">The class of the objects the body is expected to carry; for <see cref="IThing"/>, any class.</typeparam>
        /// <param name="request">The <see cref="HttpRequest"/> whose body is read.</param>
        /// <returns>The objects, in body order, or the error that prevented reading them.</returns>
        Task<ErrorOr<IReadOnlyList<TThing>>> ReadThingsAsync<TThing>(HttpRequest request) where TThing : class, IThing;

        /// <summary>
        /// Reads a body that carries the patch of an object: a JSON object whose members replace those of the stored object.
        /// </summary>
        /// <typeparam name="TThing">The class of the object the patch updates.</typeparam>
        /// <param name="request">The <see cref="HttpRequest"/> whose body is read.</param>
        /// <returns>The patch, or the error that prevented reading it.</returns>
        Task<ErrorOr<ThingPatch<TThing>>> ReadPatchAsync<TThing>(HttpRequest request) where TThing : class, IThing;
    }
}
