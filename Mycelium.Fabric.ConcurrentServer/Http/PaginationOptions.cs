// ------------------------------------------------------------------------------------------------
//  <copyright file="PaginationOptions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Http
{
    /// <summary>
    /// The pagination settings of the REST/HTTP PSM, read from the <see cref="SectionName"/> section of the configuration of the host.
    /// </summary>
    public class PaginationOptions
    {
        /// <summary>
        /// The name of the configuration section that holds these settings.
        /// </summary>
        public const string SectionName = "Pagination";

        /// <summary>
        /// Gets or sets the number of records of a page whose request names no <c>page[size]</c>, which Systems Modeling API and Services 1.0
        /// §8.1.3 leaves to the provider; zero reads every record.
        /// </summary>
        public int DefaultPageSize { get; set; }
    }
}
