// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Graph
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Mycelium.Fabric.ConcurrentServer.Services.Graph;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Core.Classifiers;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Core.Types;
    using SysML2.NET.Core.DTO.Kernel.Packages;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;

    using PocoFeatureTyping = SysML2.NET.Core.POCO.Core.Features.IFeatureTyping;
    using PocoType = SysML2.NET.Core.POCO.Core.Types.IType;

    [TestFixture]
    public class ElementGraphTestFixture
    {
        private static readonly Guid CommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid OtherCommitId = Guid.Parse("44444444-4444-4444-4444-333333333333");

        private static readonly Guid LibraryCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        private Classifier real;

        private LibraryGraph library;

        [SetUp]
        public void SetUp()
        {
            this.real = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Real" };
            this.library = LibraryGraph.Assemble([LibraryCommitId], [this.real], LibraryGraph.Empty).Value;
        }

        [Test]
        public void VerifyAssemble()
        {
            var (mass, typing) = CreateTypedFeature(this.real.Id);
            var (otherMass, otherTyping) = CreateTypedFeature(this.real.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => ElementGraph.Assemble(CommitId, null, this.library), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => ElementGraph.Assemble(CommitId, [mass, typing], (LibraryGraph)null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => ElementGraph.Assemble(CommitId, null, [LibraryCommitId], [this.real]), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => ElementGraph.Assemble(CommitId, [mass, typing], null, [this.real]), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => ElementGraph.Assemble(CommitId, [mass, typing], [LibraryCommitId], null), Throws.TypeOf<ArgumentNullException>());
            }

            var graph = ElementGraph.Assemble(CommitId, [mass, typing], this.library).Value;
            var otherGraph = ElementGraph.Assemble(OtherCommitId, [otherMass, otherTyping], this.library).Value;
            var typedBy = TypeOf(graph, typing.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(graph.CommitId, Is.EqualTo(CommitId));
                Assert.That(graph.CommitElements.Select(element => element.Id), Is.EquivalentTo([mass.Id, typing.Id]));
                Assert.That(graph.CommitElementCount, Is.EqualTo(2));
                Assert.That(graph.Size, Is.EqualTo(3));
                Assert.That(graph.UsedCommitIds, Is.EqualTo([LibraryCommitId]));
                Assert.That(graph.ModelElements.Select(element => element.Id), Is.EquivalentTo([mass.Id, typing.Id, this.real.Id]));
                Assert.That(graph.Holds(this.real.Id), Is.True);
                Assert.That(graph.Holds(Guid.NewGuid()), Is.False);
                Assert.That(typedBy.DeclaredName, Is.EqualTo("Real"));
                Assert.That(TypeOf(otherGraph, otherTyping.Id), Is.SameAs(typedBy));
            }

            var unresolved = ElementGraph.Assemble(CommitId, [mass, typing], LibraryGraph.Empty);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unresolved.FirstError.Code, Is.EqualTo("elementGraph.referenceUnresolved"));
                Assert.That(unresolved.FirstError.Description, Does.Contain(typing.Id.ToString()).And.Contain(this.real.Id.ToString()));
            }

            var ownedMissing = ElementGraph.Assemble(CommitId, [mass], this.library);

            Assert.That(ownedMissing.FirstError.Code, Is.EqualTo("elementGraph.ownedElementMissing"));

            var package = new Package { Id = Guid.NewGuid() };
            var (mistypedMass, mistypedTyping) = CreateTypedFeature(package.Id);

            var mistyped = ElementGraph.Assemble(CommitId, [mistypedMass, mistypedTyping, package], this.library);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(mistyped.FirstError.Code, Is.EqualTo("elementGraph.referenceMistyped"));
                Assert.That(mistyped.FirstError.Description, Does.Contain(CommitId.ToString()));
            }

            var first = new Classifier { Id = Guid.NewGuid() };
            var second = new Classifier { Id = Guid.NewGuid() };
            var conjugated = new Classifier { Id = Guid.NewGuid() };
            var firstConjugation = CreateConjugation(first, second);
            var secondConjugation = CreateConjugation(second, first);
            var libraryConjugation = CreateConjugation(conjugated, this.real);

            var cycle = ElementGraph.Assemble(CommitId, [first, second, firstConjugation, secondConjugation], this.library);
            var chain = ElementGraph.Assemble(CommitId, [conjugated, libraryConjugation], this.library);
            var longestChain = ElementGraph.Assemble(CommitId, CreateConjugationChain(1_000), this.library);
            var tooLongChain = ElementGraph.Assemble(CommitId, CreateConjugationChain(1_001), this.library);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(cycle.FirstError.Code, Is.EqualTo("elementGraph.conjugationCycle"));
                Assert.That(cycle.FirstError.Description, Does.Contain(first.Id.ToString()).And.Contain(second.Id.ToString()));
                Assert.That(chain.IsError, Is.False);
                Assert.That(longestChain.IsError, Is.False);
                Assert.That(tooLongChain.FirstError.Code, Is.EqualTo("elementGraph.conjugationChainTooLong"));
                Assert.That(tooLongChain.FirstError.Description, Does.Contain("1001 types long"));
            }

            var redefinedReal = new Classifier { Id = this.real.Id, DeclaredName = "Real redefined" };
            var anything = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Anything" };

            var together = ElementGraph.Assemble(CommitId, [redefinedReal, mass, typing], [LibraryCommitId], [this.real, anything]).Value;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(together.CommitElements.Select(element => element.Id), Is.EquivalentTo([this.real.Id, mass.Id, typing.Id]));
                Assert.That(together.Size, Is.EqualTo(4));
                Assert.That(together.UsedCommitIds, Is.EqualTo([LibraryCommitId]));
                Assert.That(together.ModelElements.Select(element => element.Id), Is.EquivalentTo([this.real.Id, mass.Id, typing.Id, anything.Id]));
                Assert.That(together.Holds(anything.Id), Is.True);
                Assert.That(TypeOf(together, typing.Id).DeclaredName, Is.EqualTo("Real redefined"));
                Assert.That(typedBy.DeclaredName, Is.EqualTo("Real"));
            }
        }

        [Test]
        public async Task VerifyWithDerivedProperties()
        {
            var root = new Namespace { Id = Guid.NewGuid() };
            var membership = new OwningMembership { Id = Guid.NewGuid(), OwningRelatedElement = root.Id };
            var package = new Namespace { Id = Guid.NewGuid(), DeclaredName = "Package", OwningRelationship = membership.Id };
            root.OwnedRelationship = [membership.Id];
            membership.OwnedRelatedElement = [package.Id];

            var graph = ElementGraph.Assemble(CommitId, [root, membership, package], this.library).Value;
            var unknown = new Namespace { Id = Guid.NewGuid(), DeclaredName = "Unknown" };
            IElement[] elements = [new Namespace { Id = package.Id }, unknown, new Classifier { Id = this.real.Id }];
            var derived = graph.WithDerivedProperties(elements, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(derived, Has.Count.EqualTo(3));
                Assert.That(derived[0], Is.TypeOf<Namespace>());
                Assert.That(derived[0].qualifiedName, Is.EqualTo("Package"));
                Assert.That(derived[0].owner, Is.EqualTo(root.Id));
                Assert.That(derived[0].DeclaredName, Is.EqualTo("Package"));
                Assert.That(derived[1], Is.SameAs(unknown));
                Assert.That(derived[2].name, Is.EqualTo("Real"));
            }

            var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => graph.WithDerivedProperties(elements, CancellationToken.None))));

            Assert.That(concurrent.Select(result => (result[0].qualifiedName, result[0].owner, result[2].name)), Is.All.EqualTo(("Package", (Guid?)root.Id, "Real")));

            IData usage = new ProjectUsage { Id = Guid.NewGuid() };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(graph.WithDerivedProperties([usage, null], CancellationToken.None), Is.EqualTo([usage, null]));
                Assert.That(() => graph.WithDerivedProperties<IData>(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => graph.WithDerivedProperties(elements, new CancellationToken(true)), Throws.TypeOf<OperationCanceledException>());
            }
        }

        private static (Feature Feature, FeatureTyping Typing) CreateTypedFeature(Guid typeId)
        {
            var feature = new Feature { Id = Guid.NewGuid(), DeclaredName = "mass" };
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = feature.Id, TypedFeature = feature.Id, Type = typeId };
            feature.OwnedRelationship = [typing.Id];

            return (feature, typing);
        }

        private static Conjugation CreateConjugation(Classifier conjugatedType, Classifier originalType)
        {
            var conjugation = new Conjugation { Id = Guid.NewGuid(), OwningRelatedElement = conjugatedType.Id, ConjugatedType = conjugatedType.Id, OriginalType = originalType.Id };
            conjugatedType.OwnedRelationship = [conjugation.Id];

            return conjugation;
        }

        private static List<IElement> CreateConjugationChain(int typeCount)
        {
            List<Classifier> types = [.. Enumerable.Range(0, typeCount).Select(_ => new Classifier { Id = Guid.NewGuid() })];

            return [.. types, .. types.Zip(types.Skip(1), CreateConjugation)];
        }

        private static PocoType TypeOf(ElementGraph graph, Guid typingId) =>
            graph.CommitElements.OfType<PocoFeatureTyping>().Single(typing => typing.Id == typingId).Type;
    }
}
