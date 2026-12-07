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
    using System.Reflection;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Services;

    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class ReferenceCatalogTestFixture
    {
        private static readonly string[] OwnershipProperties =
        [
            nameof(IElement.OwningRelationship), nameof(IElement.OwnedRelationship), nameof(IRelationship.OwningRelatedElement), nameof(IRelationship.OwnedRelatedElement)
        ];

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
                Assert.That(described.OwnerId, Is.Null);
                Assert.That(described.IsRelationship, Is.False);
                Assert.That(described.References, Is.Empty);
                Assert.That(this.catalog.Describe(new ProjectUsage { Id = Guid.NewGuid(), UsedProject = Guid.NewGuid(), UsedProjectCommit = Guid.NewGuid() }, versionId).References,
                    Is.Empty);
            }

            var external = new ExternalRelationship { Id = Guid.NewGuid(), ElementEnd = Guid.NewGuid(), ExternalDataEnd = externalData.Id };
            described = this.catalog.Describe(external, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.OwnerId, Is.Null);
                Assert.That(described.IsRelationship, Is.False);
                Assert.That(described.References,
                    Is.EquivalentTo([new HeadReference("elementEnd", external.ElementEnd, true), new HeadReference("externalDataEnd", externalData.Id, true)]));
            }

            var memberId = Guid.NewGuid();

            Assert.That(this.catalog.Describe(new Membership { Id = Guid.NewGuid(), MemberElement = memberId }, versionId).References,
                Is.EqualTo([new HeadReference("memberElement", memberId, true)]));

            var root = new PartUsage { Id = Guid.NewGuid(), OwnedRelationship = [Guid.NewGuid()] };
            described = this.catalog.Describe(root, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.OwnerId, Is.Null);
                Assert.That(described.IsRelationship, Is.False);
                Assert.That(described.References, Is.Empty);
            }

            var membershipId = Guid.NewGuid();
            var usage = new PartUsage { Id = Guid.NewGuid(), OwningRelationship = membershipId, OwnedRelationship = [Guid.NewGuid(), Guid.NewGuid()] };
            described = this.catalog.Describe(usage, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.IdentityId, Is.EqualTo(usage.Id));
                Assert.That(described.OwnerId, Is.EqualTo(membershipId));
                Assert.That(described.IsRelationship, Is.False);
                Assert.That(described.References, Is.Empty);
            }

            var membership = new OwningMembership { Id = membershipId, OwningRelatedElement = root.Id, OwnedRelatedElement = [usage.Id] };
            described = this.catalog.Describe(membership, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.OwnerId, Is.EqualTo(root.Id));
                Assert.That(described.IsRelationship, Is.True);
                Assert.That(described.References, Is.Empty);
            }

            var definitionId = Guid.NewGuid();
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = usage.Id, TypedFeature = usage.Id, Type = definitionId };
            typeof(FeatureTyping).GetProperty(nameof(FeatureTyping.owningFeature)).SetValue(typing, usage.Id);
            described = this.catalog.Describe(typing, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.OwnerId, Is.EqualTo(usage.Id));
                Assert.That(described.IsRelationship, Is.True);

                Assert.That(described.References,
                    Is.EquivalentTo([new HeadReference("typedFeature", usage.Id, true), new HeadReference("type", definitionId, true)]));
            }

            typing.Type = Guid.Empty;

            Assert.That(this.catalog.Describe(typing, versionId).References, Is.EqualTo([new HeadReference("typedFeature", usage.Id, true)]));

            Guid[] clients = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
            var supplierId = Guid.NewGuid();
            var dependency = new Dependency { Id = Guid.NewGuid(), Client = [.. clients], Supplier = [supplierId] };
            described = this.catalog.Describe(dependency, versionId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(described.OwnerId, Is.Null);
                Assert.That(described.IsRelationship, Is.True);
                Assert.That(described.References.Where(reference => reference.Property == "client").Select(reference => reference.TargetId), Is.EqualTo(clients));
                Assert.That(described.References.Where(reference => reference.Property != "client"), Is.EqualTo([new HeadReference("supplier", supplierId, true)]));
            }

            var metaclasses = typeof(PartUsage).Assembly.GetTypes()
                .Where(type => type is { IsClass: true, IsAbstract: false, Namespace: not null }
                               && type.Namespace.StartsWith("SysML2.NET.Core.DTO", StringComparison.Ordinal)
                               && typeof(IElement).IsAssignableFrom(type))
                .ToList();

            var defects = metaclasses.SelectMany(this.DescribeDefects).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(metaclasses, Has.Count.GreaterThan(100));
                Assert.That(defects, Is.Empty);
            }
        }

        [Test]
        public void VerifyWithoutReferencesTo()
        {
            var deletedClient = Guid.NewGuid();
            var keptClient = Guid.NewGuid();
            var deletedSupplier = Guid.NewGuid();
            var dependency = new Dependency { Id = Guid.NewGuid(), DeclaredName = "the dependency", Client = [deletedClient, keptClient], Supplier = [deletedSupplier] };
            HashSet<Guid> deleted = [deletedClient, deletedSupplier];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.catalog.WithoutReferencesTo(null, deleted), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.catalog.WithoutReferencesTo(dependency, null), Throws.TypeOf<ArgumentNullException>());
            }

            var copy = (Dependency)this.catalog.WithoutReferencesTo(dependency, deleted);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(copy, Is.Not.SameAs(dependency));
                Assert.That(copy.Id, Is.EqualTo(dependency.Id));
                Assert.That(copy.DeclaredName, Is.EqualTo("the dependency"));
                Assert.That(copy.Client, Is.EqualTo([keptClient]));
                Assert.That(copy.Supplier, Is.Empty);
                Assert.That(dependency.Client, Is.EqualTo([deletedClient, keptClient]));
                Assert.That(dependency.Supplier, Is.EqualTo([deletedSupplier]));
            }

            copy.Client.Add(Guid.NewGuid());

            Assert.That(dependency.Client, Has.Count.EqualTo(2));

            var usageId = Guid.NewGuid();
            var definitionId = Guid.NewGuid();
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = usageId, TypedFeature = usageId, Type = definitionId };
            var typingCopy = (FeatureTyping)this.catalog.WithoutReferencesTo(typing, new HashSet<Guid> { definitionId });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(typingCopy.Type, Is.EqualTo(Guid.Empty));
                Assert.That(typingCopy.TypedFeature, Is.EqualTo(usageId));
                Assert.That(typingCopy.OwningRelatedElement, Is.EqualTo(usageId));
                Assert.That(typing.Type, Is.EqualTo(definitionId));
            }

            var deletedMembership = Guid.NewGuid();
            var keptMembership = Guid.NewGuid();
            var owner = new Namespace { Id = Guid.NewGuid(), OwningRelationship = deletedMembership, OwnedRelationship = [deletedMembership, keptMembership] };
            var ownerCopy = (Namespace)this.catalog.WithoutReferencesTo(owner, new HashSet<Guid> { deletedMembership });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ownerCopy.OwnedRelationship, Is.EqualTo([keptMembership]));
                Assert.That(ownerCopy.OwningRelationship, Is.Null);
                Assert.That(owner.OwnedRelationship, Is.EqualTo([deletedMembership, keptMembership]));
            }

            var untouched = (Namespace)this.catalog.WithoutReferencesTo(owner, new HashSet<Guid>());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(untouched, Is.Not.SameAs(owner));
                Assert.That(untouched.OwnedRelationship, Is.EqualTo([deletedMembership, keptMembership]));
                Assert.That(untouched.OwnedRelationship, Is.Not.SameAs(owner.OwnedRelationship));
                Assert.That(untouched.OwningRelationship, Is.EqualTo(deletedMembership));
            }
        }

        private IEnumerable<string> DescribeDefects(Type metaclass)
        {
            var element = (IElement)Activator.CreateInstance(metaclass);
            element.Id = Guid.NewGuid();

            var ownership = new HashSet<Guid>();
            var references = new HashSet<Guid>();

            foreach (var property in metaclass.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                         .Where(property => property.SetMethod is { IsPublic: true } && property.Name != nameof(IElement.Id)))
            {
                var target = Guid.NewGuid();

                if (property.PropertyType == typeof(Guid) || property.PropertyType == typeof(Guid?))
                {
                    property.SetValue(element, target);
                }
                else if (property.PropertyType == typeof(List<Guid>))
                {
                    property.SetValue(element, new List<Guid> { target });
                }
                else
                {
                    continue;
                }

                (OwnershipProperties.Contains(property.Name) ? ownership : references).Add(target);
            }

            var described = this.catalog.Describe(element, Guid.NewGuid());
            var reported = described.References.Select(reference => reference.TargetId).ToHashSet();

            return described.References.Where(reference => !reference.IsRelationshipEnd)
                .Select(reference => $"{metaclass.Name}.{reference.Property} is not an end")
                .Concat(described.References.Where(reference => ownership.Contains(reference.TargetId)).Select(reference => $"{metaclass.Name}.{reference.Property} is ownership"))
                .Concat(references.Where(target => !reported.Contains(target)).Select(_ => $"{metaclass.Name} misses a stored reference"))
                .Concat(described.IsRelationship == (element is IRelationship) ? [] : [$"{metaclass.Name} misreports IsRelationship"]);
        }
    }
}
