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
    using System.Collections;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Decorators;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// The <see cref="IReferenceCatalog"/> that reads the <see cref="PropertyAttribute"/> metadata of the SysML2.NET DTOs, once per metaclass.
    /// </summary>
    /// <remarks>
    /// A property is a relationship end when its redefinition and subsetting chain reaches <c>Relationship::relatedElement</c>, <c>source</c> or <c>target</c>.
    /// </remarks>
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
        /// The <see cref="object.MemberwiseClone"/> method that copies a payload.
        /// </summary>
        private static readonly MethodInfo CloneMethod = typeof(object).GetMethod(nameof(MemberwiseClone), BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>
        /// The xmi identifiers of <c>Relationship::relatedElement</c>, <c>source</c> and <c>target</c>.
        /// </summary>
        private static readonly HashSet<string> RelatedElementIds =
        [
            .. new[] { nameof(IRelationship.relatedElement), nameof(IRelationship.Source), nameof(IRelationship.Target) }
                .Select(name => typeof(IRelationship).GetProperty(name).GetCustomAttribute<PropertyAttribute>().XmiId)
        ];

        /// <summary>
        /// Gets the metadata read so far, by DTO type.
        /// </summary>
        private ConcurrentDictionary<Type, Metaclass> Metaclasses { get; } = new();

        /// <summary>
        /// Describes a payload as its row in the head graph: its owner, whether it is a relationship and its stored non-composite references.
        /// </summary>
        /// <param name="data">The payload.</param>
        /// <param name="versionId">The identifier of the version that carries the payload.</param>
        /// <returns>The <see cref="HeadElement"/>, without owner nor references when the payload is not an element.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
        /// <remarks>
        /// The owner is <c>owningRelationship</c>, then <c>owningRelatedElement</c> for a relationship, as the head graph is loaded from the store. Both ends of
        /// an <see cref="ExternalRelationship"/> are required (Systems Modeling API and Services 1.0 §7.1.3), so it is described as going with either.
        /// </remarks>
        public HeadElement Describe(IData data, Guid versionId)
        {
            ArgumentNullException.ThrowIfNull(data);

            if (data is ExternalRelationship external)
            {
                List<HeadReference> ends =
                [
                    .. new[] { (Name: ElementEndName, TargetId: external.ElementEnd), (Name: ExternalDataEndName, TargetId: external.ExternalDataEnd) }
                        .Where(end => end.TargetId != Guid.Empty)
                        .Select(end => new HeadReference(end.Name, end.TargetId, true))
                ];

                return new HeadElement(data.Id, versionId, null, false, ends);
            }

            if (data is not IElement element)
            {
                return new HeadElement(data.Id, versionId, null, false, []);
            }

            var relationship = element as IRelationship;
            var metaclass = this.Metaclasses.GetOrAdd(data.GetType(), ReadMetaclass);

            List<HeadReference> references =
            [
                .. metaclass.References.SelectMany(reference => Targets(reference.Property, data).Select(targetId => new HeadReference(reference.Name, targetId, reference.IsEnd)))
            ];

            return new HeadElement(data.Id, versionId, element.OwningRelationship ?? relationship?.OwningRelatedElement, relationship != null, references);
        }

        /// <summary>
        /// Copies a payload without any reference to deleted data, a single-valued one becoming empty and a multi-valued one losing the deleted entries.
        /// </summary>
        /// <param name="data">The payload, left unchanged.</param>
        /// <param name="deletedIds">The identifiers of the deleted data identities.</param>
        /// <returns>The copy of the payload.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="deletedIds"/> is <c>null</c>.</exception>
        public IData WithoutReferencesTo(IData data, IReadOnlySet<Guid> deletedIds)
        {
            ArgumentNullException.ThrowIfNull(data);
            ArgumentNullException.ThrowIfNull(deletedIds);

            var metaclass = this.Metaclasses.GetOrAdd(data.GetType(), ReadMetaclass);
            var copy = (IData)CloneMethod.Invoke(data, null);

            foreach (var (list, items) in metaclass.Lists.Select(list => (list, items: list.GetValue(data))).Where(entry => entry.items != null))
            {
                list.SetValue(copy, Activator.CreateInstance(list.PropertyType, items));
            }

            foreach (var property in metaclass.Identifiers)
            {
                switch (property.GetValue(copy))
                {
                    case List<Guid> targets:
                        targets.RemoveAll(deletedIds.Contains);
                        break;
                    case Guid targetId when deletedIds.Contains(targetId):
                        property.SetValue(copy, property.PropertyType == typeof(Guid) ? Guid.Empty : null);
                        break;
                }
            }

            return copy;
        }

        /// <summary>
        /// Reads the reference metadata of a DTO type.
        /// </summary>
        /// <param name="type">The DTO type.</param>
        /// <returns>The <see cref="Metaclass"/>.</returns>
        private static Metaclass ReadMetaclass(Type type)
        {
            var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            var parents = properties.Concat(type.GetInterfaces().SelectMany(contract => contract.GetProperties()))
                .Select(property => (Property: property.GetCustomAttribute<PropertyAttribute>(), Parents: ParentIds(property)))
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Property?.XmiId))
                .GroupBy(entry => entry.Property.XmiId, entry => entry.Parents)
                .ToDictionary(group => group.Key, group => group.SelectMany(ids => ids).ToHashSet());

            List<PropertyInfo> stored = [.. properties.Where(IsStoredIdentifier).OrderBy(property => property.Name, StringComparer.Ordinal)];

            List<Reference> references =
            [
                .. stored.Where(property => property.GetCustomAttribute<PropertyAttribute>() is { Aggregation: not AggregationKind.Composite, IsOwnerEnd: false })
                    .Select(property => new Reference(property, char.ToLowerInvariant(property.Name[0]) + property.Name[1..],
                        ReachesRelatedElement(property.GetCustomAttribute<PropertyAttribute>().XmiId, parents)))
            ];

            List<PropertyInfo> lists = [.. properties.Where(property => property.SetMethod != null && !property.Name.Contains('.') && IsList(property.PropertyType))];

            return new Metaclass(references, stored, lists);
        }

        /// <summary>
        /// Gives whether a property holds identifiers of other data and is stored: public, writable, not derived and not the identifier of the data itself.
        /// </summary>
        /// <param name="property">The property.</param>
        /// <returns><c>true</c> when the property is a stored identifier.</returns>
        private static bool IsStoredIdentifier(PropertyInfo property)
        {
            return property.SetMethod is { IsPublic: true }
                   && property.Name != nameof(IData.Id)
                   && (property.PropertyType == typeof(Guid) || property.PropertyType == typeof(Guid?) || property.PropertyType == typeof(List<Guid>))
                   && property.GetCustomAttribute<PropertyAttribute>() is not { IsDerived: true };
        }

        /// <summary>
        /// Gives whether a type is a generic <see cref="List{T}"/>.
        /// </summary>
        /// <param name="type">The type.</param>
        /// <returns><c>true</c> when the type is a list.</returns>
        private static bool IsList(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);

        /// <summary>
        /// Gives the xmi identifiers of the properties a property redefines or subsets.
        /// </summary>
        /// <param name="property">The property.</param>
        /// <returns>The xmi identifiers.</returns>
        private static IEnumerable<string> ParentIds(PropertyInfo property)
        {
            return property.GetCustomAttributes<RedefinedPropertyAttribute>().Select(redefined => redefined.PropertyName)
                .Concat(property.GetCustomAttributes<SubsettedPropertyAttribute>().Select(subsetted => subsetted.PropertyName));
        }

        /// <summary>
        /// Gives whether the redefinition and subsetting chain of a property reaches <c>Relationship::relatedElement</c>, <c>source</c> or <c>target</c>.
        /// </summary>
        /// <param name="xmiId">The xmi identifier of the property.</param>
        /// <param name="parents">The redefined and subsetted properties of every property of the metaclass, by xmi identifier.</param>
        /// <returns><c>true</c> when the property is a relationship end.</returns>
        private static bool ReachesRelatedElement(string xmiId, Dictionary<string, HashSet<string>> parents)
        {
            var visited = new HashSet<string>();
            var pending = new Queue<string>([xmiId]);

            while (pending.TryDequeue(out var current))
            {
                if (RelatedElementIds.Contains(current))
                {
                    return true;
                }

                foreach (var parent in parents.GetValueOrDefault(current, []).Where(visited.Add))
                {
                    pending.Enqueue(parent);
                }
            }

            return false;
        }

        /// <summary>
        /// Gives the identifiers a property of a payload holds, leaving out the empty ones.
        /// </summary>
        /// <param name="property">The property.</param>
        /// <param name="data">The payload.</param>
        /// <returns>The identifiers, in order.</returns>
        private static IEnumerable<Guid> Targets(PropertyInfo property, IData data)
        {
            IEnumerable<Guid> targets = property.GetValue(data) switch
            {
                IEnumerable<Guid> many => many,
                Guid one => [one],
                _ => []
            };

            return targets.Where(targetId => targetId != Guid.Empty);
        }

        /// <summary>
        /// A stored non-composite reference property of a metaclass.
        /// </summary>
        /// <param name="Property">The DTO property.</param>
        /// <param name="Name">The name of the property in the payload.</param>
        /// <param name="IsEnd">Whether the property is a relationship end.</param>
        private sealed record Reference(PropertyInfo Property, string Name, bool IsEnd);

        /// <summary>
        /// The reference metadata of a metaclass.
        /// </summary>
        /// <param name="References">The stored non-composite references, by name.</param>
        /// <param name="Identifiers">Every stored property that holds identifiers of other data, owner and owned data included.</param>
        /// <param name="Lists">Every list property, copied so that a copy of a payload shares none with it.</param>
        private sealed record Metaclass(IReadOnlyList<Reference> References, IReadOnlyList<PropertyInfo> Identifiers, IReadOnlyList<PropertyInfo> Lists);
    }
}
