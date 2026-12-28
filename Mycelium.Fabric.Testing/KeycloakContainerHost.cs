// ------------------------------------------------------------------------------------------------
//  <copyright file="KeycloakContainerHost.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using DotNet.Testcontainers.Containers;

    using NUnit.Framework;

    using Testcontainers.Keycloak;

    /// <summary>
    /// Starts the Keycloak container of the integration fixtures: the one Keycloak container start of the solution. The container imports the realm
    /// file of its caller, with the environment variables of its caller, on the container engine that <see cref="PostgreSqlContainerHost"/> uses. When
    /// no container engine creates the container, <see cref="StartAsync"/> calls <see cref="Assert.Ignore(string)"/>, so that the fixtures depending
    /// on the container are ignored rather than failed. A container that is created but does not start fails them.
    /// </summary>
    public sealed class KeycloakContainerHost : IAsyncDisposable
    {
        /// <summary>
        /// The image every integration fixture runs against.
        /// </summary>
        private const string Image = "quay.io/keycloak/keycloak:26.8.4";

        /// <summary>
        /// Initializes a new instance of the <see cref="KeycloakContainerHost"/> class.
        /// </summary>
        /// <param name="realmFilePath">The path of the realm file Keycloak imports when it starts.</param>
        /// <param name="environmentVariables">
        /// The environment variables of the container, name to value, such as those the placeholders of the realm file name; none for a realm file
        /// without placeholders.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="realmFilePath"/> or <paramref name="environmentVariables"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="realmFilePath"/> or the name of an environment variable is empty or white space.
        /// </exception>
        public KeycloakContainerHost(string realmFilePath, IReadOnlyDictionary<string, string> environmentVariables)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(realmFilePath);
            ArgumentNullException.ThrowIfNull(environmentVariables);

            if (environmentVariables.Keys.Any(string.IsNullOrWhiteSpace))
            {
                throw new ArgumentException("The name of an environment variable cannot be empty or white space.", nameof(environmentVariables));
            }

            this.RealmFilePath = realmFilePath;
            this.EnvironmentVariables = new Dictionary<string, string>(environmentVariables);
        }

        /// <summary>
        /// Gets the address of the started Keycloak, without a realm, or <see langword="null"/> before <see cref="StartAsync"/> has started it.
        /// </summary>
        public string BaseAddress { get; private set; }

        /// <summary>
        /// Gets the path of the realm file Keycloak imports.
        /// </summary>
        private string RealmFilePath { get; }

        /// <summary>
        /// Gets the environment variables of the container, which may hold secrets and are never printed.
        /// </summary>
        private IReadOnlyDictionary<string, string> EnvironmentVariables { get; }

        /// <summary>
        /// Gets or sets the container built by <see cref="StartAsync"/>, or <see langword="null"/> before it has been built.
        /// </summary>
        private KeycloakContainer Container { get; set; }

        /// <summary>
        /// Builds and starts the container and sets <see cref="BaseAddress"/>. When the container is created but does not start, for example because
        /// Keycloak refuses the realm file, the exception of the start is not caught, so that the calling fixtures fail.
        /// </summary>
        /// <param name="cancellationToken">The token canceling the start.</param>
        /// <returns>A task that completes when Keycloak reports that it is ready, which it does after the import of the realm.</returns>
        /// <exception cref="InvalidOperationException">The container has already been started.</exception>
        /// <exception cref="IgnoreException">
        /// The container was never created, because no container engine is available or the engine cannot create it; thrown through
        /// <see cref="Assert.Ignore(string)"/>, so that the calling fixtures are ignored.
        /// </exception>
        /// <exception cref="OperationCanceledException">The start is canceled.</exception>
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            if (this.Container != null)
            {
                throw new InvalidOperationException("The Keycloak container has already been started.");
            }

            var builder = new KeycloakBuilder(Image).WithRealm(this.RealmFilePath).WithEnvironment(this.EnvironmentVariables);
            var endpoint = PostgreSqlContainerHost.ResolveContainerEngineEndpoint();

            if (endpoint != null)
            {
                builder = builder.WithDockerEndpoint(endpoint);
            }

            try
            {
                this.Container = builder.Build();
                await this.Container.StartAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException && this.Container is null or { State: TestcontainersStates.Undefined })
            {
                Assert.Ignore($"No container engine is available for the Keycloak integration tests: {exception.Message}");
            }

            this.BaseAddress = this.Container.GetBaseAddress();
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
    }
}
