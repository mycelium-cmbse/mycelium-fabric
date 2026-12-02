// ------------------------------------------------------------------------------------------------
//  <copyright file="DependentUpdatedError.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    /// <summary>
    /// Identifies the error that a change creates or updates data that the deletion of an element in the same change deletes.
    /// </summary>
    public static class DependentUpdatedError
    {
        /// <summary>
        /// The code of the error.
        /// </summary>
        public const string Code = "change.dependent.updated";

        /// <summary>
        /// The key of the metadata of the error that lists the data identities involved, as a list of <see cref="System.Guid"/>.
        /// </summary>
        public const string IdentitiesMetadataKey = "identities";
    }
}
