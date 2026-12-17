// ------------------------------------------------------------------------------------------------
//  <copyright file="PermissionServiceTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Permissions
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;

    [TestFixture]
    public class PermissionServiceTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Actor Host = new("the host service", ActorKind.Host);

        private Mock<IActorScope> actorScope;

        private Mock<IPermissionPolicy> allowing;

        private Mock<IPermissionPolicy> denying;

        [SetUp]
        public void SetUp()
        {
            this.actorScope = new Mock<IActorScope>();
            this.actorScope.Setup(scope => scope.Actor).Returns(Host);

            this.allowing = new Mock<IPermissionPolicy>();

            this.allowing.Setup(policy => policy.AuthorizeAsync(It.IsAny<Actor>(), It.IsAny<Guid>(), It.IsAny<ProjectOperation>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.denying = new Mock<IPermissionPolicy>();

            this.denying.Setup(policy => policy.AuthorizeAsync(It.IsAny<Actor>(), It.IsAny<Guid>(), It.IsAny<ProjectOperation>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Forbidden("policy.denied"));
        }

        [Test]
        public async Task VerifyAuthorizeAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new PermissionService(null, [this.allowing.Object]), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new PermissionService(this.actorScope.Object, null), Throws.TypeOf<ArgumentNullException>());
            }

            var withoutPolicy = await new PermissionService(this.actorScope.Object, []).AuthorizeAsync(ProjectId, ProjectOperation.Commit, CancellationToken.None);

            Assert.That(withoutPolicy.IsError, Is.False);

            var allowed = await new PermissionService(this.actorScope.Object, [this.allowing.Object]).AuthorizeAsync(ProjectId, ProjectOperation.Merge, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(allowed.IsError, Is.False);
                this.allowing.Verify(policy => policy.AuthorizeAsync(Host, ProjectId, ProjectOperation.Merge, It.IsAny<CancellationToken>()), Times.Once);
            }

            var denied = await new PermissionService(this.actorScope.Object, [this.denying.Object, this.allowing.Object])
                .AuthorizeAsync(ProjectId, ProjectOperation.Commit, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(denied.FirstError.Code, Is.EqualTo("policy.denied"));

                this.allowing.Verify(policy => policy.AuthorizeAsync(It.IsAny<Actor>(), It.IsAny<Guid>(), ProjectOperation.Commit, It.IsAny<CancellationToken>()),
                    Times.Never);
            }
        }
    }
}
