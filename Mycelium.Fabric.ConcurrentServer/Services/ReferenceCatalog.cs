// ------------------------------------------------------------------------------------------------
//  <copyright file="ReferenceCatalog.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    using System;
    using System.Collections.Frozen;
    using System.Collections.Generic;
    using System.Linq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Extensions.Core.DTO.References;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// The <see cref="IReferenceCatalog"/> over the reference extensions generated for the SysML2.NET DTOs.
    /// </summary>
    public sealed class ReferenceCatalog : IReferenceCatalog
    {
        /// <summary>
        /// The name of the element end of an <see cref="ExternalRelationship"/>.
        /// </summary>
        private const string ElementEndName = "elementEnd";

        /// <summary>
        /// The name of the external data end of an <see cref="ExternalRelationship"/>.
        /// </summary>
        private const string ExternalDataEndName = "externalDataEnd";

        /// <summary>
        /// The name of the owning relationship of a relationship whose owner is its owning related element.
        /// </summary>
        private const string OwningRelationshipName = "owningRelationship";

        /// <summary>
        /// Gives the concrete metaclasses that are the named metaclass or specialize it.
        /// </summary>
        /// <param name="metaclassName">The name of the metaclass, as the <c>@type</c> of an element carries it.</param>
        /// <returns>The <see cref="ClassKind"/>s of the concrete metaclasses.</returns>
        /// <exception cref="ArgumentException"><paramref name="metaclassName"/> names no metaclass.</exception>
        public IReadOnlySet<ClassKind> ConcreteKindsOf(string metaclassName)
        {
            var concreteKinds = MetaclassCatalog.ConcreteKindsOf(metaclassName);

            return concreteKinds.Count > 0
                ? concreteKinds.Select(Enum.Parse<ClassKind>).ToFrozenSet()
                : throw new ArgumentException($"{metaclassName} names no metaclass.", nameof(metaclassName));
        }

        /// <summary>
        /// Describes a payload as its row in the head graph: its metaclass, its owner, whether it is a relationship or an end feature and its stored
        /// non-composite references.
        /// </summary>
        /// <param name="data">The payload.</param>
        /// <param name="versionId">The identifier of the version that carries the payload.</param>
        /// <returns>The <see cref="HeadElement"/>, without owner nor references when the payload is not an element.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
        /// <remarks>
        /// Both ends of an <see cref="ExternalRelationship"/> are required (Systems Modeling API and Services 1.0 §7.1.3), so it is described as going with either.
        /// </remarks>
        public HeadElement Describe(IData data, Guid versionId)
        {
            ArgumentNullException.ThrowIfNull(data);

            return data switch
            {
                ExternalRelationship external => DescribeExternalRelationship(external, versionId),
                IElement element => DescribeElement(element, versionId),
                _ => new HeadElement(data.Id, versionId, KindOf(data), null, false, false, false, [])
            };
        }

        /// <summary>
        /// Copies a payload without any reference to deleted data, a single-valued one becoming empty and a multi-valued one losing the deleted entries.
        /// </summary>
        /// <param name="data">The payload, left unchanged.</param>
        /// <param name="deletedIds">The identifiers of the deleted data identities.</param>
        /// <returns>The copy of an element, or the payload itself when it is an API record, whose references are all relationship ends.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="deletedIds"/> is <c>null</c>.</exception>
        public IData WithoutReferencesTo(IData data, ISet<Guid> deletedIds)
        {
            ArgumentNullException.ThrowIfNull(data);
            ArgumentNullException.ThrowIfNull(deletedIds);

            return data is IElement element ? element.WithoutReferencesTo(deletedIds) : data;
        }

        /// <summary>
        /// Describes an <see cref="ExternalRelationship"/>, whose ends are its references.
        /// </summary>
        /// <param name="external">The <see cref="ExternalRelationship"/>.</param>
        /// <param name="versionId">The identifier of the version that carries the payload.</param>
        /// <returns>The <see cref="HeadElement"/>.</returns>
        private static HeadElement DescribeExternalRelationship(ExternalRelationship external, Guid versionId)
        {
            List<HeadReference> ends =
            [
                .. new[] { (Name: ElementEndName, TargetId: external.ElementEnd), (Name: ExternalDataEndName, TargetId: external.ExternalDataEnd) }
                    .Where(end => end.TargetId != Guid.Empty)
                    .Select(end => new HeadReference(end.Name, end.TargetId, true))
            ];

            return new HeadElement(external.Id, versionId, ClassKind.ExternalRelationship, null, false, false, false, ends);
        }

        /// <summary>
        /// Describes an element.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <param name="versionId">The identifier of the version that carries the payload.</param>
        /// <returns>The <see cref="HeadElement"/>.</returns>
        /// <remarks>
        /// A relationship with both an owning related element and an owning relationship goes with either (KerML §7.2.2.1), so the one that is not its owner is
        /// described as an end.
        /// </remarks>
        private static HeadElement DescribeElement(IElement element, Guid versionId)
        {
            List<HeadReference> references =
            [
                .. element.GetStoredReferences().Select(reference => new HeadReference(reference.PropertyName, reference.Target, reference.IsRelationshipEnd))
            ];

            if (element is IRelationship { OwningRelatedElement: not null, OwningRelationship: { } owningRelationshipId })
            {
                references.Add(new HeadReference(OwningRelationshipName, owningRelationshipId, true, true));
            }

            var ownerId = element.GetOwner();

            return new HeadElement(element.Id, versionId, KindOf(element), ownerId, ownerId.HasValue && ownerId == element.OwningRelationship, element is IRelationship,
                element is IFeature { IsEnd: true }, references);
        }

        /// <summary>
        /// Gives the metaclass of a payload, whose type is named after it.
        /// </summary>
        /// <param name="data">The payload.</param>
        /// <returns>The <see cref="ClassKind"/>.</returns>
        private static ClassKind KindOf(IData data) => Enum.Parse<ClassKind>(data.GetType().Name);
    }
}
