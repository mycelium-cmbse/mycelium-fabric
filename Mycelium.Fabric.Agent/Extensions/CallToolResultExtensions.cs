// ------------------------------------------------------------------------------------------------
//  <copyright file="CallToolResultExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Extensions
{
    using System;
    using System.Linq;
    using System.Text.Json;

    using Microsoft.Extensions.AI;

    using ModelContextProtocol;
    using ModelContextProtocol.Protocol;

    using Mycelium.Fabric.Mcp.Tools;

    /// <summary>
    /// Extension methods that give the LLM what it needs of the result of a tool of the Fabric MCP server.
    /// </summary>
    public static class CallToolResultExtensions
    {
        /// <param name="result">The <see cref="CallToolResult"/> of a tool, as the MCP server gave it.</param>
        extension(CallToolResult result)
        {
            /// <summary>
            /// Gives the text of the result, which the server writes for the AI assistant, and keeps the whole result, with the
            /// data of the views, as its raw representation, which the LLM never reads. A result without text gives its structured
            /// content, and a result without either gives its other blocks in JSON, so that the LLM never reads an empty result.
            /// </summary>
            /// <returns>The <see cref="TextContent"/>, whose <see cref="AIContent.RawRepresentation"/> is the whole result.</returns>
            /// <exception cref="ArgumentNullException">Thrown when the result is <c>null</c>.</exception>
            public TextContent ToModelContent()
            {
                ArgumentNullException.ThrowIfNull(result);

                var text = string.Join('\n', result.Content.OfType<TextContentBlock>().Select(block => block.Text));

                if (string.IsNullOrWhiteSpace(text))
                {
                    text = result.StructuredContent?.GetRawText() ?? JsonSerializer.Serialize(result.Content, McpJsonUtilities.DefaultOptions);
                }

                return new TextContent(text) { RawRepresentation = result };
            }

            /// <summary>
            /// Tells whether the result is a batch that Fabric has refused. Its view shows the problems of the batch, but nothing
            /// has been applied and the user has nothing to decide: the LLM still has to correct the batch and send it again.
            /// </summary>
            /// <returns>
            /// <c>true</c> when the structured content of the result is a <see cref="BatchReview"/> whose status is
            /// <see cref="BatchReviewStatus.Refused"/>.
            /// </returns>
            /// <exception cref="ArgumentNullException">Thrown when the result is <c>null</c>.</exception>
            public bool IsRefusedBatch()
            {
                ArgumentNullException.ThrowIfNull(result);

                // The name of the status in JSON, as the server writes the review for the view.
                var statusName = McpJsonUtilities.DefaultOptions.PropertyNamingPolicy?.ConvertName(nameof(BatchReview.Status)) ?? nameof(BatchReview.Status);

                return result.StructuredContent is { ValueKind: JsonValueKind.Object } review
                    && review.TryGetProperty(statusName, out var status)
                    && status.ValueKind == JsonValueKind.String
                    && status.GetString() == nameof(BatchReviewStatus.Refused);
            }
        }
    }
}
