// ------------------------------------------------------------------------------------------------
//  <copyright file="FunctionalDataApplicationFactory.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers
{
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.AspNetCore.TestHost;
    using Microsoft.Extensions.DependencyInjection;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Persistence;

    public class FunctionalDataApplicationFactory : WebApplicationFactory<ApiBase>
    {
        public FunctionalDataApplicationFactory()
        {
            this.Initializer.Setup(initializer => initializer.InitializeAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        public Mock<IFunctionalDataInitializer> Initializer { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // The connection string is never opened, since the initializer that would use it is mocked.
            builder.UseSetting($"ConnectionStrings:{FunctionalDataInitializer.ConnectionStringName}", "Host=localhost;Database=unused")
                .ConfigureTestServices(services => services.AddSingleton(this.Initializer.Object));
        }
    }
}
