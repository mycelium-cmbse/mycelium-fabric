// ------------------------------------------------------------------------------------------------
//  <copyright file="CascadeDeleteEffect.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Effects
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Deletes the ownership subtree of an element that a change deletes.
    /// </summary>
    /// <remarks>
    /// KerML 1.0 §8.3.2.1.2 and §8.3.2.1.3: a deleted element takes with it the elements it owns, through its owned relationships and their
    /// owned related elements.
    /// </remarks>
    public class CascadeDeleteEffect : IElementEffect<IElement>
    {
        /// <summary>
        /// Gets the <see cref="EffectPhase"/> the effect runs in.
        /// </summary>
        public EffectPhase Phase => EffectPhase.Deletion;

        /// <summary>
        /// Computes the deletion of every element that a deleted element owns, directly or transitively, at the previous commits.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the change.</param>
        /// <param name="element">The element, as it stands before the change when the change deletes it.</param>
        /// <param name="changeType">The <see cref="ChangeType"/> of the element in the change.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The deletions, none unless the change deletes the element, or a <see cref="ErrorType.Validation"/> error when the change creates or
        /// updates data whose owner is the element or one of the deletions.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="element"/> is <c>null</c>.</exception>
        /// <remarks>
        /// The subtree stops at data the change already versions: a deletion cascades on its own, and an update that gives the element an
        /// owner outside the subtree keeps it and what it owns.
        /// </remarks>
        public Task<ErrorOr<IReadOnlyList<DataVersion>>> ComputeAsync(IChangeContext context, IElement element, ChangeType changeType, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(element);

            var deletions = changeType == ChangeType.DELETED
                ? DeleteOwnedSubtree(context, element)
                : ErrorOrFactory.From<IReadOnlyList<DataVersion>>(Array.Empty<DataVersion>());

            return Task.FromResult(deletions);
        }

        /// <summary>
        /// Computes the deletion of the ownership subtree of a deleted element.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the change.</param>
        /// <param name="root">The deleted element, as it stands at the previous commits.</param>
        /// <returns>The deletions, or a <see cref="ErrorType.Validation"/> error naming the data of the change that a deleted element owns.</returns>
        private static ErrorOr<IReadOnlyList<DataVersion>> DeleteOwnedSubtree(IChangeContext context, IElement root)
        {
            var changedIds = context.Change.Select(version => version.Identity.Id).ToHashSet();
            var deletedIds = new HashSet<Guid> { root.Id };
            var owners = new Queue<IElement>([root]);
            List<DataVersion> deletions = [];

            while (owners.TryDequeue(out var owner))
            {
                foreach (var ownedId in OwnedIds(owner).Where(ownedId => !changedIds.Contains(ownedId)))
                {
                    if (context.PreviousState.GetValueOrDefault(ownedId) is not { Payload: IElement owned } previous || !deletedIds.Add(ownedId))
                    {
                        continue;
                    }

                    deletions.Add(new DataVersion { Identity = previous.Identity });
                    owners.Enqueue(owned);
                }
            }

            List<Guid> stillOwned = [.. context.Change.Where(version => IsOwnedByAny(version.Payload, deletedIds)).Select(version => version.Identity.Id)];

            if (stillOwned.Count == 0)
            {
                return deletions;
            }

            List<Guid> involved = [.. stillOwned, root.Id];

            return Error.Validation(DependentUpdatedError.Code, $"The change creates or updates {string.Join(", ", stillOwned)}, which the deletion of {root.Id} deletes.",
                new Dictionary<string, object> { [DependentUpdatedError.IdentitiesMetadataKey] = involved });
        }

        /// <summary>
        /// Gives whether data names one of the given elements as its owner, through the owning relationship of an element or the owning related
        /// element of a relationship.
        /// </summary>
        /// <param name="data">The data, <c>null</c> for a deletion.</param>
        /// <param name="ownerIds">The identifiers of the owners.</param>
        /// <returns>Whether one of the elements owns the data.</returns>
        private static bool IsOwnedByAny(IData data, HashSet<Guid> ownerIds)
        {
            return data is IElement element
                && (element.OwningRelationship is { } owningRelationship && ownerIds.Contains(owningRelationship)
                    || element is IRelationship { OwningRelatedElement: { } owningRelatedElement } && ownerIds.Contains(owningRelatedElement));
        }

        /// <summary>
        /// Gives the identifiers of the elements an element owns directly.
        /// </summary>
        /// <param name="owner">The owning element.</param>
        /// <returns>Its owned relationships and, for a relationship, its owned related elements.</returns>
        /// <remarks>
        /// KerML 1.0 §8.3.2.1.2 and §8.3.2.1.3: <c>Element::ownedRelationship</c> and <c>Relationship::ownedRelatedElement</c> are the composite ends
        /// of ownership.
        /// </remarks>
        private static IEnumerable<Guid> OwnedIds(IElement owner)
        {
            return owner is IRelationship relationship ? owner.OwnedRelationship.Concat(relationship.OwnedRelatedElement) : owner.OwnedRelationship;
        }
    }
}
