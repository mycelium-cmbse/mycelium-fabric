// ------------------------------------------------------------------------------------------------
//  <copyright file="ActorScopeTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Permissions
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;

    [TestFixture]
    public class ActorScopeTestFixture
    {
        private static readonly Actor Host = new("the host service", ActorKind.Host);

        private static readonly Actor OtherHost = new("another host service", ActorKind.Host);

        [Test]
        public void VerifyEnter()
        {
            var scope = new ActorScope();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(scope.Actor, Is.SameAs(Actor.Anonymous));
                Assert.That(scope.Actor.Kind, Is.EqualTo(ActorKind.User));
                Assert.That(() => scope.Enter(null), Throws.TypeOf<ArgumentNullException>());
            }

            var exit = scope.Enter(Host);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(scope.Actor, Is.SameAs(Host));
                Assert.That(() => scope.Enter(OtherHost), Throws.TypeOf<InvalidOperationException>());
            }

            exit.Dispose();

            Assert.That(scope.Actor, Is.SameAs(Actor.Anonymous));

            // A stale handle must not leave the scope entered after it.
            using (scope.Enter(OtherHost))
            {
                Assert.That(exit.Dispose, Throws.Nothing);
                Assert.That(scope.Actor, Is.SameAs(OtherHost));
            }
        }
    }
}
