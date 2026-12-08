// ------------------------------------------------------------------------------------------------
//  <copyright file="Error.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Http
{
    /// <summary>
    /// The <c>Error</c> model of the Mycelium Functional Data Service interface control document, which every error response carries.
    /// </summary>
    /// <remarks>
    /// The interface control document reuses the <c>Error</c> schema of the OMG Systems Modeling API: an object typed <c>Error</c> by its <c>@type</c>,
    /// with a <c>description</c>. It is not a class of the Functional Data model, so it has no generated data transfer object.
    /// </remarks>
    public sealed class Error
    {
        /// <summary>
        /// The <c>@type</c> every error carries.
        /// </summary>
        public const string TypeName = "Error";

        /// <summary>
        /// Gets the description of the error.
        /// </summary>
        public string Description { get; init; }
    }
}
