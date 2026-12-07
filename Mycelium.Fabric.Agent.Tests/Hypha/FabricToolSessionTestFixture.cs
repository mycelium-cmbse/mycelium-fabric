// ------------------------------------------------------------------------------------------------
//  <copyright file="FabricToolSessionTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Tests.Hypha
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

    using Microsoft.Extensions.AI;

    using Moq;

    using Mycelium.Fabric.Agent.Hypha;

    [TestFixture]
    public class FabricToolSessionTestFixture
    {
        [Test]
        public async Task VerifyDisposeAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new FabricToolSession(null, null, new Dictionary<string, string>()), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new FabricToolSession(null, [], null), Throws.TypeOf<ArgumentNullException>());
            }

            await using (var sessionWithoutClient = new FabricToolSession(null, [], new Dictionary<string, string>()))
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(sessionWithoutClient.Tools, Is.Empty);
                    Assert.That(sessionWithoutClient.AppResourceUris, Is.Empty);
                }
            }

            var client = new Mock<IAsyncDisposable>();
            var tool = new Mock<AITool>();
            var appResourceUris = new Dictionary<string, string> { ["tool"] = "ui://fabric/app.html" };
            var session = new FabricToolSession(client.Object, [tool.Object], appResourceUris);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(session.Tools, Is.EqualTo([tool.Object]));
                Assert.That(session.AppResourceUris, Is.SameAs(appResourceUris));
            }

            await session.DisposeAsync();

            client.Verify(disposable => disposable.DisposeAsync(), Times.Once);
        }
    }
}
