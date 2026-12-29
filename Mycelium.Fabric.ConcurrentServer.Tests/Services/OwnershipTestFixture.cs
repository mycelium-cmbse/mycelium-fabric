// ------------------------------------------------------------------------------------------------
//  <copyright file="OwnershipTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Services;

    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Parts;

    [TestFixture]
    public class OwnershipTestFixture
    {
        private static readonly Guid OwnerId = Guid.Parse("77777777-7777-7777-7777-000000000001");

        private static readonly Guid OwnedId = Guid.Parse("77777777-7777-7777-7777-000000000002");

        [Test]
        public void VerifyCanBeOwned()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => Ownership.OwnedRelationship.CanBeOwned(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(Ownership.OwnedRelationship.CanBeOwned(new OwningMembership()), Is.True);
                Assert.That(Ownership.OwnedRelationship.CanBeOwned(new PartUsage()), Is.False);
                Assert.That(Ownership.OwnedRelatedElement.CanBeOwned(new PartUsage()), Is.True);
            }
        }

        [Test]
        public void VerifyChangesOwner()
        {
            var membership = new OwningMembership { OwningRelatedElement = OwnerId, OwningRelationship = OwnedId };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => Ownership.ChangesOwner(membership, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(Ownership.ChangesOwner(null, membership), Is.True);
                Assert.That(Ownership.ChangesOwner(new OwningMembership { OwningRelatedElement = OwnerId, OwningRelationship = OwnedId }, membership), Is.False);
                Assert.That(Ownership.ChangesOwner(new OwningMembership { OwningRelatedElement = OwnerId }, membership), Is.True);
                Assert.That(Ownership.ChangesOwner(new OwningMembership { OwningRelationship = OwnedId }, membership), Is.True);
            }
        }

        [Test]
        public void VerifyGetOwned()
        {
            var membership = new OwningMembership { OwnedRelationship = [OwnerId], OwnedRelatedElement = [OwnedId] };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => Ownership.OwnedRelationship.GetOwned(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(Ownership.OwnedRelationship.GetOwned(membership), Is.SameAs(membership.OwnedRelationship));
                Assert.That(Ownership.OwnedRelatedElement.GetOwned(membership), Is.SameAs(membership.OwnedRelatedElement));
                Assert.That(Ownership.OwnedRelatedElement.GetOwned(new Namespace()), Is.Null);
            }
        }

        [Test]
        public void VerifyGetOwner()
        {
            var membership = new OwningMembership { OwningRelatedElement = OwnerId, OwningRelationship = OwnedId };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => Ownership.OwnedRelationship.GetOwner(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(Ownership.OwnedRelationship.GetOwner(membership), Is.EqualTo(OwnerId));
                Assert.That(Ownership.OwnedRelatedElement.GetOwner(membership), Is.EqualTo(OwnedId));
                Assert.That(Ownership.OwnedRelationship.GetOwner(new PartUsage { OwningRelationship = OwnedId }), Is.Null);
            }
        }

        [Test]
        public void VerifySetOwner()
        {
            var membership = new OwningMembership();
            var usage = new PartUsage();

            Ownership.OwnedRelationship.SetOwner(membership, OwnerId);
            Ownership.OwnedRelatedElement.SetOwner(usage, OwnerId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => Ownership.OwnedRelatedElement.SetOwner(null, OwnerId), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => Ownership.OwnedRelationship.SetOwner(usage, OwnerId), Throws.TypeOf<InvalidOperationException>());
                Assert.That(membership.OwningRelatedElement, Is.EqualTo(OwnerId));
                Assert.That(membership.OwningRelationship, Is.Null);
                Assert.That(usage.OwningRelationship, Is.EqualTo(OwnerId));
            }
        }
    }
}
