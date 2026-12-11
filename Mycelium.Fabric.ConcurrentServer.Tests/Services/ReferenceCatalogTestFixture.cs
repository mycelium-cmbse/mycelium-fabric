// ------------------------------------------------------------------------------------------------
//  <copyright file="ReferenceCatalogTestFixture.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Services;

    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Core.Types;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Connections;
    using SysML2.NET.Core.DTO.Systems.DefinitionAndUsage;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class ReferenceCatalogTestFixture
    {
        private ReferenceCatalog catalog;

        [SetUp]
        public void SetUp()
        {
            this.catalog = new ReferenceCatalog();
        }

        [Test]
        public void VerifyDescribe()
        {
            var versionId = Guid.NewGuid();

            Assert.That(() => this.catalog.Describe(null, versionId), Throws.TypeOf<ArgumentNullException>());

            var externalData = new ExternalData { Id = Guid.NewGuid(), ResourceIdentifier = "https://example.org/resource" };
            var described = this.catalog.Describe(externalData, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.IdentityId, Is.EqualTo(externalData.Id));
                Assert.That(described.VersionId, Is.EqualTo(versionId));
                Assert.That(described.Kind, Is.EqualTo(ClassKind.ExternalData));
                Assert.That(described.OwnerId, Is.Null);
                Assert.That(described.IsRelationship, Is.False);
                Assert.That(described.IsEnd, Is.False);
                Assert.That(described.References, Is.Empty);
            }

            var external = new ExternalRelationship { Id = Guid.NewGuid(), ElementEnd = Guid.NewGuid(), ExternalDataEnd = externalData.Id };
            described = this.catalog.Describe(external, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.Kind, Is.EqualTo(ClassKind.ExternalRelationship));
                Assert.That(described.References,
                    Is.EquivalentTo([new HeadReference("elementEnd", external.ElementEnd, true), new HeadReference("externalDataEnd", externalData.Id, true)]));
            }

            var membershipId = Guid.NewGuid();
            var usage = new PartUsage { Id = Guid.NewGuid(), OwningRelationship = membershipId, OwnedRelationship = [Guid.NewGuid()] };
            described = this.catalog.Describe(usage, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.Kind, Is.EqualTo(ClassKind.PartUsage));
                Assert.That(described.OwnerId, Is.EqualTo(membershipId));
                Assert.That(described.IsRelationship, Is.False);
                Assert.That(described.IsEnd, Is.False);
                Assert.That(described.References, Is.Empty);
                Assert.That(this.catalog.Describe(new ReferenceUsage { Id = Guid.NewGuid(), IsEnd = true }, versionId).IsEnd, Is.True);
            }

            var ownerId = Guid.NewGuid();
            var definitionId = Guid.NewGuid();
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = usage.Id, TypedFeature = usage.Id, Type = definitionId };
            described = this.catalog.Describe(typing, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.Kind, Is.EqualTo(ClassKind.FeatureTyping));
                Assert.That(described.OwnerId, Is.EqualTo(usage.Id));
                Assert.That(described.IsRelationship, Is.True);
                Assert.That(described.References, Is.EquivalentTo([new HeadReference("typedFeature", usage.Id, true), new HeadReference("type", definitionId, true)]));
            }

            var ownedByBoth = new OwningMembership { Id = Guid.NewGuid(), OwningRelatedElement = ownerId, OwningRelationship = membershipId };
            described = this.catalog.Describe(ownedByBoth, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.OwnerId, Is.EqualTo(ownerId));
                Assert.That(described.References, Is.EqualTo([new HeadReference("owningRelationship", membershipId, true, true)]));
                Assert.That(this.catalog.Describe(new OwningMembership { Id = Guid.NewGuid(), OwningRelationship = membershipId }, versionId).OwnerId,
                    Is.EqualTo(membershipId));
            }

            var dependency = new Dependency { Id = Guid.NewGuid(), Client = [Guid.NewGuid()], Supplier = [Guid.NewGuid()] };

            Assert.That(this.catalog.Describe(dependency, versionId).References.All(reference => reference.IsRelationshipEnd), Is.True);
        }

        [Test]
        public void VerifyConcreteKindsOf()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.catalog.ConcreteKindsOf(null), Throws.TypeOf<ArgumentException>());
                Assert.That(() => this.catalog.ConcreteKindsOf("NoSuchMetaclass"), Throws.TypeOf<ArgumentException>());
                Assert.That(this.catalog.ConcreteKindsOf("Specialization"), Is.EquivalentTo(KindsOf<ISpecialization>()));
            }
        }

        [Test]
        public void VerifyWithoutReferencesTo()
        {
            var deletedClient = Guid.NewGuid();
            var keptClient = Guid.NewGuid();
            var dependency = new Dependency { Id = Guid.NewGuid(), Client = [deletedClient, keptClient], Supplier = [Guid.NewGuid()] };
            HashSet<Guid> deleted = [deletedClient];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.catalog.WithoutReferencesTo(null, deleted), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.catalog.WithoutReferencesTo(dependency, null), Throws.TypeOf<ArgumentNullException>());
            }

            var copy = (Dependency)this.catalog.WithoutReferencesTo(dependency, deleted);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(copy, Is.Not.SameAs(dependency));
                Assert.That(copy.Client, Is.EqualTo([keptClient]));
                Assert.That(dependency.Client, Is.EqualTo([deletedClient, keptClient]));
            }

            var deletedMembership = Guid.NewGuid();
            var owner = new Namespace { Id = Guid.NewGuid(), OwnedRelationship = [deletedMembership, Guid.NewGuid()] };

            Assert.That(((Namespace)this.catalog.WithoutReferencesTo(owner, new HashSet<Guid> { deletedMembership })).OwnedRelationship, Has.Count.EqualTo(1));

            var external = new ExternalRelationship { Id = Guid.NewGuid(), ElementEnd = deletedClient, ExternalDataEnd = Guid.NewGuid() };

            Assert.That(this.catalog.WithoutReferencesTo(external, deleted), Is.SameAs(external));
        }

        private static List<ClassKind> KindsOf<TMetaclass>()
        {
            return
            [
                .. typeof(PartUsage).Assembly.GetTypes()
                    .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(TMetaclass).IsAssignableFrom(type))
                    .Select(type => Enum.Parse<ClassKind>(type.Name))
            ];
        }
    }
}
