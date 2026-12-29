// ------------------------------------------------------------------------------------------------
//  <copyright file="IElementNavigationService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Pim
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PIM;
    using SysML2.NET.PSM;

    /// <summary>
    /// Extends the ElementNavigationService of Systems Modeling API and Services 1.0 §7.2.2 with the <c>excludeUsed</c> query parameter of its REST/HTTP
    /// endpoints, which tells whether the data of the project usages takes part in the result.
    /// </summary>
    public partial interface IElementNavigationService
    {
        /// <summary>
        /// Gets an element as it stands at a commit of the project of the request or, unless excluded, at one of its used commits.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="elementId">The identifier of the element.</param>
        /// <param name="excludeUsed">Whether the elements of the used commits are left out.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The element, or the errors that prevented reading it.</returns>
        Task<ErrorOr<IElement>> GetElementByIdAsync(Guid projectId, Guid commitId, Guid elementId, bool excludeUsed, CancellationToken cancellationToken);

        /// <summary>
        /// Gets one page of the elements at a commit of the project of the request and, unless excluded, of its used commits.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="excludeUsed">Whether the elements of the used commits are left out.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of elements, or the errors that prevented reading it.</returns>
        Task<ErrorOr<PagedResult<IElement>>> GetElementsAsync(Guid projectId, Guid commitId, bool excludeUsed, QueryParameters queryParameters,
            CancellationToken cancellationToken);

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
        Task<ErrorOr<PagedResult<IRelationship>>> GetRelationshipsByRelatedElementAsync(Guid projectId, Guid commitId, Guid elementId, Direction direction, bool excludeUsed,
            QueryParameters queryParameters, CancellationToken cancellationToken);

        /// <summary>
        /// Gets one page of the root elements at a commit of the project of the request and, unless excluded, of its used commits.
        /// </summary>
        /// <param name="projectId">The identifier of the project.</param>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="excludeUsed">Whether the root elements of the used commits are left out.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of root elements, or the errors that prevented reading it.</returns>
        Task<ErrorOr<PagedResult<IElement>>> GetRootElementsAsync(Guid projectId, Guid commitId, bool excludeUsed, QueryParameters queryParameters,
            CancellationToken cancellationToken);
    }
}
