// ------------------------------------------------------------------------------------------------
//  <copyright file="IServerProject.cs" company="Starion Group S.A.">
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
    using System.Threading;
    using System.Threading.Tasks;

    using ModelContextProtocol;

    using SysML2.NET.PSM.DTO;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;

    /// <summary>
    /// The project of a Systems Modeling API server on which the MCP server works: the head of its default branch and the
    /// elements of a commit.
    /// </summary>
    public interface IServerProject
    {
        /// <summary>
        /// Gets the identifier of the head commit of the default branch of the project.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the request.</param>
        /// <returns>The <c>Id</c> of the head commit, or <see cref="Guid.Empty"/> when the branch has no commit yet.</returns>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or does not give the project, with a message for the AI assistant.
        /// </exception>
        Task<Guid> GetHeadCommitIdAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Gets the DTOs of all the elements of a commit of the project.
        /// </summary>
        /// <param name="commitId">The <c>Id</c> of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the request.</param>
        /// <returns>The DTOs of the elements, every page of the answer included.</returns>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or does not give the elements, with a message for the AI assistant.
        /// </exception>
        Task<IReadOnlyList<DtoElement>> GetElementsAsync(Guid commitId, CancellationToken cancellationToken);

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
        Task<Commit> CommitAsync(CommitRequest commitRequest, CancellationToken cancellationToken);
    }
}
