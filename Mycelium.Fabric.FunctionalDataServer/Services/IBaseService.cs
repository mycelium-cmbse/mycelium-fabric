// ------------------------------------------------------------------------------------------------
//  <copyright file="IBaseService.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    /// <summary>
    /// Defines the Functional Data service operations of the objects of one concrete model class, from which every generated
    /// <c>I&lt;ConcreteClass&gt;Service</c> derives. It declares only the complete operations: the per-object steps of <see cref="IThingService"/>
    /// are not part of it.
    /// </summary>
    /// <typeparam name="TThing">The DTO interface of the concrete model class the service is for.</typeparam>
    [SuppressMessage("Major Code Smell", "S2326:Unused type parameters should be removed",
        Justification = "TThing names the concrete class the service is for, so that each generated I<ConcreteClass>Service is a distinct contract.")]
    public interface IBaseService<TThing> where TThing : class, IThing
    {
        /// <summary>
        /// Reads the object of the class of this service that has the specified identifier, with the referenced and contained objects that
        /// <paramref name="queryParameter"/> requests; the identifier of an object of another class is a missing identifier.
        /// </summary>
        /// <param name="id">The identifier of the object to read.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read; must not be null.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The requested object followed by the included objects, which can be of other classes; a not-found error naming the class kind and
        /// <paramref name="id"/> when no object of the class has it; or the errors of the read.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIdAsync(Guid id, QueryParameter queryParameter, CancellationToken cancellationToken);

        /// <summary>
        /// Reads the objects of the class of this service that have the specified identifiers, with the referenced and contained objects that
        /// <paramref name="queryParameter"/> requests. It serves the server's internal business: an identifier with no object of the class,
        /// including that of an object of another class, is logged as a warning and skipped.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to read.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read; must not be null.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The requested objects found followed by the included objects, which can be of other classes, or the errors of the read.</returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIdsAsync(IReadOnlyList<Guid> ids, QueryParameter queryParameter, CancellationToken cancellationToken);

        /// <summary>
        /// Reads every object of the concrete class, with the referenced and contained objects that <paramref name="queryParameter"/> requests.
        /// </summary>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read; must not be null.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The objects read, which can be of other classes, or the errors of the read.</returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> ReadAllAsync(QueryParameter queryParameter, CancellationToken cancellationToken);

        /// <summary>
        /// Reads every object of the concrete class whose searchable index has the specified value, with the referenced and contained objects
        /// that <paramref name="queryParameter"/> requests.
        /// </summary>
        /// <param name="indexName">The name of the searchable index.</param>
        /// <param name="value">The searched value.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read; must not be null.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The objects read, which can be of other classes, or the errors of the read.</returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> ReadByIndexAsync(string indexName, string value, QueryParameter queryParameter, CancellationToken cancellationToken);

        /// <summary>
        /// Creates the specified objects, which can be of different classes.
        /// </summary>
        /// <param name="things">The objects to create.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The objects created, which list in their collections stored through their opposite what the data store holds, or the errors of the
        /// creation.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken);

        /// <summary>
        /// Updates the specified objects, which can be of different classes.
        /// </summary>
        /// <param name="things">The new states of the objects, each identified by its <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The objects updated, which list in their collections stored through their opposite what the data store holds, or the errors of the
        /// update.
        /// </returns>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateAsync(IReadOnlyList<IThing> things, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes the objects that have the specified identifiers.
        /// </summary>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns><see cref="Deleted"/>, or the errors of the deletion.</returns>
        Task<ErrorOr<Deleted>> DeleteAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken);
    }
}
