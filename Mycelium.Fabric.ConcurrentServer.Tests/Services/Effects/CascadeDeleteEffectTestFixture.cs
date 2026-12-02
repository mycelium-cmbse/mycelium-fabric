// ------------------------------------------------------------------------------------------------
//  <copyright file="CascadeDeleteEffectTestFixture.cs" company="Starion Group S.A.">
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

    using SysML2.NET.Core.DTO.Core.Types;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class CascadeDeleteEffectTestFixture
    {
        private static readonly Guid NamespaceId = Guid.Parse("66666666-6666-6666-6666-000000000001");

        private static readonly Guid MembershipId = Guid.Parse("66666666-6666-6666-6666-000000000002");

        private static readonly Guid PartId = Guid.Parse("66666666-6666-6666-6666-000000000003");

        private static readonly Guid FeatureMembershipId = Guid.Parse("66666666-6666-6666-6666-000000000004");

        private static readonly Guid SubpartId = Guid.Parse("66666666-6666-6666-6666-000000000005");

        private static readonly Guid OtherOwnerId = Guid.Parse("66666666-6666-6666-6666-000000000006");

        private static readonly Guid CreatedMembershipId = Guid.Parse("66666666-6666-6666-6666-000000000007");

        private static readonly Guid CreatedPartId = Guid.Parse("66666666-6666-6666-6666-000000000008");

        private Mock<IChangeContext> context;

        private Namespace rootNamespace;

        private CascadeDeleteEffect effect;

        [SetUp]
        public void SetUp()
        {
            this.rootNamespace = new Namespace { Id = NamespaceId, OwnedRelationship = [MembershipId] };

            IElement[] tree =
            [
                this.rootNamespace,
                new OwningMembership { Id = MembershipId, OwningRelatedElement = NamespaceId, OwnedRelatedElement = [PartId] },
                new PartUsage { Id = PartId, OwningRelationship = MembershipId, OwnedRelationship = [FeatureMembershipId] },
                new FeatureMembership { Id = FeatureMembershipId, OwningRelatedElement = PartId, OwnedRelatedElement = [SubpartId] },
                new PartUsage { Id = SubpartId, OwningRelationship = FeatureMembershipId }
            ];

            this.context = new Mock<IChangeContext>(MockBehavior.Strict);
            this.context.Setup(context => context.PreviousState).Returns(tree.ToDictionary(element => element.Id, VersionOf));
            this.context.Setup(context => context.Change).Returns([Deletion(NamespaceId)]);

            this.effect = new CascadeDeleteEffect();
        }

        [Test]
        public async Task VerifyComputeAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.effect.ComputeAsync(null, this.rootNamespace, ChangeType.DELETED, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.effect.ComputeAsync(this.context.Object, null, ChangeType.DELETED, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That((await this.effect.ComputeAsync(this.context.Object, this.rootNamespace, ChangeType.UPDATED, CancellationToken.None)).Value, Is.Empty);
            }

            Assert.That(await this.DeletedIdentities(), Is.EqualTo([MembershipId, PartId, FeatureMembershipId, SubpartId]));

            this.context.Setup(context => context.Change).Returns([Deletion(NamespaceId), Deletion(FeatureMembershipId)]);

            Assert.That(await this.DeletedIdentities(), Is.EqualTo([MembershipId, PartId]));

            var moved = new PartUsage { Id = PartId, OwningRelationship = OtherOwnerId, OwnedRelationship = [FeatureMembershipId] };
            this.context.Setup(context => context.Change).Returns([Deletion(NamespaceId), VersionOf(moved)]);

            Assert.That(await this.DeletedIdentities(), Is.EqualTo([MembershipId]));

            var updatedInPlace = new PartUsage { Id = PartId, DeclaredName = "renamed", OwningRelationship = MembershipId };
            this.context.Setup(context => context.Change).Returns([Deletion(NamespaceId), VersionOf(updatedInPlace)]);

            var conflict = await this.effect.ComputeAsync(this.context.Object, this.rootNamespace, ChangeType.DELETED, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(conflict.FirstError.Code, Is.EqualTo(DependentUpdatedError.Code));
                Assert.That(conflict.FirstError.Metadata[DependentUpdatedError.IdentitiesMetadataKey], Is.EqualTo([PartId, NamespaceId]));
            }

            var createdMembership = new OwningMembership { Id = CreatedMembershipId, OwningRelatedElement = NamespaceId, OwnedRelatedElement = [CreatedPartId] };
            var createdPart = new PartUsage { Id = CreatedPartId, OwningRelationship = CreatedMembershipId };
            this.context.Setup(context => context.Change).Returns([Deletion(NamespaceId), VersionOf(createdMembership), VersionOf(createdPart)]);

            var created = await this.effect.ComputeAsync(this.context.Object, this.rootNamespace, ChangeType.DELETED, CancellationToken.None);

            Assert.That(created.FirstError.Metadata[DependentUpdatedError.IdentitiesMetadataKey], Is.EqualTo([CreatedMembershipId, NamespaceId]));
        }

        private static DataVersion Deletion(Guid identityId) => new() { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = identityId } };

        private static DataVersion VersionOf(IElement element) => new() { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = element.Id }, Payload = element };

        private async Task<List<Guid>> DeletedIdentities()
        {
            var deletions = await this.effect.ComputeAsync(this.context.Object, this.rootNamespace, ChangeType.DELETED, CancellationToken.None);

            Assert.That(deletions.Value, Has.All.Matches<DataVersion>(version => version.Payload == null));

            return [.. deletions.Value.Select(version => version.Identity.Id)];
        }
    }
}
