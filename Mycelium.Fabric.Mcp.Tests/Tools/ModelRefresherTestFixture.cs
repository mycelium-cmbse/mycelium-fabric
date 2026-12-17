// ------------------------------------------------------------------------------------------------
//  <copyright file="ModelRefresherTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Tests.Tools
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.DependencyInjection;

    using ModelContextProtocol;
    using ModelContextProtocol.Protocol;
    using ModelContextProtocol.Server;

    using Moq;

    using Mycelium.Fabric.Mcp.Services;
    using Mycelium.Fabric.Mcp.Tools;

    /// <summary>
    /// Suite of tests for the <see cref="ModelRefresher"/> class.
    /// </summary>
    [TestFixture]
    public class ModelRefresherTestFixture
    {
        [Test]
        public async Task VerifyRefreshModel()
        {
            Assert.That(() => ModelRefresher.RefreshModel(null), Throws.TypeOf<ArgumentNullException>());

            var result = new CallToolResult();
            var next = new Mock<McpRequestHandler<CallToolRequestParams, CallToolResult>>();
            next.Setup(handler => handler(It.IsAny<RequestContext<CallToolRequestParams>>(), It.IsAny<CancellationToken>())).Returns(new ValueTask<CallToolResult>(result));

            var modelProvider = new Mock<IModelProvider>();
            modelProvider.Setup(provider => provider.RefreshAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            await using var services = new ServiceCollection().AddSingleton(modelProvider.Object).BuildServiceProvider();

            var handler = ModelRefresher.RefreshModel(next.Object);

            var context = new RequestContext<CallToolRequestParams>(new Mock<McpServer>().Object, new JsonRpcRequest { Method = RequestMethods.ToolsCall }, new CallToolRequestParams { Name = "get_model_overview" })
            {
                Services = services
            };

            var refreshedResult = await handler(context, CancellationToken.None);

            // When the server cannot be reached, the tool is not called and the message goes to the AI assistant.
            modelProvider.Setup(provider => provider.RefreshAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new McpException("The server cannot be reached."));

            Assert.That(async () => await handler(context, CancellationToken.None), Throws.TypeOf<McpException>().With.Message.EqualTo("The server cannot be reached."));

            // Without services, the tool is called as it is.
            context.Services = null;
            var resultWithoutServices = await handler(context, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(refreshedResult, Is.SameAs(result));
                Assert.That(resultWithoutServices, Is.SameAs(result));
                modelProvider.Verify(provider => provider.RefreshAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
                next.Verify(nextHandler => nextHandler(context, CancellationToken.None), Times.Exactly(2));
            }
        }
    }
}
