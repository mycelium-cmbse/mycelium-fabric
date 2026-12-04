// ------------------------------------------------------------------------------------------------
//  <copyright file="IFabricToolbox.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Hypha
{
    using System.Threading;
    using System.Threading.Tasks;

    using ModelContextProtocol.Extensions.Apps;

    /// <summary>
    /// Gives the LLM the tools of the Fabric MCP server.
    /// </summary>
    public interface IFabricToolbox
    {
        /// <summary>
        /// Opens a session with the Fabric MCP server and lists the tools that the LLM may call.
        /// </summary>
        /// <param name="appCapability">
        /// The MCP Apps capability that the session gives the server, so that the server acts as for a client that shows the apps;
        /// <c>null</c> for a session without apps.
        /// </param>
        /// <param name="cancellationToken">Cancels the opening of the session.</param>
        /// <returns>The <see cref="FabricToolSession"/>, which the caller disposes once the answer is over.</returns>
        Task<FabricToolSession> OpenAsync(McpUiClientCapabilities appCapability, CancellationToken cancellationToken);
    }
}
