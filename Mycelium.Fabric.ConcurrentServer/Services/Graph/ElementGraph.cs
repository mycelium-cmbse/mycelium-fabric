// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraph.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;

    using ErrorOr;

    using SysML2.NET.Common;
    using SysML2.NET.Dal;
    using SysML2.NET.Extensions;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;
    using PocoElement = SysML2.NET.Core.POCO.Root.Elements.IElement;

    /// <summary>
    /// The POCOs of the elements of a commit, assembled with those of its used commits so that every derived value is computed on the complete model.
    /// </summary>
    public sealed class ElementGraph
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ElementGraph"/> class.
        /// </summary>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="elements">The assembled POCOs of the commit and of the used elements they reference, by identity.</param>
        /// <param name="commitElementIds">The identifiers of the elements of the commit.</param>
        /// <param name="usedCommitIds">The identifiers of the used commits, in the order their elements take precedence.</param>
        /// <param name="library">The <see cref="LibraryGraph"/> the graph is assembled on, empty when the used elements are among <paramref name="elements"/>.</param>
        private ElementGraph(Guid commitId, IReadOnlyDictionary<Guid, Lazy<PocoElement>> elements, IReadOnlyList<Guid> commitElementIds, IReadOnlyList<Guid> usedCommitIds,
            LibraryGraph library)
        {
            this.CommitId = commitId;
            this.Elements = elements;
            this.CommitElementIds = commitElementIds;
            this.UsedCommitIds = usedCommitIds;
            this.Library = library;
        }

        /// <summary>
        /// Gets the identifier of the commit.
        /// </summary>
        public Guid CommitId { get; }

        /// <summary>
        /// Gets the number of elements of the commit.
        /// </summary>
        public int CommitElementCount => this.CommitElementIds.Count;

        /// <summary>
        /// Gets the POCOs of the elements of the commit, those of its used commits excluded.
        /// </summary>
        public IEnumerable<PocoElement> CommitElements => this.CommitElementIds.Select(elementId => this.Elements[elementId].Value);

        /// <summary>
        /// Gets the POCOs of the complete model: the elements of the commit and those of its used commits that the commit does not hold a version of.
        /// </summary>
        public IEnumerable<PocoElement> ModelElements =>
            this.Elements.Values.Concat(this.Library.Elements.Where(entry => !this.Elements.ContainsKey(entry.Key)).Select(entry => entry.Value)).Select(element => element.Value);

        /// <summary>
        /// Gets the number of POCOs the graph holds besides those of a shared <see cref="LibraryGraph"/>, by which it is sized in the cache.
        /// </summary>
        public long Size => this.Elements.Count;

        /// <summary>
        /// Gets the identifiers of the used commits, in the order their elements take precedence.
        /// </summary>
        public IReadOnlyList<Guid> UsedCommitIds { get; }

        /// <summary>
        /// Gets the assembled POCOs of the commit and of the used elements they reference, by identity.
        /// </summary>
        private IReadOnlyDictionary<Guid, Lazy<PocoElement>> Elements { get; }

        /// <summary>
        /// Gets the identifiers of the elements of the commit.
        /// </summary>
        private IReadOnlyList<Guid> CommitElementIds { get; }

        /// <summary>
        /// Gets the <see cref="LibraryGraph"/> the graph is assembled on, empty when the used elements are assembled with the commit.
        /// </summary>
        private LibraryGraph Library { get; }

        /// <summary>
        /// Assembles the graph of a commit on top of the shared graph of its used commits, which is left unchanged.
        /// </summary>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="commitElements">Every element of the commit, none of which <paramref name="library"/> holds.</param>
        /// <param name="library">The <see cref="LibraryGraph"/> of the used commits.</param>
        /// <returns>The graph, or the error naming why the elements cannot be assembled.</returns>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public static ErrorOr<ElementGraph> Assemble(Guid commitId, IReadOnlyCollection<DtoElement> commitElements, LibraryGraph library)
        {
            ArgumentNullException.ThrowIfNull(commitElements);
            ArgumentNullException.ThrowIfNull(library);

            return ElementGraphAssembly.Assemble($"commit {commitId}", commitElements, library.Elements)
                .Then(elements => new ElementGraph(commitId, elements, [.. commitElements.Select(element => element.Id)], library.CommitIds, library));
        }

        /// <summary>
        /// Assembles the graph of a commit together with every element of its used commits, the version of the commit taking precedence.
        /// </summary>
        /// <param name="commitId">The identifier of the commit.</param>
        /// <param name="commitElements">Every element of the commit.</param>
        /// <param name="usedCommitIds">The identifiers of the used commits, in the order their elements take precedence.</param>
        /// <param name="usedElements">Every element of the used commits, in the order of <paramref name="usedCommitIds"/>.</param>
        /// <returns>The graph, or the error naming why the elements cannot be assembled.</returns>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public static ErrorOr<ElementGraph> Assemble(Guid commitId, IReadOnlyCollection<DtoElement> commitElements, IReadOnlyList<Guid> usedCommitIds,
            IEnumerable<DtoElement> usedElements)
        {
            ArgumentNullException.ThrowIfNull(commitElements);
            ArgumentNullException.ThrowIfNull(usedCommitIds);
            ArgumentNullException.ThrowIfNull(usedElements);

            return ElementGraphAssembly.Assemble($"commit {commitId}", [.. commitElements.Concat(usedElements).DistinctBy(element => element.Id)],
                    LibraryGraph.Empty.Elements)
                .Then(elements => new ElementGraph(commitId, elements, [.. commitElements.Select(element => element.Id)], usedCommitIds, LibraryGraph.Empty));
        }

        /// <summary>
        /// Gives the graph of a standard library commit as a view of its registered <see cref="LibraryGraph"/>, sharing its POCOs.
        /// </summary>
        /// <param name="library">The <see cref="LibraryGraph"/> of the library commit, assembled for that commit alone.</param>
        /// <returns>The graph, whose commit elements are those assembled for <paramref name="library"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="library"/> is <c>null</c>.</exception>
        public static ElementGraph FromLibrary(LibraryGraph library)
        {
            ArgumentNullException.ThrowIfNull(library);

            return new ElementGraph(library.CommitIds[0], library.Elements, library.OwnElementIds, library.Basis.CommitIds, library.Basis);
        }

        /// <summary>
        /// Tells whether an element is part of the complete model, held by the commit or by one of its used commits.
        /// </summary>
        /// <param name="elementId">The identifier of the element.</param>
        /// <returns><c>true</c> when the commit or one of its used commits holds the element.</returns>
        public bool Holds(Guid elementId) => this.Elements.ContainsKey(elementId) || this.Library.Elements.ContainsKey(elementId);

        /// <summary>
        /// Gives the elements of the complete model as DTOs that carry their derived properties, and any other data as is.
        /// </summary>
        /// <typeparam name="TData">The type of the data.</typeparam>
        /// <param name="data">The data, as read at the commit or at its used commits.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the computation between two elements.</param>
        /// <returns>The data in the same order, each element of the model replaced by the DTO built from its POCO.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled.</exception>
        public IReadOnlyList<TData> WithDerivedProperties<TData>(IEnumerable<TData> data, CancellationToken cancellationToken) where TData : class, IData
        {
            ArgumentNullException.ThrowIfNull(data);

            using var inheritance = InheritanceScope.Begin();
            List<TData> derived = [];

            foreach (var item in data)
            {
                cancellationToken.ThrowIfCancellationRequested();
                derived.Add(this.WithDerivedProperties(item));
            }

            return derived;
        }

        /// <summary>
        /// Gives an element of the complete model as a DTO that carries its derived properties, or any other data as is.
        /// </summary>
        /// <typeparam name="TData">The type of the data.</typeparam>
        /// <param name="data">The data, as read at the commit or at one of its used commits.</param>
        /// <returns>The DTO built from the POCO of <paramref name="data"/>, or <paramref name="data"/> when it is not an element of the model.</returns>
        /// <remarks>
        /// No logger is passed to <c>ToDto</c>, which would log each derived property the SDK does not compute yet; such a property is left unmapped.
        /// </remarks>
        private TData WithDerivedProperties<TData>(TData data) where TData : class, IData
        {
            return data is DtoElement element && (this.Elements.TryGetValue(element.Id, out var poco) || this.Library.Elements.TryGetValue(element.Id, out poco))
                ? (TData)(IData)poco.Value.ToDto(includeDerivedProperties: true)
                : data;
        }
    }
}
