// ------------------------------------------------------------------------------------------------
//  <copyright file="DerivedEndEvaluatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using Mycelium.Fabric.ConcurrentServer.Services;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Core.Classifiers;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Kernel.Associations;
    using SysML2.NET.Core.DTO.Kernel.Classes;
    using SysML2.NET.Core.DTO.Kernel.Connectors;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.Root.Namespaces;

    [TestFixture]
    public class DerivedEndEvaluatorTestFixture
    {
        private Dictionary<Guid, IData> payloads;

        [SetUp]
        public void SetUp()
        {
            this.payloads = [];
        }

        [Test]
        public void VerifyRelatedElements()
        {
            Assert.That(() => new DerivedEndEvaluator(null), Throws.TypeOf<ArgumentNullException>());

            var left = this.Add(new Feature { Id = Guid.NewGuid() });
            var right = this.Add(new Feature { Id = Guid.NewGuid() });
            var other = this.Add(new Feature { Id = Guid.NewGuid() });
            var connector = this.Add(new Connector { Id = Guid.NewGuid() });
            var leftEnd = this.End(connector);
            var rightEnd = this.End(connector);
            this.Own(leftEnd, new ReferenceSubsetting { Id = Guid.NewGuid(), ReferencedFeature = left.Id });
            this.Own(rightEnd, new ReferenceSubsetting { Id = Guid.NewGuid(), ReferencedFeature = right.Id });

            var inheriting = this.Add(new Connector { Id = Guid.NewGuid() });
            this.Own(inheriting, new Subsetting { Id = Guid.NewGuid(), SubsettingFeature = inheriting.Id, SubsettedFeature = connector.Id });

            var redefining = this.Add(new Connector { Id = Guid.NewGuid() });
            this.Own(redefining, new Subsetting { Id = Guid.NewGuid(), SubsettingFeature = redefining.Id, SubsettedFeature = connector.Id });
            var redefiningEnd = this.End(redefining);
            this.Own(redefiningEnd, new Redefinition { Id = Guid.NewGuid(), RedefiningFeature = redefiningEnd.Id, RedefinedFeature = rightEnd.Id });
            this.Own(redefiningEnd, new ReferenceSubsetting { Id = Guid.NewGuid(), ReferencedFeature = other.Id });

            var evaluator = this.Supplied();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => evaluator.RelatedElements(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(evaluator.RelatedElements(connector), Is.EquivalentTo([left.Id, right.Id]));
                Assert.That(evaluator.RelatedElements(inheriting), Is.EquivalentTo([left.Id, right.Id]));
                Assert.That(evaluator.RelatedElements(redefining), Is.EquivalentTo([left.Id, other.Id]));
                Assert.That(evaluator.MissingIds, Is.Empty);
                Assert.That(evaluator.RelatedElements(new Dependency { Id = Guid.NewGuid() }), Is.Empty);
            }

            var general = this.Add(new Class { Id = Guid.NewGuid() });
            var special = this.Add(new Class { Id = Guid.NewGuid() });
            this.Own(special, new Subclassification { Id = Guid.NewGuid(), Subclassifier = special.Id, Superclassifier = general.Id });
            var typedByGeneral = this.Add(new Feature { Id = Guid.NewGuid() });
            this.Own(typedByGeneral, new FeatureTyping { Id = Guid.NewGuid(), TypedFeature = typedByGeneral.Id, Type = general.Id });

            var association = this.Add(new Association { Id = Guid.NewGuid() });
            var subsettingEnd = this.End(association);
            this.Own(subsettingEnd, new Subsetting { Id = Guid.NewGuid(), SubsettingFeature = subsettingEnd.Id, SubsettedFeature = typedByGeneral.Id });
            var redundantEnd = this.End(association);
            this.Own(redundantEnd, new FeatureTyping { Id = Guid.NewGuid(), TypedFeature = redundantEnd.Id, Type = special.Id });
            this.Own(redundantEnd, new Subsetting { Id = Guid.NewGuid(), SubsettingFeature = redundantEnd.Id, SubsettedFeature = typedByGeneral.Id });

            var hiding = this.Add(new Association { Id = Guid.NewGuid() });
            var privateEnd = this.End(hiding, VisibilityKind.Private);
            this.Own(privateEnd, new FeatureTyping { Id = Guid.NewGuid(), TypedFeature = privateEnd.Id, Type = special.Id });
            var hidden = this.Add(new Association { Id = Guid.NewGuid() });
            this.Own(hidden, new Subclassification { Id = Guid.NewGuid(), Subclassifier = hidden.Id, Superclassifier = hiding.Id });

            evaluator = this.Supplied();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(evaluator.RelatedElements(association), Is.EquivalentTo([general.Id, special.Id]));
                Assert.That(evaluator.RelatedElements(hiding), Is.EquivalentTo([special.Id]));
                Assert.That(evaluator.RelatedElements(hidden), Is.Empty);
            }

            var partial = new DerivedEndEvaluator(new ReferenceCatalog());
            var firstAttempt = partial.RelatedElements(connector);
            var missingIds = partial.MissingIds.ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(firstAttempt, Is.Empty);
                Assert.That(missingIds, Is.EquivalentTo(connector.OwnedRelationship));
            }

            while (partial.MissingIds.Count > 0)
            {
                List<Guid> requested = [.. partial.MissingIds, Guid.NewGuid()];
                partial.Supply(requested, this.payloads);
                partial.RelatedElements(connector);
            }

            Assert.That(partial.RelatedElements(connector), Is.EquivalentTo([left.Id, right.Id]));
        }

        private T Add<T>(T payload) where T : IData
        {
            this.payloads[payload.Id] = payload;

            return payload;
        }

        private Feature End(IElement owner, VisibilityKind visibility = VisibilityKind.Public)
        {
            var end = this.Add(new Feature { Id = Guid.NewGuid(), IsEnd = true });
            var membership = this.Own(owner, new EndFeatureMembership { Id = Guid.NewGuid(), Visibility = visibility, OwnedRelatedElement = [end.Id] });
            end.OwningRelationship = membership.Id;

            return end;
        }

        private T Own<T>(IElement owner, T relationship) where T : IRelationship
        {
            relationship.OwningRelatedElement = owner.Id;
            owner.OwnedRelationship.Add(relationship.Id);

            return this.Add(relationship);
        }

        private DerivedEndEvaluator Supplied()
        {
            var evaluator = new DerivedEndEvaluator(new ReferenceCatalog());
            evaluator.Supply(this.payloads.Keys, this.payloads);

            return evaluator;
        }
    }
}
