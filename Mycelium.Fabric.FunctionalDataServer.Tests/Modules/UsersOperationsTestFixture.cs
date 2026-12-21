// ------------------------------------------------------------------------------------------------
//  <copyright file="UsersOperationsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class UsersOperationsTestFixture
    {
        private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid OtherUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Error NotFound = Error.NotFound("thing.notFound", "the data store holds no such object");

        private CancellationTokenSource cancellation;

        private UsersOperations operations;

        private Mock<IUserService> userService;

        private User user;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.userService = new Mock<IUserService>();
            this.operations = new UsersOperations(this.userService.Object, new ThingPatcher(new Serializer(), new DeSerializer()));
            this.user = new User { Id = UserId, UserName = "before", Email = "user@example.org", ExternalIdentifier = "external" };

            this.userService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.user]));
        }

        [TearDown]
        public void TearDown()
        {
            this.cancellation.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            var thingPatcher = new Mock<IThingPatcher>().Object;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new UsersOperations(null, thingPatcher), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new UsersOperations(this.userService.Object, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(new UsersOperations(this.userService.Object, thingPatcher), Is.InstanceOf<IUsersOperations>());
            }
        }

        [Test]
        public async Task VerifyGetUsersAsync()
        {
            IReadOnlyList<IThing> users = [this.user];

            this.userService.Setup(service => service.ReadAllAsync(It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(users));

            var result = await this.operations.GetUsersAsync(true, false, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(users));

            this.userService.Verify(service => service.ReadAllAsync(It.Is<QueryParameter>(query => query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token),
                Times.Once);

            // An error of the service is passed on unchanged.
            this.userService.Setup(service => service.ReadAllAsync(It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>())).ReturnsAsync(NotFound);

            result = await this.operations.GetUsersAsync(false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));
        }

        [Test]
        public async Task VerifyGetUserAsync()
        {
            var result = await this.operations.GetUserAsync(UserId, false, true, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo([this.user]));

            this.userService.Verify(service => service.ReadByIdAsync(UserId, It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            // A not-found error of the service is passed on unchanged.
            this.userService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>())).ReturnsAsync(NotFound);

            result = await this.operations.GetUserAsync(UserId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));
        }

        [Test]
        public async Task VerifyUpdateUserAsync()
        {
            IReadOnlyList<IThing> updated = [this.user];

            this.userService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ErrorOrFactory.From(updated));

            var result = await this.operations.UpdateUserAsync(UserId, Patch("""{"userName":"after"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            // The stored user is read without includes, and the merged user, not the stored one, is updated.
            this.userService.Verify(service => service.ReadByIdAsync(UserId, It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            this.userService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1 && merged[0] != this.user
                && ((User)merged[0]).UserName == "after" && ((User)merged[0]).Email == "user@example.org"), this.cancellation.Token), Times.Once);

            // A patch that names another user is refused, and nothing more is updated.
            result = await this.operations.UpdateUserAsync(UserId, Patch($$"""{"@id":"{{OtherUserId}}"}"""), this.cancellation.Token);

            Assert.That(result.FirstError.Code, Is.EqualTo(RequestBodyErrors.PatchIdMismatchCode));

            this.userService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);

            await Assert.ThatAsync(() => this.operations.UpdateUserAsync(UserId, null, this.cancellation.Token), Throws.TypeOf<ArgumentNullException>());
        }

        private static ThingPatch<User> Patch(string json)
        {
            return new ThingPatch<User>(JsonNode.Parse(json).AsObject());
        }
    }
}
