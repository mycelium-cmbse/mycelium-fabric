// ------------------------------------------------------------------------------------------------
//  <copyright file="ServerProjectOptions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Services
{
    using System;

    /// <summary>
    /// The settings of the project of a Systems Modeling API server on which the MCP server works, read from the
    /// <see cref="SectionName"/> section of the configuration of the host, for example
    /// <c>{ "FabricMcp": { "Server": "https://fabric.example.com/", "Project": "0193b8a2-5f4e-7c1d-9a3b-2e6f8d4c1a70" } }</c>.
    /// </summary>
    public class ServerProjectOptions
    {
        /// <summary>
        /// The name of the configuration section that holds these settings.
        /// </summary>
        public const string SectionName = "FabricMcp";

        /// <summary>
        /// Gets or sets the address of the server, for example <c>https://fabric.example.com/</c>.
        /// </summary>
        public Uri Server { get; set; }

        /// <summary>
        /// Gets or sets the identifier of the project.
        /// </summary>
        public Guid Project { get; set; }
    }
}
