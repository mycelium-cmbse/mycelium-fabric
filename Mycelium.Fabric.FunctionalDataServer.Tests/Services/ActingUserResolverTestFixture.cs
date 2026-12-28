// ------------------------------------------------------------------------------------------------
//  <copyright file="ActingUserResolverTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Services
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    using NUnit.Framework;

    [TestFixture]
    public class ActingUserResolverTestFixture
    {
        private const string ExternalIdentifier = "test-subject";

        private const string IndexName = "externalIdentifier";

        private CancellationTokenSource cancellation;

        private Mock<IUserService> userService;

        private Mock<IActingUserSetter> actingUserSetter;

        private ActingUserResolver resolver;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.userService = new Mock<IUserService>();
            this.actingUserSetter = new Mock<IActingUserSetter>();
            this.resolver = new ActingUserResolver(this.userService.Object, this.actingUserSetter.Object);
        }

        [TearDown]
        public void TearDown()
        {
            this.cancellation.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ActingUserResolver(null, this.actingUserSetter.Object), Throws.ArgumentNullException);
                Assert.That(() => new ActingUserResolver(this.userService.Object, null), Throws.ArgumentNullException);
                Assert.That(() => new ActingUserResolver(this.userService.Object, this.actingUserSetter.Object), Throws.Nothing);
            }
        }

        [Test]
        public async Task VerifyResolveAsync()
        {
            // A blank identifier is not read, and is no error.
            string[] blankIdentifiers = [null, string.Empty, " "];

            foreach (var blankIdentifier in blankIdentifiers)
            {
                var blank = await this.resolver.ResolveAsync(blankIdentifier, this.cancellation.Token);

                Assert.That(blank.IsError, Is.False);
            }

            this.userService.VerifyNoOtherCalls();

            // An identity without a stored user is no error either.
            this.SetupRead(ErrorOrFactory.From((IReadOnlyList<IThing>)[]));

            var unknown = await this.resolver.ResolveAsync(ExternalIdentifier, this.cancellation.Token);

            Assert.That(unknown.IsError, Is.False);

            List<Error> errors = [Error.Unexpected("store.unexpected", "the store broke"), Error.Failure("store.failure", "the store failed")];

            this.SetupRead(errors);

            var failed = await this.resolver.ResolveAsync(ExternalIdentifier, this.cancellation.Token);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failed.IsError, Is.True);
                Assert.That(failed.Errors, Is.EqualTo(errors));
            }

            this.actingUserSetter.VerifyNoOtherCalls();

            var user = new User { Id = Guid.NewGuid(), ExternalIdentifier = ExternalIdentifier };

            this.SetupRead(ErrorOrFactory.From((IReadOnlyList<IThing>)[user]));

            var resolved = await this.resolver.ResolveAsync(ExternalIdentifier, this.cancellation.Token);

            Assert.That(resolved.IsError, Is.False);

            this.actingUserSetter.Verify(setter => setter.SetActingUserId(user.Id), Times.Once);
            this.actingUserSetter.VerifyNoOtherCalls();

            // Each identifier that is not blank is read once, by its index and without the objects it references or contains.
            this.userService.Verify(service => service.ReadByIndexAsync(IndexName, ExternalIdentifier,
                It.Is<QueryParameter>(queryParameter => !queryParameter.IncludeReferenced && !queryParameter.IncludeComposed), this.cancellation.Token), Times.Exactly(3));

            this.userService.VerifyNoOtherCalls();
        }

        private void SetupRead(ErrorOr<IReadOnlyList<IThing>> result)
        {
            this.userService.Setup(service => service.ReadByIndexAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(result);
        }
    }
}
