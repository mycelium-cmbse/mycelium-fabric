// ------------------------------------------------------------------------------------------------
//  <copyright file="DerivedEndEvaluator.cs" company="Starion Group S.A.">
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

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Core.Types;
    using SysML2.NET.Core.DTO.Kernel.Associations;
    using SysML2.NET.Core.DTO.Kernel.Connectors;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.Root.Namespaces;

    /// <summary>
    /// Computes the derived ends of connectors and associations from the stored data of their payloads, as KerML derives them, without storing them.
    /// </summary>
    /// <remarks>
    /// The evaluator works on the payloads it is supplied: an evaluation that needs data it was not given reports it in <see cref="MissingIds"/>, and is
    /// repeated once that data is supplied.
    /// </remarks>
    public sealed class DerivedEndEvaluator
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DerivedEndEvaluator"/> class.
        /// </summary>
        /// <param name="referenceCatalog">The <see cref="IReferenceCatalog"/> that tells where the targets of a derived end are stored.</param>
        /// <exception cref="ArgumentNullException"><paramref name="referenceCatalog"/> is <c>null</c>.</exception>
        public DerivedEndEvaluator(IReferenceCatalog referenceCatalog)
        {
            this.ReferenceCatalog = referenceCatalog ?? throw new ArgumentNullException(nameof(referenceCatalog));
        }

        /// <summary>
        /// Gets the identifiers of the data the last evaluation needed and was not supplied.
        /// </summary>
        public IReadOnlySet<Guid> MissingIds => this.Missing;

        /// <summary>
        /// Gets the <see cref="IReferenceCatalog"/> that tells where the targets of a derived end are stored.
        /// </summary>
        private IReferenceCatalog ReferenceCatalog { get; }

        /// <summary>
        /// Gets the supplied payloads, by identity.
        /// </summary>
        private Dictionary<Guid, IData> Payloads { get; } = [];

        /// <summary>
        /// Gets the identifiers supplied without payload, which the store does not hold.
        /// </summary>
        private HashSet<Guid> UnavailableIds { get; } = [];

        /// <summary>
        /// Gets the identifiers the current evaluation needs and was not supplied.
        /// </summary>
        private HashSet<Guid> Missing { get; } = [];

        /// <summary>
        /// Supplies data the evaluator asked for.
        /// </summary>
        /// <param name="identityIds">The identifiers of the data that was read.</param>
        /// <param name="payloads">The payloads found, by identity; an identifier without one is data the store does not hold.</param>
        /// <exception cref="ArgumentNullException"><paramref name="identityIds"/> or <paramref name="payloads"/> is <c>null</c>.</exception>
        public void Supply(IEnumerable<Guid> identityIds, IReadOnlyDictionary<Guid, IData> payloads)
        {
            ArgumentNullException.ThrowIfNull(identityIds);
            ArgumentNullException.ThrowIfNull(payloads);

            foreach (var identityId in identityIds)
            {
                if (payloads.TryGetValue(identityId, out var payload))
                {
                    this.Payloads[identityId] = payload;
                }
                else
                {
                    this.UnavailableIds.Add(identityId);
                }
            }
        }

        /// <summary>
        /// Computes the elements the derived ends of a relationship relate: <c>Connector::relatedFeature</c> or <c>Association::relatedType</c>.
        /// </summary>
        /// <param name="relationship">The payload of the relationship.</param>
        /// <returns>The identifiers of the related elements, complete only when <see cref="MissingIds"/> is empty.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="relationship"/> is <c>null</c>.</exception>
        public IReadOnlySet<Guid> RelatedElements(IData relationship)
        {
            ArgumentNullException.ThrowIfNull(relationship);

            this.Missing.Clear();
            this.Payloads[relationship.Id] = relationship;

            var storedIn = this.ReferenceCatalog.DerivedEndTargetProperties(relationship);

            if (storedIn.Count == 0)
            {
                return new HashSet<Guid>();
            }

            var ends = this.EndFeatures(relationship.Id);

            return relationship switch
            {
                IConnector => ends.SelectMany(end => this.TargetsOfOwnedSpecializations(end, storedIn).Take(1)).ToHashSet(),
                IAssociation => ends.SelectMany(end => this.Types(end, storedIn)).ToHashSet(),
                _ => new HashSet<Guid>()
            };
        }

        /// <summary>
        /// Gives the feature a specialization specializes: its <c>specific</c>, or its owner when the <c>specific</c> is derived from it.
        /// </summary>
        /// <param name="specialization">The specialization.</param>
        /// <returns>The identifier of the specializing type.</returns>
        internal static Guid SpecificOf(ISpecialization specialization) =>
            specialization.Specific != Guid.Empty ? specialization.Specific : specialization.OwningRelatedElement ?? Guid.Empty;

        /// <summary>
        /// Gets a supplied payload, recording it as missing when it was not supplied.
        /// </summary>
        /// <param name="identityId">The identifier of the data.</param>
        /// <returns>The payload, or <c>null</c> when it is missing or the store does not hold it.</returns>
        private IData Get(Guid identityId)
        {
            if (this.Payloads.TryGetValue(identityId, out var payload))
            {
                return payload;
            }

            if (!this.UnavailableIds.Contains(identityId))
            {
                this.Missing.Add(identityId);
            }

            return null;
        }

        /// <summary>
        /// Gives the relationships an element owns.
        /// </summary>
        /// <param name="elementId">The identifier of the element.</param>
        /// <returns>The payloads of the owned relationships supplied so far, in order.</returns>
        private List<IData> OwnedRelationships(Guid elementId) =>
            this.Get(elementId) is IElement element ? [.. element.OwnedRelationship.Select(this.Get).Where(payload => payload != null)] : [];

        /// <summary>
        /// Gives the end features of a type: the features of its feature memberships with <c>isEnd</c> (KerML <c>Type::endFeature</c>).
        /// </summary>
        /// <param name="typeId">The identifier of the type.</param>
        /// <returns>The identifiers of the end features.</returns>
        private List<Guid> EndFeatures(Guid typeId) =>
        [
            .. this.FeatureMemberships(typeId, new HashSet<Guid>())
                .Select(MemberFeatureOf)
                .Where(featureId => this.Get(featureId) is IFeature { IsEnd: true })
                .Distinct()
        ];

        /// <summary>
        /// Gives the feature memberships of a type: those it owns and those it inherits (KerML <c>Type::featureMembership</c>).
        /// </summary>
        /// <param name="typeId">The identifier of the type.</param>
        /// <param name="excludedTypeIds">The types already on the inheritance path.</param>
        /// <returns>The feature memberships.</returns>
        private List<IFeatureMembership> FeatureMemberships(Guid typeId, IReadOnlySet<Guid> excludedTypeIds) =>
            [.. this.OwnedFeatureMemberships(typeId), .. this.InheritedFeatureMemberships(typeId, excludedTypeIds)];

        /// <summary>
        /// Gives the feature memberships a type owns.
        /// </summary>
        /// <param name="typeId">The identifier of the type.</param>
        /// <returns>The owned feature memberships.</returns>
        private IEnumerable<IFeatureMembership> OwnedFeatureMemberships(Guid typeId) => this.OwnedRelationships(typeId).OfType<IFeatureMembership>();

        /// <summary>
        /// Gives the feature memberships a type inherits from its supertypes, without those of redefined features (KerML <c>Type::inheritedMemberships</c>).
        /// </summary>
        /// <param name="typeId">The identifier of the type.</param>
        /// <param name="excludedTypeIds">The types already on the inheritance path.</param>
        /// <returns>The inherited feature memberships.</returns>
        private List<IFeatureMembership> InheritedFeatureMemberships(Guid typeId, IReadOnlySet<Guid> excludedTypeIds)
        {
            HashSet<Guid> excludingSelf = [.. excludedTypeIds, typeId];

            List<IFeatureMembership> inheritable =
            [
                .. this.Supertypes(typeId).Where(supertypeId => !excludingSelf.Contains(supertypeId))
                    .SelectMany(supertypeId => this.OwnedFeatureMemberships(supertypeId).Where(membership => membership.Visibility != VisibilityKind.Private)
                        .Concat(this.InheritedFeatureMemberships(supertypeId, excludingSelf)))
            ];

            return this.RemoveRedefinedFeatures(typeId, inheritable);
        }

        /// <summary>
        /// Removes the memberships whose feature another of them redefines, or whose redefined features an owned feature of the type redefines
        /// (KerML <c>Type::removeRedefinedFeatures</c>).
        /// </summary>
        /// <param name="typeId">The identifier of the type.</param>
        /// <param name="memberships">The inheritable memberships.</param>
        /// <returns>The memberships kept.</returns>
        private List<IFeatureMembership> RemoveRedefinedFeatures(Guid typeId, List<IFeatureMembership> memberships)
        {
            var redefinedByMembership = memberships.Distinct().ToDictionary(membership => membership, membership => this.AllRedefinedFeatures(MemberFeatureOf(membership)));

            HashSet<Guid> redefinedByOwnedFeatures =
            [
                .. this.OwnedFeatureMemberships(typeId).Select(MemberFeatureOf).SelectMany(this.DirectlyRedefinedFeatures)
            ];

            return
            [
                .. redefinedByMembership.Keys
                    .Where(membership => !redefinedByMembership.Any(other => other.Key != membership && other.Value.Contains(MemberFeatureOf(membership))))
                    .Where(membership => !redefinedByMembership[membership].Overlaps(redefinedByOwnedFeatures))
            ];
        }

        /// <summary>
        /// Gives a feature and every feature it redefines, directly or indirectly (KerML <c>Feature::allRedefinedFeatures</c>).
        /// </summary>
        /// <param name="featureId">The identifier of the feature.</param>
        /// <returns>The identifiers of the features.</returns>
        private HashSet<Guid> AllRedefinedFeatures(Guid featureId) => this.Closure(featureId, this.DirectlyRedefinedFeatures);

        /// <summary>
        /// Gives the features a feature redefines through its owned redefinitions.
        /// </summary>
        /// <param name="featureId">The identifier of the feature.</param>
        /// <returns>The identifiers of the redefined features.</returns>
        private IEnumerable<Guid> DirectlyRedefinedFeatures(Guid featureId) =>
            this.OwnedRelationships(featureId).OfType<IRedefinition>().Where(redefinition => SpecificOf(redefinition) == featureId).Select(redefinition => redefinition.General);

        /// <summary>
        /// Gives the direct supertypes of a type: the original type of its conjugator, or the generals of its owned specializations (KerML <c>Type::supertypes</c>).
        /// </summary>
        /// <param name="typeId">The identifier of the type.</param>
        /// <returns>The identifiers of the supertypes.</returns>
        private List<Guid> Supertypes(Guid typeId)
        {
            var ownedRelationships = this.OwnedRelationships(typeId);

            if (ownedRelationships.OfType<IConjugation>().FirstOrDefault(conjugation => conjugation.ConjugatedType == typeId) is { } conjugator)
            {
                return [conjugator.OriginalType];
            }

            return [.. ownedRelationships.OfType<ISpecialization>().Where(specialization => SpecificOf(specialization) == typeId).Select(specialization => specialization.General)];
        }

        /// <summary>
        /// Gives the types of a feature: the types of the typings of the feature and of its typing features, with the redundant supertypes removed
        /// (KerML <c>Feature::type</c>).
        /// </summary>
        /// <param name="featureId">The identifier of the feature.</param>
        /// <param name="storedIn">The stored references of the typings that hold their types.</param>
        /// <returns>The identifiers of the types.</returns>
        private HashSet<Guid> Types(Guid featureId, IReadOnlySet<string> storedIn)
        {
            HashSet<Guid> types = [.. this.Closure(featureId, this.TypingFeatures).SelectMany(typingFeatureId => this.TargetsOfOwnedSpecializations(typingFeatureId, storedIn))];
            var supertypesByType = types.ToDictionary(typeId => typeId, typeId => this.Closure(typeId, this.Supertypes));

            return [.. types.Where(typeId => !types.Any(other => other != typeId && supertypesByType[other].Contains(typeId)))];
        }

        /// <summary>
        /// Gives the features whose types a feature has: its subsetted features, other than through cross subsetting, and its last chaining feature, or the
        /// original type of its conjugator (KerML <c>Feature::typingFeatures</c>).
        /// </summary>
        /// <param name="featureId">The identifier of the feature.</param>
        /// <returns>The identifiers of the typing features.</returns>
        private List<Guid> TypingFeatures(Guid featureId)
        {
            var ownedRelationships = this.OwnedRelationships(featureId);

            if (ownedRelationships.OfType<IConjugation>().FirstOrDefault(conjugation => conjugation.ConjugatedType == featureId) is { } conjugator)
            {
                return [conjugator.OriginalType];
            }

            List<Guid> subsettedFeatures =
            [
                .. ownedRelationships.OfType<ISubsetting>().Where(subsetting => subsetting is not ICrossSubsetting && SpecificOf(subsetting) == featureId)
                    .Select(subsetting => subsetting.General)
            ];

            return ownedRelationships.OfType<IFeatureChaining>().LastOrDefault() is { } lastChaining && !subsettedFeatures.Contains(lastChaining.ChainingFeature)
                ? [.. subsettedFeatures, lastChaining.ChainingFeature]
                : subsettedFeatures;
        }

        /// <summary>
        /// Gives the targets a feature's owned specializations of itself hold in the given stored references, in order.
        /// </summary>
        /// <param name="featureId">The identifier of the feature.</param>
        /// <param name="storedIn">The names of the stored references.</param>
        /// <returns>The identifiers of the targets.</returns>
        private IEnumerable<Guid> TargetsOfOwnedSpecializations(Guid featureId, IReadOnlySet<string> storedIn) =>
            this.OwnedRelationships(featureId).OfType<ISpecialization>().Where(specialization => SpecificOf(specialization) == featureId)
                .SelectMany(specialization => this.ReferenceCatalog.Describe(specialization, Guid.Empty).References)
                .Where(reference => storedIn.Contains(reference.Property))
                .Select(reference => reference.TargetId);

        /// <summary>
        /// Gives an identifier and every identifier reachable from it through a step.
        /// </summary>
        /// <param name="start">The identifier to start from.</param>
        /// <param name="step">The identifiers one step away from an identifier.</param>
        /// <returns>The identifiers reached, the start included.</returns>
        private HashSet<Guid> Closure(Guid start, Func<Guid, IEnumerable<Guid>> step)
        {
            HashSet<Guid> reached = [start];
            var pending = new Queue<Guid>([start]);

            while (pending.TryDequeue(out var current))
            {
                foreach (var next in step(current).Where(reached.Add))
                {
                    pending.Enqueue(next);
                }
            }

            return reached;
        }

        /// <summary>
        /// Gives the feature a feature membership owns.
        /// </summary>
        /// <param name="membership">The feature membership.</param>
        /// <returns>The identifier of the owned member feature, or <see cref="Guid.Empty"/> when it owns none.</returns>
        private static Guid MemberFeatureOf(IFeatureMembership membership) => membership.OwnedRelatedElement.Count > 0 ? membership.OwnedRelatedElement[0] : Guid.Empty;
    }
}
