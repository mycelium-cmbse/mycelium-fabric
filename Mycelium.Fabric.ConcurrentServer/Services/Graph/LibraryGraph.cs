// ------------------------------------------------------------------------------------------------
//  <copyright file="LibraryGraph.cs" company="Starion Group S.A.">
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

    using ErrorOr;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;
    using PocoElement = SysML2.NET.Core.POCO.Root.Elements.IElement;

    /// <summary>
    /// The POCOs of the elements of used commits, layered on the graph of the commits they use and shared by the <see cref="ElementGraph"/>s of every
    /// commit that uses them.
    /// </summary>
    /// <remarks>
    /// A graph is assembled once and never changes afterwards, so its POCOs stay valid for every graph layered on it.
    /// </remarks>
    public sealed class LibraryGraph
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="LibraryGraph"/> class.
        /// </summary>
        /// <param name="commitIds">The identifiers of the commits the graph holds the elements of, in the order their elements take precedence.</param>
        /// <param name="elements">The POCOs of every layer, by identity.</param>
        /// <param name="ownElementIds">The identifiers of the elements assembled for the graph, those of the layers below excluded.</param>
        /// <param name="basis">The graph it is layered on, <c>null</c> for <see cref="Empty"/>.</param>
        private LibraryGraph(IReadOnlyList<Guid> commitIds, IReadOnlyDictionary<Guid, Lazy<PocoElement>> elements, IReadOnlyList<Guid> ownElementIds, LibraryGraph basis)
        {
            this.CommitIds = commitIds;
            this.Elements = elements;
            this.OwnElementIds = ownElementIds;
            this.Basis = basis;
        }

        /// <summary>
        /// Gets the graph of no used commit.
        /// </summary>
        public static LibraryGraph Empty { get; } = new([], new Dictionary<Guid, Lazy<PocoElement>>(), [], null);

        /// <summary>
        /// Gets the identifiers of the commits the graph holds the elements of, in the order their elements take precedence.
        /// </summary>
        public IReadOnlyList<Guid> CommitIds { get; }

        /// <summary>
        /// Gets the number of POCOs of every layer.
        /// </summary>
        public int ElementCount => this.Elements.Count;

        /// <summary>
        /// Gets the number of POCOs assembled for the graph, those of the layers below excluded, by which it is sized in the cache.
        /// </summary>
        public long Size => this.OwnElementIds.Count;

        /// <summary>
        /// Gets the graph it is layered on, <c>null</c> for <see cref="Empty"/>.
        /// </summary>
        internal LibraryGraph Basis { get; }

        /// <summary>
        /// Gets the POCOs of every layer, by identity.
        /// </summary>
        internal IReadOnlyDictionary<Guid, Lazy<PocoElement>> Elements { get; }

        /// <summary>
        /// Gets the identifiers of the elements assembled for the graph, those of the layers below excluded.
        /// </summary>
        internal IReadOnlyList<Guid> OwnElementIds { get; }

        /// <summary>
        /// Assembles the graph of used commits on top of the graph of the commits they use, which is left unchanged.
        /// </summary>
        /// <param name="commitIds">The identifiers of the used commits, in the order their elements take precedence.</param>
        /// <param name="elements">Every element of the used commits, in the order of <paramref name="commitIds"/>, none of which <paramref name="basis"/> holds.</param>
        /// <param name="basis">The <see cref="LibraryGraph"/> of the commits they use.</param>
        /// <returns>The graph, or the error naming why the elements cannot be assembled.</returns>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public static ErrorOr<LibraryGraph> Assemble(IReadOnlyList<Guid> commitIds, IEnumerable<DtoElement> elements, LibraryGraph basis)
        {
            ArgumentNullException.ThrowIfNull(commitIds);
            ArgumentNullException.ThrowIfNull(elements);
            ArgumentNullException.ThrowIfNull(basis);

            DtoElement[] distinctElements = [.. elements.DistinctBy(element => element.Id)];

            return ElementGraphAssembly.Assemble($"used commits {string.Join(", ", commitIds)}", distinctElements, basis.Elements)
                .Then(assembled =>
                {
                    var layered = new Dictionary<Guid, Lazy<PocoElement>>(basis.Elements);

                    foreach (var element in distinctElements)
                    {
                        layered[element.Id] = assembled[element.Id];
                    }

                    return new LibraryGraph([.. commitIds.Union(basis.CommitIds)], layered, [.. distinctElements.Select(element => element.Id)], basis);
                });
        }

        /// <summary>
        /// Combines graphs that hold no element in common into the graph of all their commits.
        /// </summary>
        /// <param name="graphs">The graphs, in the order their elements take precedence.</param>
        /// <returns>The covering graph when there is one, or else a graph that shares their POCOs.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="graphs"/> is <c>null</c>.</exception>
        public static LibraryGraph Combine(IReadOnlyCollection<LibraryGraph> graphs)
        {
            var covering = FindCovering(graphs);

            if (covering != null)
            {
                return covering;
            }

            var elements = new Dictionary<Guid, Lazy<PocoElement>>();

            foreach (var entry in graphs.SelectMany(graph => graph.Elements))
            {
                elements.TryAdd(entry.Key, entry.Value);
            }

            return new LibraryGraph([.. graphs.SelectMany(graph => graph.CommitIds).Distinct()], elements, [], Empty);
        }

        /// <summary>
        /// Finds the graph that already holds the commits of every other one.
        /// </summary>
        /// <param name="graphs">The graphs.</param>
        /// <returns>The covering graph, <see cref="Empty"/> when there are no graphs, or <c>null</c> when none covers the others.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="graphs"/> is <c>null</c>.</exception>
        public static LibraryGraph FindCovering(IReadOnlyCollection<LibraryGraph> graphs)
        {
            ArgumentNullException.ThrowIfNull(graphs);

            return graphs.Count == 0 ? Empty : graphs.FirstOrDefault(graph => graphs.All(other => other.CommitIds.All(graph.CommitIds.Contains)));
        }

        /// <summary>
        /// Tells whether the graph holds any of the given elements, which then cannot be layered on it.
        /// </summary>
        /// <param name="elements">The elements.</param>
        /// <returns><c>true</c> when the identity of one of <paramref name="elements"/> is in the graph.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="elements"/> is <c>null</c>.</exception>
        public bool HoldsAny(IEnumerable<DtoElement> elements)
        {
            ArgumentNullException.ThrowIfNull(elements);

            return elements.Any(element => this.Elements.ContainsKey(element.Id));
        }
    }
}
