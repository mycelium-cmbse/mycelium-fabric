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

    using ModelContextProtocol.Protocol;

    using Mycelium.Fabric.Agent.Extensions;

    [TestFixture]
    public class CallToolResultExtensionsTestFixture
    {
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
    }
}
