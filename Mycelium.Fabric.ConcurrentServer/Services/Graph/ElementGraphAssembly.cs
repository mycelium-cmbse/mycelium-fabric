// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphAssembly.cs" company="Starion Group S.A.">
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

    using SysML2.NET.Core.POCO.Core.Types;
    using SysML2.NET.Dal;
    using SysML2.NET.Extensions.Core.DTO.References;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;
    using DtoRelationship = SysML2.NET.Core.DTO.Root.Elements.IRelationship;
    using PocoElement = SysML2.NET.Core.POCO.Root.Elements.IElement;

    /// <summary>
    /// Assembles the POCOs of a set of elements on top of POCOs already assembled, refusing a set whose derived values cannot be computed.
    /// </summary>
    internal static class ElementGraphAssembly
    {
        /// <summary>
        /// The longest chain of <c>ownedConjugator.originalType</c> accepted, within what the recursive <c>Type::specializes</c> computation can follow.
        /// </summary>
        internal const int MaxConjugationDepth = 1_000;

        /// <summary>
        /// Assembles the POCOs of elements, resolving the references that leave them against POCOs already assembled, which are left unchanged.
        /// </summary>
        /// <param name="scope">The description of where the elements stand, such as <c>commit {id}</c>, for the errors.</param>
        /// <param name="elements">The elements, each identity once, none held by <paramref name="resolved"/>.</param>
        /// <param name="resolved">The POCOs already assembled, whose conjugation chains are verified, by identity.</param>
        /// <returns>The POCOs of <paramref name="elements"/> and of those of <paramref name="resolved"/> they reference, by identity, or the error that prevents it.</returns>
        /// <remarks>
        /// The KerML operation <c>Type::specializes</c> follows <c>ownedConjugator.originalType</c> recursively, so a conjugation cycle and a chain longer
        /// than <see cref="MaxConjugationDepth"/> are refused here.
        /// </remarks>
        internal static ErrorOr<IReadOnlyDictionary<Guid, Lazy<PocoElement>>> Assemble(string scope, IReadOnlyCollection<DtoElement> elements,
            IReadOnlyDictionary<Guid, Lazy<PocoElement>> resolved)
        {
            HashSet<Guid> elementIds = [.. elements.Select(element => element.Id)];

            var missingOwned = elements.SelectMany(element => OwnedIds(element).Select(ownedId => (Owner: element.Id, OwnedId: ownedId)))
                .Where(owned => !elementIds.Contains(owned.OwnedId))
                .ToList();

            if (missingOwned.Count > 0)
            {
                return Error.Unexpected("elementGraph.ownedElementMissing",
                    $"Element {missingOwned[0].Owner} of {scope} owns {missingOwned[0].OwnedId}, which is not in {scope}; {missingOwned.Count} owned elements are missing.");
            }

            var references = elements.SelectMany(element => element.GetStoredReferences().Select(reference => (Holder: element.Id, Reference: reference))).ToList();
            var unresolved = references.Where(reference => !elementIds.Contains(reference.Reference.Target) && !resolved.ContainsKey(reference.Reference.Target)).ToList();

            if (unresolved.Count > 0)
            {
                return Error.Unexpected("elementGraph.referenceUnresolved",
                    $"Element {unresolved[0].Holder} of {scope} references {unresolved[0].Reference.Target} through '{unresolved[0].Reference.PropertyName}', which is "
                    + $"neither in {scope} nor in a commit it uses; {unresolved.Count} references are unresolved.");
            }

            var assembler = new Assembler();

            foreach (var target in references.Select(reference => reference.Reference.Target).Where(resolved.ContainsKey).Distinct())
            {
                assembler.Cache.TryAdd(target, resolved[target]);
            }

            try
            {
                assembler.Synchronize(elements);
            }
            catch (InvalidCastException exception)
            {
                return Error.Unexpected("elementGraph.referenceMistyped", $"The elements of {scope} reference an element of the wrong metaclass: {exception.Message}");
            }

            return VerifyConjugationChains(scope, elementIds.Select(elementId => assembler.Cache[elementId].Value).OfType<IType>())
                .Then(_ => (IReadOnlyDictionary<Guid, Lazy<PocoElement>>)assembler.Cache);
        }

        /// <summary>
        /// Verifies that the chains of <c>ownedConjugator.originalType</c> that start at types end, within <see cref="MaxConjugationDepth"/> types.
        /// </summary>
        /// <param name="scope">The description of where the types stand, for the errors.</param>
        /// <param name="types">The types the chains start at.</param>
        /// <returns>Success, or the error naming the cycle or the type that starts a chain too long.</returns>
        private static ErrorOr<Success> VerifyConjugationChains(string scope, IEnumerable<IType> types)
        {
            Dictionary<IType, int> depths = [];

            foreach (var type in types)
            {
                Dictionary<IType, int> positions = [];
                List<IType> chain = [];
                var current = type;

                while (current != null && !depths.ContainsKey(current))
                {
                    if (!positions.TryAdd(current, chain.Count))
                    {
                        return Error.Unexpected("elementGraph.conjugationCycle",
                            $"The conjugations of types {string.Join(", ", chain[positions[current]..].Select(cycleType => cycleType.Id))} of {scope} form a cycle.");
                    }

                    chain.Add(current);
                    current = current.ownedConjugator?.OriginalType;
                }

                var depth = current == null ? 0 : depths[current];

                for (var position = chain.Count - 1; position >= 0; position--)
                {
                    depths[chain[position]] = ++depth;
                }

                if (depth > MaxConjugationDepth)
                {
                    return Error.Unexpected("elementGraph.conjugationChainTooLong",
                        $"The conjugation chain that starts at type {type.Id} of {scope} is {depth} types long, more than the {MaxConjugationDepth} derived values can follow.");
                }
            }

            return Result.Success;
        }

        /// <summary>
        /// Gives the identifiers of the elements an element owns through a composite property.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <returns>Its owned relationships and, for a relationship, its owned related elements.</returns>
        private static IEnumerable<Guid> OwnedIds(DtoElement element) =>
            element is DtoRelationship relationship ? element.OwnedRelationship.Concat(relationship.OwnedRelatedElement) : element.OwnedRelationship;
    }
}
