// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    /// <summary>
    /// Gives the <see cref="ElementGraph"/> of a commit of the project of the request, once the commit is verified to belong to it.
    /// </summary>
    public class ElementGraphService : VersionedDataServiceBase, IElementGraphService
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ElementGraphService"/> class.
        /// </summary>
        /// <param name="databaseHandler">The <see cref="IDatabaseHandler"/> that manages the transaction of the request.</param>
        /// <param name="projectScope">The <see cref="IProjectScope"/> of the request.</param>
        /// <param name="projectRepository">The <see cref="IProjectRepository"/> of the projects.</param>
        /// <param name="commitRepository">The <see cref="ICommitRepository"/> that reads the commit the graph is assembled at.</param>
        /// <param name="dataRepository">The <see cref="IDataRepository"/> of the versioned data.</param>
        /// <param name="versioningService">The <see cref="IProjectDataVersioningService"/> of the project data.</param>
        /// <param name="elementGraphProvider">The <see cref="IElementGraphProvider"/> that assembles or caches the graph.</param>
        /// <param name="permissionService">The <see cref="IPermissionService"/> that decides which operations the actor of the request may perform.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that records the warnings and failures of the operations.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public ElementGraphService(IDatabaseHandler databaseHandler, IProjectScope projectScope, IProjectRepository projectRepository, ICommitRepository commitRepository,
            IDataRepository dataRepository, IProjectDataVersioningService versioningService, IElementGraphProvider elementGraphProvider, IPermissionService permissionService,
            ILogger<ElementGraphService> logger)
            : base(databaseHandler, projectScope, projectRepository, commitRepository, dataRepository, versioningService, permissionService, logger)
        {
            this.ElementGraphProvider = elementGraphProvider ?? throw new ArgumentNullException(nameof(elementGraphProvider));
        }

        /// <summary>
        /// Gets the <see cref="IElementGraphProvider"/> that assembles or caches the graph.
        /// </summary>
        private IElementGraphProvider ElementGraphProvider { get; }

        /// <summary>
        /// Gets the graph of a commit of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The graph, or the errors that prevented assembling it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<ElementGraph>> GetElementGraphAsync(Guid projectId, Guid commitId, CancellationToken cancellationToken)
        {
            return this.ReadAtCommitAsync(projectId, commitId, transaction => this.ElementGraphProvider.GetAsync(transaction, projectId, commitId, cancellationToken),
                cancellationToken);
        }
    }
}
