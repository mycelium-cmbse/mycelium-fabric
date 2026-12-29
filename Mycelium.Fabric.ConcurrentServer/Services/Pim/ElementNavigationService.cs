// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementNavigationService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Pim
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PIM;
    using SysML2.NET.PSM;

    using PocoElement = SysML2.NET.Core.POCO.Root.Elements.IElement;
    using PocoRelationship = SysML2.NET.Core.POCO.Root.Elements.IRelationship;

    /// <summary>
    /// The ElementNavigationService of Systems Modeling API and Services 1.0 §7.2.2, confined to the project of the request.
    /// </summary>
    public class ElementNavigationService : VersionedDataServiceBase, IElementNavigationService
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ElementNavigationService"/> class.
        /// </summary>
        /// <param name="databaseHandler">The <see cref="IDatabaseHandler"/> that manages the transaction of the request.</param>
        /// <param name="projectScope">The <see cref="IProjectScope"/> of the request.</param>
        /// <param name="projectRepository">The <see cref="IProjectRepository"/> of the projects.</param>
        /// <param name="commitRepository">The <see cref="ICommitRepository"/> that reads the commit the data is read at.</param>
        /// <param name="dataRepository">The <see cref="IDataRepository"/> the elements are read from.</param>
        /// <param name="versioningService">The <see cref="IProjectDataVersioningService"/> that verifies the commit belongs to the project.</param>
        /// <param name="elementGraphProvider">The <see cref="IElementGraphProvider"/> of the POCOs a read that selects on a derived value runs on.</param>
        /// <param name="permissionService">The <see cref="IPermissionService"/> that decides which operations the actor of the request may perform.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that records the warnings and failures of the operations.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public ElementNavigationService(IDatabaseHandler databaseHandler, IProjectScope projectScope, IProjectRepository projectRepository, ICommitRepository commitRepository,
            IDataRepository dataRepository,
            IProjectDataVersioningService versioningService, IElementGraphProvider elementGraphProvider, IPermissionService permissionService,
            ILogger<ElementNavigationService> logger)
            : base(databaseHandler, projectScope, projectRepository, commitRepository, dataRepository, versioningService, permissionService, logger)
        {
            this.ElementGraphProvider = elementGraphProvider ?? throw new ArgumentNullException(nameof(elementGraphProvider));
        }

        /// <summary>
        /// Gets the <see cref="IElementGraphProvider"/> of the POCOs a read that selects on a derived value runs on.
        /// </summary>
        private IElementGraphProvider ElementGraphProvider { get; }

        /// <summary>
        /// Gets an element as it stands at a commit of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="elementId">The identifier of the element.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The element, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<IElement>> GetElementByIdAsync(Guid projectId, Guid commitId, Guid elementId, CancellationToken cancellationToken) =>
            this.GetElementByIdAsync(projectId, commitId, elementId, true, cancellationToken);

        /// <summary>
        /// Gets an element as it stands at a commit of the project of the request or, unless excluded, at the first of its used commits that holds it.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="elementId">The identifier of the element.</param>
        /// <param name="excludeUsed">Whether the elements of the used commits are left out.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The element, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<IElement>> GetElementByIdAsync(Guid projectId, Guid commitId, Guid elementId, bool excludeUsed, CancellationToken cancellationToken)
        {
            return this.ReadAtCommitAsync(projectId, commitId, async transaction =>
            {
                var element = await this.DataRepository.ReadByIdAsync<IElement>(transaction, commitId, elementId, cancellationToken);

                if (excludeUsed || element is not { IsError: true, FirstError.Type: ErrorType.NotFound })
                {
                    return element;
                }

                var graph = await this.ElementGraphProvider.GetAsync(transaction, projectId, commitId, cancellationToken);

                if (graph.IsError)
                {
                    return graph.Errors;
                }

                if (!graph.Value.Holds(elementId))
                {
                    return element;
                }

                var used = await this.DataRepository.ReadPageByIdsAsync<IElement>(transaction, graph.Value.UsedCommitIds, [elementId], new QueryParameters(),
                    cancellationToken);

                if (used.IsError)
                {
                    return used.Errors;
                }

                return used.Value.Records.Count == 0 ? element : ErrorOrFactory.From(used.Value.Records[0]);
            }, cancellationToken);
        }

        /// <summary>
        /// Gets one page of the elements as they stand at a commit of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of elements, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<IElement>>> GetElementsAsync(Guid projectId, Guid commitId, QueryParameters queryParameters, CancellationToken cancellationToken) =>
            this.GetElementsAsync(projectId, commitId, true, queryParameters, cancellationToken);

        /// <summary>
        /// Gets one page of the elements at a commit of the project of the request and, unless excluded, of its used commits.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="excludeUsed">Whether the elements of the used commits are left out.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of elements, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<IElement>>> GetElementsAsync(Guid projectId, Guid commitId, bool excludeUsed, QueryParameters queryParameters,
            CancellationToken cancellationToken)
        {
            return this.ReadAtCommitAsync(projectId, commitId, transaction => excludeUsed
                ? this.DataRepository.ReadAsync<IElement>(transaction, commitId, queryParameters, cancellationToken)
                : this.ReadModelPageAsync<IElement>(transaction, projectId, commitId, graph => graph.ModelElements, queryParameters, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Gets one page of the relationships that relate to an element at a commit of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="elementId">The identifier of the related element.</param>
        /// <param name="direction">The end the element is related by.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of relationships, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<IRelationship>>> GetRelationshipsByRelatedElementAsync(Guid projectId, Guid commitId, Guid elementId, Direction direction,
            QueryParameters queryParameters, CancellationToken cancellationToken) =>
            this.GetRelationshipsByRelatedElementAsync(projectId, commitId, elementId, direction, true, queryParameters, cancellationToken);

        /// <summary>
        /// Gets one page of the relationships that relate to an element at a commit of the project of the request and, unless excluded, at its used commits.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="elementId">The identifier of the related element.</param>
        /// <param name="direction">The end the element is related by.</param>
        /// <param name="excludeUsed">Whether the relationships and related elements of the used commits are left out.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of relationships, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        /// <remarks>
        /// The ends are read from the <see cref="ElementGraph"/> of the commit, since an end redefined by a derived property is not stored; the used commits
        /// take part in computing them even when their relationships are excluded.
        /// </remarks>
        public Task<ErrorOr<PagedResult<IRelationship>>> GetRelationshipsByRelatedElementAsync(Guid projectId, Guid commitId, Guid elementId, Direction direction,
            bool excludeUsed, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            return this.ReadAtCommitAsync(projectId, commitId, async transaction =>
            {
                var element = await this.DataRepository.ReadByIdAsync<IElement>(transaction, commitId, elementId, cancellationToken);

                if (element.IsError && (excludeUsed || element.FirstError.Type != ErrorType.NotFound))
                {
                    return element.Errors;
                }

                var graph = await this.ElementGraphProvider.GetAsync(transaction, projectId, commitId, cancellationToken);

                if (graph.IsError)
                {
                    return graph.Errors;
                }

                if (element.IsError && !graph.Value.Holds(elementId))
                {
                    return element.Errors;
                }

                var candidates = excludeUsed ? graph.Value.CommitElements : graph.Value.ModelElements;

                List<Guid> relationshipIds =
                [
                    .. candidates.OfType<PocoRelationship>()
                        .Where(relationship => IsRelatedBy(relationship, elementId, direction))
                        .Select(relationship => relationship.Id)
                ];

                if (this.Logger.IsEnabled(LogLevel.Debug))
                {
                    this.Logger.LogDebug("{RelationshipCount} of the {ElementCount} elements at commit {CommitId} are relationships related to element {ElementId} as {Direction}",
                        relationshipIds.Count, candidates.Count(), commitId, elementId, direction);
                }

                return excludeUsed
                    ? await this.DataRepository.ReadPageByIdsAsync<IRelationship>(transaction, commitId, relationshipIds, queryParameters, cancellationToken)
                    : await this.DataRepository.ReadPageByIdsAsync<IRelationship>(transaction, [commitId, .. graph.Value.UsedCommitIds], relationshipIds, queryParameters,
                        cancellationToken);
            }, cancellationToken);
        }

        /// <summary>
        /// Gets one page of the elements no other element owns at a commit of the project of the request.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of root elements, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<IElement>>> GetRootElementsAsync(Guid projectId, Guid commitId, QueryParameters queryParameters, CancellationToken cancellationToken) =>
            this.GetRootElementsAsync(projectId, commitId, true, queryParameters, cancellationToken);

        /// <summary>
        /// Gets one page of the elements no other element owns at a commit of the project of the request and, unless excluded, at its used commits.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="excludeUsed">Whether the root elements of the used commits are left out.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of root elements, or the errors that prevented reading it.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="projectId"/> is not the project of the request.</exception>
        public Task<ErrorOr<PagedResult<IElement>>> GetRootElementsAsync(Guid projectId, Guid commitId, bool excludeUsed, QueryParameters queryParameters,
            CancellationToken cancellationToken)
        {
            return this.ReadAtCommitAsync(projectId, commitId, transaction => excludeUsed
                ? this.DataRepository.ReadRootElementsAsync(transaction, commitId, queryParameters, cancellationToken)
                : this.ReadModelPageAsync<IElement>(transaction, projectId, commitId, graph => graph.ModelElements.Where(IsRoot), queryParameters, cancellationToken),
                cancellationToken);
        }

        /// <summary>
        /// Tells whether an element heads an ownership tree: it has no owning relationship and, for a relationship, no owning related element (KerML 1.0 §7.2.2.1).
        /// </summary>
        /// <param name="element">The assembled element.</param>
        /// <returns><c>true</c> when no element owns <paramref name="element"/>.</returns>
        private static bool IsRoot(PocoElement element) => element.OwningRelationship == null && element is not PocoRelationship { OwningRelatedElement: not null };

        /// <summary>
        /// Tells whether a relationship relates to an element by the given end.
        /// </summary>
        /// <param name="relationship">The assembled relationship.</param>
        /// <param name="elementId">The identifier of the related element.</param>
        /// <param name="direction">The end the element is related by.</param>
        /// <returns><c>true</c> when the element is among the ends of <paramref name="relationship"/> that <paramref name="direction"/> selects.</returns>
        private static bool IsRelatedBy(PocoRelationship relationship, Guid elementId, Direction direction)
        {
            return direction switch
            {
                Direction.@out => relationship.Source.Exists(source => source?.Id == elementId),
                Direction.@in => relationship.Target.Exists(target => target?.Id == elementId),
                _ => relationship.Source.Exists(source => source?.Id == elementId) || relationship.Target.Exists(target => target?.Id == elementId)
            };
        }

        /// <summary>
        /// Reads one page of data of the complete model of a commit, each version read at the commit or at the first of its used commits that holds it.
        /// </summary>
        /// <typeparam name="TData">The type of data that is read.</typeparam>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="select">Selects the POCOs of the data among the <see cref="ElementGraph"/> of the commit.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of data, or the errors that prevented reading it.</returns>
        private async Task<ErrorOr<PagedResult<TData>>> ReadModelPageAsync<TData>(IDataStoreTransaction transaction, Guid projectId, Guid commitId,
            Func<ElementGraph, IEnumerable<PocoElement>> select, QueryParameters queryParameters, CancellationToken cancellationToken) where TData : class, IData
        {
            var graph = await this.ElementGraphProvider.GetAsync(transaction, projectId, commitId, cancellationToken);

            if (graph.IsError)
            {
                return graph.Errors;
            }

            return await this.DataRepository.ReadPageByIdsAsync<TData>(transaction, [commitId, .. graph.Value.UsedCommitIds],
                [.. select(graph.Value).Select(element => element.Id)], queryParameters, cancellationToken);
        }
    }
}
