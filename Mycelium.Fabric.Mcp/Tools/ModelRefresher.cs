// ------------------------------------------------------------------------------------------------
//  <copyright file="ModelRefresher.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Tools
{
    using System;

    using Microsoft.Extensions.DependencyInjection;

    using ModelContextProtocol;
    using ModelContextProtocol.Protocol;
    using ModelContextProtocol.Server;

    using Mycelium.Fabric.Mcp.Services;

    /// <summary>
    /// Has the model read again from the project of the server before a tool is called, when the head of its default branch
    /// has moved, so that every tool answers on the commits made elsewhere, for example in Bloom.
    /// </summary>
    public static class ModelRefresher
    {
        /// <summary>
        /// The filter of the calls of tools that has the <see cref="IModelProvider"/> read the model again before the tool is
        /// called. A model loaded from a file is not read again.
        /// </summary>
        /// <param name="next">The next handler of the calls of tools.</param>
        /// <returns>The handler that reads the model again, then calls <paramref name="next"/>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="next"/> is <c>null</c>.</exception>
        /// <remarks>
        /// When the server cannot be reached, the handler throws an <see cref="McpException"/>, whose message the SDK returns
        /// to the AI assistant as an error of the tool, and the tool is not called: the next call tries again.
        /// </remarks>
        public static McpRequestHandler<CallToolRequestParams, CallToolResult> RefreshModel(McpRequestHandler<CallToolRequestParams, CallToolResult> next)
        {
            ArgumentNullException.ThrowIfNull(next);

            return async (context, cancellationToken) =>
            {
                if (context.Services?.GetService<IModelProvider>() is { } modelProvider)
                {
                    await modelProvider.RefreshAsync(cancellationToken);
                }

                return await next(context, cancellationToken);
            };
        }
    }
}
