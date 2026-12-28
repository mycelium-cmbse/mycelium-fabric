// ------------------------------------------------------------------------------------------------
//  <copyright file="ServerProject.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Services
{
    using System;
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.Options;

    using ModelContextProtocol;

    using SysML2.NET.PSM;
    using SysML2.NET.PSM.DTO;
    using SysML2.NET.REST.Exceptions;

    // The package spells this namespace "SySML2", unlike its other namespaces.
    using SySML2.NET.REST;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;

    /// <summary>
    /// The project of a Systems Modeling API server on which the MCP server works, read with the <see cref="IPsmApiClient"/>
    /// of SysML2.NET. The default branch of the project is read once, its head at each call.
    /// </summary>
    public class ServerProject : IServerProject
    {
        /// <summary>
        /// The name of the <see cref="System.Net.Http.HttpClient"/> that addresses the server.
        /// </summary>
        public const string HttpClientName = "Mycelium.Fabric.Mcp.ServerProject";

        /// <summary>
        /// The <see cref="IPsmApiClient"/> that sends the requests to the server.
        /// </summary>
        private readonly IPsmApiClient client;

        /// <summary>
        /// The address of the server, written in the messages.
        /// </summary>
        private readonly Uri server;

        /// <summary>
        /// The <c>Id</c> of the project.
        /// </summary>
        private readonly Guid projectId;

        /// <summary>
        /// The <c>Id</c> of the default branch of the project, or <see cref="Guid.Empty"/> until it has been read.
        /// </summary>
        private Guid defaultBranchId;

        /// <summary>
        /// Initializes a new instance of the <see cref="ServerProject"/> class.
        /// </summary>
        /// <param name="client">The <see cref="IPsmApiClient"/> that sends the requests to the server.</param>
        /// <param name="options">The <see cref="ServerProjectOptions"/> that give the server and the project.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="client"/> or <paramref name="options"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">Thrown when the options give no server or no project.</exception>
        public ServerProject(IPsmApiClient client, IOptions<ServerProjectOptions> options)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(options);

            if (options.Value.Server == null || options.Value.Project == Guid.Empty)
            {
                throw new ArgumentException("The options must give the server and the project.", nameof(options));
            }

            this.client = client;
            this.server = options.Value.Server;
            this.projectId = options.Value.Project;
        }

        /// <summary>
        /// Gets the identifier of the head commit of the default branch of the project.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the request.</param>
        /// <returns>The <c>Id</c> of the head commit, or <see cref="Guid.Empty"/> when the branch has no commit yet.</returns>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or does not give the project, with a message for the AI assistant.
        /// </exception>
        public async Task<Guid> GetHeadCommitIdAsync(CancellationToken cancellationToken)
        {
            var branchId = await this.GetDefaultBranchIdAsync(cancellationToken);
            var branch = await this.RequestAsync(() => this.client.GetBranchesByProjectAndIdAsync(this.projectId, branchId, cancellationToken), cancellationToken);

            return branch.Head ?? Guid.Empty;
        }

        /// <summary>
        /// Creates a commit on the default branch of the project, all or nothing.
        /// </summary>
        /// <param name="commitRequest">The <see cref="CommitRequest"/> that describes the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the request.</param>
        /// <returns>The created <see cref="Commit"/>, whose previous commit is the head that it follows on the server.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="commitRequest"/> is <c>null</c>.</exception>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or refuses the commit, with a message for the AI assistant; nothing is then
        /// committed.
        /// </exception>
        public async Task<Commit> CommitAsync(CommitRequest commitRequest, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(commitRequest);

            var branchId = await this.GetDefaultBranchIdAsync(cancellationToken);

            return await this.RequestAsync(() => this.client.PostCommitByProjectAsync(this.projectId, commitRequest, branchId, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Gets the DTOs of all the elements of a commit of the project, following the pages of the answer.
        /// </summary>
        /// <param name="commitId">The <c>Id</c> of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the request.</param>
        /// <returns>The DTOs of the elements, every page of the answer included.</returns>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or does not give the elements, with a message for the AI assistant.
        /// </exception>
        public async Task<IReadOnlyList<DtoElement>> GetElementsAsync(Guid commitId, CancellationToken cancellationToken)
        {
            var elements = new List<DtoElement>();
            QueryParameters queryParameters = null;

            do
            {
                var parameters = queryParameters;
                var page = await this.RequestAsync(() => this.client.GetElementsByProjectCommitAsync(this.projectId, commitId, queryParameters: parameters, cancellationToken: cancellationToken), cancellationToken);

                elements.AddRange(page.Records ?? []);
                queryParameters = page.Next is { } next ? new QueryParameters { PageAfter = next } : null;
            }
            while (queryParameters != null);

            return elements;
        }

        /// <summary>
        /// Gets the identifier of the default branch of the project, read from the server the first time.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the request.</param>
        /// <returns>The <c>Id</c> of the default branch.</returns>
        /// <exception cref="McpException">Thrown when the server cannot be reached or does not give the project.</exception>
        private async Task<Guid> GetDefaultBranchIdAsync(CancellationToken cancellationToken)
        {
            if (this.defaultBranchId == Guid.Empty)
            {
                var project = await this.RequestAsync(() => this.client.GetProjectByIdAsync(this.projectId, cancellationToken), cancellationToken);
                this.defaultBranchId = project.DefaultBranch;
            }

            return this.defaultBranchId;
        }

        /// <summary>
        /// Sends a request to the server, and turns its failure into a message for the AI assistant.
        /// </summary>
        /// <typeparam name="T">The type of the answer.</typeparam>
        /// <param name="request">The request.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> of the request.</param>
        /// <returns>The answer of the server.</returns>
        /// <exception cref="McpException">Thrown when the server refuses the request or cannot be reached.</exception>
        private async Task<T> RequestAsync<T>(Func<Task<T>> request, CancellationToken cancellationToken)
        {
            try
            {
                return await request();
            }
            catch (PsmApiException exception)
            {
                var reason = exception.Error?.Description ?? exception.StatusCode.ToString();
                throw new McpException($"The server {this.server} has refused the request on the project {this.projectId}: {(int)exception.StatusCode} {reason}", exception);
            }
            catch (Exception exception) when (exception is HttpRequestException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw new McpException($"The server {this.server} cannot be reached ({exception.Message}). The model is read again at the next call: try again later.", exception);
            }
        }
    }
}
