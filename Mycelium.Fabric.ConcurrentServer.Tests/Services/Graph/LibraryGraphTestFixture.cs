// ------------------------------------------------------------------------------------------------
//  <copyright file="LibraryGraphTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Graph
{
    using System;
    using System.Linq;

    using Mycelium.Fabric.ConcurrentServer.Services.Graph;

    using SysML2.NET.Core.DTO.Core.Classifiers;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Core.Types;

    using PocoFeatureTyping = SysML2.NET.Core.POCO.Core.Features.IFeatureTyping;

    [TestFixture]
    public class LibraryGraphTestFixture
    {
        private static readonly Guid CommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid LibraryCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        private static readonly Guid BaseLibraryCommitId = Guid.Parse("44444444-4444-4444-4444-333333333333");

        private static readonly Guid OtherCommitId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        [Test]
        public void VerifyAssemble()
        {
            var real = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Real" };
            var shadowedReal = new Classifier { Id = real.Id, DeclaredName = "Real shadowed" };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => LibraryGraph.Assemble(null, [real], LibraryGraph.Empty), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => LibraryGraph.Assemble([LibraryCommitId], null, LibraryGraph.Empty), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => LibraryGraph.Assemble([LibraryCommitId], [real], null), Throws.TypeOf<ArgumentNullException>());
            }

            var library = LibraryGraph.Assemble([LibraryCommitId, BaseLibraryCommitId], [real, shadowedReal], LibraryGraph.Empty).Value;

            var mass = new Feature { Id = Guid.NewGuid() };
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = mass.Id, TypedFeature = mass.Id, Type = real.Id };
            mass.OwnedRelationship = [typing.Id];
            var graph = ElementGraph.Assemble(CommitId, [mass, typing], library).Value;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(library.CommitIds, Is.EqualTo([LibraryCommitId, BaseLibraryCommitId]));
                Assert.That(library.Size, Is.EqualTo(1));
                Assert.That(graph.CommitElements.OfType<PocoFeatureTyping>().Single().Type.DeclaredName, Is.EqualTo("Real"));
                Assert.That(LibraryGraph.Empty.Size, Is.Zero);
            }

            var (layer, layerTyping) = CreateTypedFeature(real.Id);
            var layered = LibraryGraph.Assemble([CommitId], [layer, layerTyping], library).Value;
            var layeredGraph = ElementGraph.Assemble(OtherCommitId, [mass, typing], layered).Value;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(layered.CommitIds, Is.EqualTo([CommitId, LibraryCommitId, BaseLibraryCommitId]));
                Assert.That(layered.Size, Is.EqualTo(2));
                Assert.That(layered.ElementCount, Is.EqualTo(3));
                Assert.That(layeredGraph.CommitElements.OfType<PocoFeatureTyping>().Single().Type, Is.SameAs(graph.CommitElements.OfType<PocoFeatureTyping>().Single().Type));
            }

            var original = new Classifier { Id = Guid.NewGuid() };
            var conjugated = new Classifier { Id = Guid.NewGuid() };
            var conjugation = new Conjugation { Id = Guid.NewGuid(), OwningRelatedElement = conjugated.Id, ConjugatedType = conjugated.Id, OriginalType = original.Id };
            var reverseConjugation = new Conjugation { Id = Guid.NewGuid(), OwningRelatedElement = original.Id, ConjugatedType = original.Id, OriginalType = conjugated.Id };
            conjugated.OwnedRelationship = [conjugation.Id];
            original.OwnedRelationship = [reverseConjugation.Id];

            var cycle = LibraryGraph.Assemble([LibraryCommitId], [original, conjugated, conjugation, reverseConjugation], LibraryGraph.Empty);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(cycle.FirstError.Code, Is.EqualTo("elementGraph.conjugationCycle"));
                Assert.That(cycle.FirstError.Description, Does.Contain($"used commits {LibraryCommitId}"));
            }
        }

        [Test]
        public void VerifyCombine()
        {
            var baseLibrary = LibraryGraph.Assemble([BaseLibraryCommitId], [new Classifier { Id = Guid.NewGuid() }], LibraryGraph.Empty).Value;
            var library = LibraryGraph.Assemble([LibraryCommitId], [new Classifier { Id = Guid.NewGuid() }], baseLibrary).Value;
            var otherLibrary = LibraryGraph.Assemble([OtherCommitId], [new Classifier { Id = Guid.NewGuid() }], baseLibrary).Value;

            var combined = LibraryGraph.Combine([library, otherLibrary]);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => LibraryGraph.Combine(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(LibraryGraph.Combine([]), Is.SameAs(LibraryGraph.Empty));
                Assert.That(LibraryGraph.Combine([baseLibrary, library]), Is.SameAs(library));
                Assert.That(combined.CommitIds, Is.EqualTo([LibraryCommitId, BaseLibraryCommitId, OtherCommitId]));
                Assert.That(combined.ElementCount, Is.EqualTo(3));
                Assert.That(combined.Size, Is.Zero);
            }
        }

        [Test]
        public void VerifyHoldsAny()
        {
            var real = new Classifier { Id = Guid.NewGuid() };
            var library = LibraryGraph.Assemble([LibraryCommitId], [real], LibraryGraph.Empty).Value;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => library.HoldsAny(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(library.HoldsAny([new Classifier { Id = Guid.NewGuid() }, new Classifier { Id = real.Id }]), Is.True);
                Assert.That(library.HoldsAny([new Classifier { Id = Guid.NewGuid() }]), Is.False);
                Assert.That(library.HoldsAny([]), Is.False);
                Assert.That(LibraryGraph.Empty.HoldsAny([real]), Is.False);
            }
        }

        private static (Feature Feature, FeatureTyping Typing) CreateTypedFeature(Guid typeId)
        {
            var feature = new Feature { Id = Guid.NewGuid() };
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = feature.Id, TypedFeature = feature.Id, Type = typeId };
            feature.OwnedRelationship = [typing.Id];

            return (feature, typing);
        }
    }
}
