// ------------------------------------------------------------------------------------------------
//  <copyright file="PostgreSqlContainerHost.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Testing
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using NUnit.Framework;

    using Testcontainers.PostgreSql;

    /// <summary>
    /// Starts the PostgreSQL container of the integration fixtures: the one PostgreSQL container start of the solution. The container runs the
    /// <c>postgres:18</c> image on the container engine that <c>DOCKER_HOST</c> names or, on Windows, on the first Docker or Podman named pipe that
    /// exists, with the server settings of its caller. When no container engine is available, <see cref="StartAsync"/> calls
    /// <see cref="Assert.Ignore(string)"/>, so that the fixtures depending on the container are ignored rather than failed.
    /// </summary>
    public sealed class PostgreSqlContainerHost : IAsyncDisposable
    {
        /// <summary>
        /// The image every integration fixture runs against.
        /// </summary>
        private const string Image = "postgres:18";

        /// <summary>
        /// The named pipes of the Windows container engines, in the order they are tried when <c>DOCKER_HOST</c> is not set.
        /// </summary>
        private static readonly string[] ContainerEngineEndpoints =
        [
            @"\\.\pipe\dockerDesktopLinuxEngine",
            @"\\.\pipe\docker_engine",
            @"\\.\pipe\podman-machine-default"
        ];

        /// <summary>
        /// Initializes a new instance of the <see cref="PostgreSqlContainerHost"/> class.
        /// </summary>
        /// <param name="serverSettings">
        /// The PostgreSQL server settings of the caller, each written <c>name=value</c> and passed to the server as a <c>-c</c> option, such as
        /// <c>max_locks_per_transaction=4096</c>; none for the defaults of the image.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="serverSettings"/> is null.</exception>
        /// <exception cref="ArgumentException">A server setting is null, empty or white space.</exception>
        public PostgreSqlContainerHost(params string[] serverSettings)
        {
            ArgumentNullException.ThrowIfNull(serverSettings);

            if (Array.Exists(serverSettings, string.IsNullOrWhiteSpace))
            {
                throw new ArgumentException("A PostgreSQL server setting cannot be null, empty or white space.", nameof(serverSettings));
            }

            this.ServerSettings = [.. serverSettings];
        }

        /// <summary>
        /// Gets the connection string of the started container, or <see langword="null"/> before <see cref="StartAsync"/> has started it.
        /// </summary>
        public string ConnectionString { get; private set; }

        /// <summary>
        /// Gets the PostgreSQL server settings of the caller.
        /// </summary>
        private IReadOnlyList<string> ServerSettings { get; }

        /// <summary>
        /// Gets or sets the container built by <see cref="StartAsync"/>, or <see langword="null"/> before it has been built.
        /// </summary>
        private PostgreSqlContainer Container { get; set; }

        /// <summary>
        /// Builds and starts the container and sets <see cref="ConnectionString"/>.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the start.</param>
        /// <returns>A task that completes when the container accepts connections.</returns>
        /// <exception cref="InvalidOperationException">The container has already been started.</exception>
        /// <exception cref="IgnoreException">
        /// No container engine is available, or the container cannot be built or started; thrown through <see cref="Assert.Ignore(string)"/>, so
        /// that the calling fixtures are ignored.
        /// </exception>
        /// <exception cref="OperationCanceledException">The start is canceled.</exception>
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            if (this.Container != null)
            {
                throw new InvalidOperationException("The PostgreSQL container has already been started.");
            }

            var builder = new PostgreSqlBuilder(Image);

            if (this.ServerSettings.Count > 0)
            {
                builder = builder.WithCommand([.. this.ServerSettings.SelectMany(setting => new[] { "-c", setting })]);
            }

            var endpoint = ResolveContainerEngineEndpoint();

            if (endpoint != null)
            {
                builder = builder.WithDockerEndpoint(endpoint);
            }

            try
            {
                this.Container = builder.Build();
                await this.Container.StartAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Assert.Ignore($"No container engine is available for the PostgreSQL integration tests: {exception.Message}");
            }

            this.ConnectionString = this.Container.GetConnectionString();
        }

        /// <summary>
        /// Stops and removes the container, when it has been built.
        /// </summary>
        /// <returns>A task that completes when the container is disposed.</returns>
        public async ValueTask DisposeAsync()
        {
            if (this.Container != null)
            {
                await this.Container.DisposeAsync();
            }
        }

        /// <summary>
        /// Resolves the endpoint of the container engine: the value of <c>DOCKER_HOST</c> when it is set, and otherwise, on Windows, the first
        /// named pipe of <see cref="ContainerEngineEndpoints"/> that exists.
        /// </summary>
        /// <returns>The endpoint, or <see langword="null"/> to let Testcontainers apply its own discovery.</returns>
        internal static string ResolveContainerEngineEndpoint()
        {
            var configuredHost = Environment.GetEnvironmentVariable("DOCKER_HOST");

            if (!string.IsNullOrWhiteSpace(configuredHost))
            {
                return configuredHost;
            }

            var pipe = OperatingSystem.IsWindows() ? Array.Find(ContainerEngineEndpoints, File.Exists) : null;

            return pipe == null ? null : $"npipe://./pipe/{Path.GetFileName(pipe)}";
        }
    }
}
