// ------------------------------------------------------------------------------------------------
//  <copyright file="OwnershipCoherenceEffectTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Effects
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Services;
    using Mycelium.Fabric.ConcurrentServer.Services.Effects;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class OwnershipCoherenceEffectTestFixture
    {
        private static readonly Guid OwnerId = Guid.Parse("66666666-6666-6666-6666-000000000001");

        private static readonly Guid OldOwnerId = Guid.Parse("66666666-6666-6666-6666-000000000002");

        private static readonly Guid KeptMembershipId = Guid.Parse("66666666-6666-6666-6666-000000000003");

        private static readonly Guid MovedMembershipId = Guid.Parse("66666666-6666-6666-6666-000000000004");

        private static readonly Guid UsageId = Guid.Parse("66666666-6666-6666-6666-000000000005");

        private static readonly Guid RequestedMembershipId = Guid.Parse("66666666-6666-6666-6666-000000000006");

        private static readonly Guid UnknownId = Guid.Parse("66666666-6666-6666-6666-000000000007");

        private Mock<IPreviousState> previousState;

        private OwnershipCoherenceEffect effect;

        [SetUp]
        public void SetUp()
        {
            this.previousState = PreviousStateMocks.Of(new Dictionary<Guid, DataVersion>
            {
                [KeptMembershipId] = Version(new OwningMembership { Id = KeptMembershipId, OwningRelatedElement = OwnerId }),
                [MovedMembershipId] = Version(new OwningMembership { Id = MovedMembershipId, OwningRelatedElement = OldOwnerId, OwnedRelatedElement = [UsageId] }),
                [UsageId] = Version(new PartUsage { Id = UsageId, OwningRelationship = MovedMembershipId })
            });

            this.effect = new OwnershipCoherenceEffect();
        }

        [Test]
        public async Task VerifyComputeAsync()
        {
            var owner = new Namespace { Id = OwnerId, OwnedRelationship = [KeptMembershipId, MovedMembershipId, UnknownId] };
            var context = this.ContextOf(owner);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.effect.Phase, Is.EqualTo(EffectPhase.Request));
                Assert.That(() => this.effect.ComputeAsync(null, owner, ChangeType.UPDATED, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.effect.ComputeAsync(context.Object, null, ChangeType.UPDATED, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That((await this.effect.ComputeAsync(context.Object, owner, ChangeType.DELETED, CancellationToken.None)).Value, Is.Empty);
            }

            var moved = await this.effect.ComputeAsync(context.Object, owner, ChangeType.UPDATED, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(moved.IsError, Is.False, () => moved.FirstError.Description);
                Assert.That(moved.Value, Has.Count.EqualTo(1));
                Assert.That(moved.Value[0].Payload, Is.TypeOf<OwningMembership>().With.Property(nameof(OwningMembership.Id)).EqualTo(MovedMembershipId));
                Assert.That(((OwningMembership)moved.Value[0].Payload).OwningRelatedElement, Is.EqualTo(OwnerId));
                Assert.That(((OwningMembership)moved.Value[0].Payload).OwnedRelatedElement, Is.EqualTo([UsageId]));
                Assert.That(((OwningMembership)this.previousState.Object.Find(MovedMembershipId).Payload).OwningRelatedElement, Is.EqualTo(OldOwnerId));
            }

            var membership = new OwningMembership { Id = RequestedMembershipId, OwningRelatedElement = OwnerId, OwnedRelatedElement = [UsageId] };
            owner.OwnedRelationship = [RequestedMembershipId];
            var adopted = await this.effect.ComputeAsync(this.ContextOf(owner, membership).Object, membership, ChangeType.CREATED, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(adopted.Value, Has.Count.EqualTo(1));
                Assert.That(adopted.Value[0].Payload, Is.TypeOf<PartUsage>().With.Property(nameof(PartUsage.OwningRelationship)).EqualTo(RequestedMembershipId));
            }

            var unlisting = new Namespace { Id = OwnerId, OwnedRelationship = [] };
            var disowned = await this.effect.ComputeAsync(this.ContextOf(unlisting, membership).Object, membership, ChangeType.CREATED, CancellationToken.None);

            var elsewhere = new OwningMembership { Id = RequestedMembershipId, OwningRelatedElement = OldOwnerId };
            var contradicted = await this.effect.ComputeAsync(this.ContextOf(owner, elsewhere).Object, owner, ChangeType.UPDATED, CancellationToken.None);

            var rival = new Namespace { Id = OldOwnerId, OwnedRelationship = [MovedMembershipId] };
            owner.OwnedRelationship = [MovedMembershipId];
            var claimedTwice = await this.effect.ComputeAsync(this.ContextOf(owner, rival).Object, owner, ChangeType.UPDATED, CancellationToken.None);
            var keptByRival = await this.effect.ComputeAsync(this.ContextOf(owner, rival).Object, rival, ChangeType.UPDATED, CancellationToken.None);

            var listingAUsage = new Namespace { Id = OwnerId, OwnedRelationship = [UsageId] };
            var unownable = await this.effect.ComputeAsync(this.ContextOf(listingAUsage).Object, listingAUsage, ChangeType.UPDATED, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(disowned.Errors.Select(error => error.Code), Is.EqualTo([OwnershipCoherenceEffect.DisagreementCode]));
                Assert.That(disowned.FirstError.Description, Does.Contain(OwnerId.ToString()).And.Contain("owningRelatedElement"));
                Assert.That(contradicted.Errors.Select(error => error.Code), Is.EqualTo([OwnershipCoherenceEffect.DisagreementCode]));
                Assert.That(contradicted.FirstError.Description, Does.Contain(RequestedMembershipId.ToString()).And.Contain(OldOwnerId.ToString()));
                Assert.That(claimedTwice.Errors.Select(error => error.Code), Is.EqualTo([OwnershipCoherenceEffect.DisagreementCode]));
                Assert.That(keptByRival.Value, Is.Empty);
                Assert.That(unownable.Errors.Select(error => error.Code), Is.EqualTo([OwnershipCoherenceEffect.DisagreementCode]));
                Assert.That(unownable.FirstError.Description, Does.Contain(UsageId.ToString()).And.Contain("no owningRelatedElement"));
            }
        }

        private static DataVersion Version(IData payload) => new() { Identity = new DataIdentity { Id = payload.Id }, Payload = payload };

        private Mock<IChangeContext> ContextOf(params IData[] requested)
        {
            List<DataVersion> change = [.. requested.Select(Version)];
            var context = new Mock<IChangeContext>(MockBehavior.Strict);

            context.Setup(changeContext => changeContext.Change).Returns(change);
            context.Setup(changeContext => changeContext.PreviousState).Returns(this.previousState.Object);
            context.Setup(changeContext => changeContext.FindChanged(It.IsAny<Guid>())).Returns((Guid identityId) => change.Find(version => version.Identity.Id == identityId));

            return context;
        }
    }
}
