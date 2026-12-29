// ------------------------------------------------------------------------------------------------
//  <copyright file="Ownership.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using SysML2.NET.Core.DTO.Root.Elements;

    /// <summary>
    /// One of the two ownerships an element takes part in, each the two ends of one association (KerML §8.3.2.1).
    /// </summary>
    public sealed class Ownership
    {
        /// <summary>
        /// The ownership of a relationship by its <c>owningRelatedElement</c>, which lists it in its <c>ownedRelationship</c>.
        /// </summary>
        public static readonly Ownership OwnedRelationship = new("ownedRelationship", "owningRelatedElement", owner => owner.OwnedRelationship,
            owned => owned is IRelationship, owned => (owned as IRelationship)?.OwningRelatedElement, (owned, ownerId) => ((IRelationship)owned).OwningRelatedElement = ownerId);

        /// <summary>
        /// The ownership of an element by its <c>owningRelationship</c>, which lists it in its <c>ownedRelatedElement</c>.
        /// </summary>
        public static readonly Ownership OwnedRelatedElement = new("ownedRelatedElement", "owningRelationship", owner => (owner as IRelationship)?.OwnedRelatedElement,
            _ => true, owned => owned.OwningRelationship, (owned, ownerId) => owned.OwningRelationship = ownerId);

        /// <summary>
        /// Initializes a new instance of the <see cref="Ownership"/> class.
        /// </summary>
        /// <param name="ownedName">The name of the end that lists the owned data.</param>
        /// <param name="ownerName">The name of the end that names the owner.</param>
        /// <param name="ownedOf">Gives the list of an owner, <c>null</c> when it cannot own in the ownership.</param>
        /// <param name="canBeOwned">Gives whether an element can be owned in the ownership.</param>
        /// <param name="ownerOf">Gives the owner an element names.</param>
        /// <param name="setOwner">Names the owner of an element that can be owned in the ownership.</param>
        private Ownership(string ownedName, string ownerName, Func<IElement, List<Guid>> ownedOf, Func<IElement, bool> canBeOwned, Func<IElement, Guid?> ownerOf,
            Action<IElement, Guid> setOwner)
        {
            this.OwnedName = ownedName;
            this.OwnerName = ownerName;
            this.OwnedOf = ownedOf;
            this.CanBeOwnedBy = canBeOwned;
            this.OwnerOf = ownerOf;
            this.SetOwnerOf = setOwner;
        }

        /// <summary>
        /// Gets both ownerships.
        /// </summary>
        public static IReadOnlyList<Ownership> All { get; } = [OwnedRelationship, OwnedRelatedElement];

        /// <summary>
        /// Gets the name of the end that lists the owned data.
        /// </summary>
        public string OwnedName { get; }

        /// <summary>
        /// Gets the name of the end that names the owner.
        /// </summary>
        public string OwnerName { get; }

        /// <summary>
        /// Gets the predicate of the elements that can be owned in the ownership.
        /// </summary>
        private Func<IElement, bool> CanBeOwnedBy { get; }

        /// <summary>
        /// Gets the accessor of the list of an owner.
        /// </summary>
        private Func<IElement, List<Guid>> OwnedOf { get; }

        /// <summary>
        /// Gets the accessor of the owner an element names.
        /// </summary>
        private Func<IElement, Guid?> OwnerOf { get; }

        /// <summary>
        /// Gets the setter of the owner of an element.
        /// </summary>
        private Action<IElement, Guid> SetOwnerOf { get; }

        /// <summary>
        /// Gives whether an element sets or changes its owner in either ownership, compared to its previous payload.
        /// </summary>
        /// <param name="previous">The previous payload of the element, or <c>null</c> when it is new.</param>
        /// <param name="element">The element.</param>
        /// <returns><c>true</c> when the element is new or names another owner than before.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="element"/> is <c>null</c>.</exception>
        public static bool ChangesOwner(IElement previous, IElement element)
        {
            ArgumentNullException.ThrowIfNull(element);

            return previous == null || All.Any(ownership => ownership.GetOwner(previous) != ownership.GetOwner(element));
        }

        /// <summary>
        /// Gives whether an element can be the owned end of the ownership.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <returns><c>true</c> when the element can name an owner in the ownership.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="element"/> is <c>null</c>.</exception>
        public bool CanBeOwned(IElement element)
        {
            ArgumentNullException.ThrowIfNull(element);

            return this.CanBeOwnedBy(element);
        }

        /// <summary>
        /// Gives the data an element owns in the ownership.
        /// </summary>
        /// <param name="owner">The element.</param>
        /// <returns>The list of the owned data, or <c>null</c> when the element cannot own in the ownership.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <c>null</c>.</exception>
        public List<Guid> GetOwned(IElement owner)
        {
            ArgumentNullException.ThrowIfNull(owner);

            return this.OwnedOf(owner);
        }

        /// <summary>
        /// Gives the owner an element names in the ownership.
        /// </summary>
        /// <param name="owned">The element.</param>
        /// <returns>The identifier of the owner, or <c>null</c> when the element names none.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="owned"/> is <c>null</c>.</exception>
        public Guid? GetOwner(IElement owned)
        {
            ArgumentNullException.ThrowIfNull(owned);

            return this.OwnerOf(owned);
        }

        /// <summary>
        /// Names the owner of an element in the ownership.
        /// </summary>
        /// <param name="owned">The element.</param>
        /// <param name="ownerId">The identifier of the owner.</param>
        /// <exception cref="ArgumentNullException"><paramref name="owned"/> is <c>null</c>.</exception>
        /// <exception cref="InvalidOperationException"><paramref name="owned"/> cannot be owned in the ownership.</exception>
        public void SetOwner(IElement owned, Guid ownerId)
        {
            ArgumentNullException.ThrowIfNull(owned);

            if (!this.CanBeOwnedBy(owned))
            {
                throw new InvalidOperationException($"The {owned.GetType().Name} {owned.Id} cannot be listed in an {this.OwnedName}.");
            }

            this.SetOwnerOf(owned, ownerId);
        }
    }
}
