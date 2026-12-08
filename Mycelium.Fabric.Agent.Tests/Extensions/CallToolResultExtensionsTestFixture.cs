// ------------------------------------------------------------------------------------------------
//  <copyright file="CallToolResultExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Tests.Extensions
{
    using System;
    using System.Text.Json;

    using ModelContextProtocol;
    using ModelContextProtocol.Protocol;

    using Mycelium.Fabric.Agent.Extensions;
    using Mycelium.Fabric.Mcp.Tools;

    [TestFixture]
    public class CallToolResultExtensionsTestFixture
    {
        private static readonly string[] NotAReview = ["not", "a", "review"];

        [Test]
        public void VerifyToModelContent()
        {
            Assert.That(() => ((CallToolResult)null).ToModelContent(), Throws.TypeOf<ArgumentNullException>());

            var viewData = JsonSerializer.SerializeToElement(new { token = "the secret token of the view" });
            var withText = new CallToolResult
            {
                Content = [new TextContentBlock { Text = "The batch waits for the decision of the user." }, new TextContentBlock { Text = "Send no other batch." }],
                StructuredContent = viewData
            };
            var withoutText = new CallToolResult { Content = [], StructuredContent = viewData };
            var withLinkOnly = new CallToolResult { Content = [new ResourceLinkBlock { Uri = "file:///export/model.json", Name = "model.json" }] };
            var empty = new CallToolResult { Content = [] };

            var textContent = withText.ToModelContent();
            var structuredContent = withoutText.ToModelContent();
            var linkContent = withLinkOnly.ToModelContent();
            var emptyContent = empty.ToModelContent();

            // The LLM never reads an empty result: without text nor structured content, it reads the other blocks.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(textContent.Text, Is.EqualTo("The batch waits for the decision of the user.\nSend no other batch."));
                Assert.That(textContent.RawRepresentation, Is.SameAs(withText));
                Assert.That(structuredContent.Text, Does.Contain("the secret token of the view"));
                Assert.That(structuredContent.RawRepresentation, Is.SameAs(withoutText));
                Assert.That(linkContent.Text, Does.Contain("file:///export/model.json"));
                Assert.That(linkContent.RawRepresentation, Is.SameAs(withLinkOnly));
                Assert.That(emptyContent.Text, Is.EqualTo("[]"));
            }
        }

        [Test]
        public void VerifyIsRefusedBatch()
        {
            Assert.That(() => ((CallToolResult)null).IsRefusedBatch(), Throws.TypeOf<ArgumentNullException>());

            var refused = Review(BatchReviewStatus.Refused);
            var pending = Review(BatchReviewStatus.Pending);
            var applied = Review(BatchReviewStatus.Applied);
            var rejected = Review(BatchReviewStatus.Rejected);
            var otherView = new CallToolResult { Content = [], StructuredContent = JsonSerializer.SerializeToElement(NotAReview) };
            var withoutView = new CallToolResult { Content = [new TextContentBlock { Text = "Refused" }] };

            // Only a batch that Fabric has refused leaves the LLM something to do after its view.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(refused.IsRefusedBatch(), Is.True);
                Assert.That(pending.IsRefusedBatch(), Is.False);
                Assert.That(applied.IsRefusedBatch(), Is.False);
                Assert.That(rejected.IsRefusedBatch(), Is.False);
                Assert.That(otherView.IsRefusedBatch(), Is.False);
                Assert.That(withoutView.IsRefusedBatch(), Is.False);
            }
        }

        private static CallToolResult Review(BatchReviewStatus status)
        {
            return new CallToolResult
            {
                Content = [new TextContentBlock { Text = "The result for the AI assistant." }],
                StructuredContent = JsonSerializer.SerializeToElement(new BatchReview(status, "The message of the batch."), McpJsonUtilities.DefaultOptions)
            };
        }
    }
}
