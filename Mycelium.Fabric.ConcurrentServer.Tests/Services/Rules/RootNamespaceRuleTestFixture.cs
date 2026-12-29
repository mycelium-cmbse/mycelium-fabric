// ------------------------------------------------------------------------------------------------
//  <copyright file="RootNamespaceRuleTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Rules
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Services;
    using Mycelium.Fabric.ConcurrentServer.Services.Rules;

    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class RootNamespaceRuleTestFixture
    {
        private static readonly Guid OwnerId = Guid.Parse("55555555-5555-5555-5555-000000000001");

        private Mock<IPreviousState> previousState;

        private Mock<IChangeContext> context;

        private Dictionary<Guid, DataVersion> previous;

        private RootNamespaceRule rule;

        [SetUp]
        public void SetUp()
        {
            this.previous = [];
            this.previousState = new Mock<IPreviousState>(MockBehavior.Strict);

            this.previousState.Setup(state => state.ReadAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success);

            this.previousState.Setup(state => state.Find(It.IsAny<Guid>())).Returns((Guid identityId) => this.previous.GetValueOrDefault(identityId));

            this.context = new Mock<IChangeContext>(MockBehavior.Strict);
            this.context.Setup(context => context.PreviousState).Returns(this.previousState.Object);

            this.rule = new RootNamespaceRule();
        }

        [Test]
        public async Task VerifyValidateAsync()
        {
            var created = new Dependency { Id = Guid.NewGuid() };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.rule.ValidateAsync(null, created, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.rule.ValidateAsync(this.context.Object, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(this.rule.Phase, Is.EqualTo(RulePhase.Constraint));
            }

            var unowned = await this.rule.ValidateAsync(this.context.Object, created, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unowned.FirstError.Code, Is.EqualTo(OwnershipError.RootCode));
                Assert.That(unowned.FirstError.Description, Does.Contain(created.Id.ToString()));
                Assert.That((await this.rule.ValidateAsync(this.context.Object, new Namespace { Id = Guid.NewGuid() }, CancellationToken.None)).IsError, Is.False);

                Assert.That((await this.rule.ValidateAsync(this.context.Object, new Dependency { Id = Guid.NewGuid(), OwningRelatedElement = OwnerId }, CancellationToken.None))
                    .IsError, Is.False);
            }

            var legacy = new Dependency { Id = Guid.NewGuid() };
            this.previous[legacy.Id] = new DataVersion { Payload = new Dependency { Id = legacy.Id } };

            var movedOut = new Dependency { Id = Guid.NewGuid() };
            this.previous[movedOut.Id] = new DataVersion { Payload = new Dependency { Id = movedOut.Id, OwningRelatedElement = OwnerId } };

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.rule.ValidateAsync(this.context.Object, legacy, CancellationToken.None)).IsError, Is.False);
                Assert.That((await this.rule.ValidateAsync(this.context.Object, movedOut, CancellationToken.None)).FirstError.Code, Is.EqualTo(OwnershipError.RootCode));
            }

            this.previousState.Setup(state => state.ReadAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("store.failed"));

            Assert.That((await this.rule.ValidateAsync(this.context.Object, created, CancellationToken.None)).FirstError.Code, Is.EqualTo("store.failed"));
        }
    }
}
