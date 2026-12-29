// ------------------------------------------------------------------------------------------------
//  <copyright file="OrganizationsOperationsTestFixture.cs" company="Starion Group S.A.">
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
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class OrganizationsOperationsTestFixture
    {
        private static readonly Guid MemberId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid OtherOrganizationId = Guid.Parse("88888888-8888-8888-8888-888888888888");

        private static readonly Guid PolicyId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        private static readonly Guid UserId = Guid.Parse("99999999-9999-9999-9999-999999999999");

        private static readonly Error ActingUserMissing = Error.Unauthorized("actingUser.missing", "no acting user is recorded");

        private static readonly Error NotFound = Error.NotFound("thing.notFound", "the data store holds no such object");

        private CancellationTokenSource cancellation;

        private OrganizationsOperations operations;

        private Mock<IOrganizationService> organizationService;

        private Mock<IOrganizationMemberService> organizationMemberService;

        private Mock<IOrganizationPolicyService> organizationPolicyService;

        private Mock<IContainmentChainValidator> containmentChainValidator;

        private Organization stored;

        private OrganizationMember storedMember;

        private OrganizationPolicy storedPolicy;

        private IReadOnlyList<IThing> things;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.organizationService = new Mock<IOrganizationService>();
            this.organizationMemberService = new Mock<IOrganizationMemberService>();
            this.organizationPolicyService = new Mock<IOrganizationPolicyService>();
            this.containmentChainValidator = new Mock<IContainmentChainValidator>(MockBehavior.Strict);

            this.operations = new OrganizationsOperations(this.organizationService.Object, this.organizationMemberService.Object, this.organizationPolicyService.Object,
                new ThingPatcher(new Serializer(), new DeSerializer()), this.containmentChainValidator.Object);

            this.stored = new Organization
            {
                Id = OrganizationId,
                Name = "before",
                Description = "the stored organization",
                Policy = PolicyId,
                InvolvedUser = [MemberId]
            };

            this.storedMember = new OrganizationMember { Id = MemberId, OwningOrganization = OrganizationId };
            this.storedPolicy = new OrganizationPolicy { Id = PolicyId, OwningOrganization = OrganizationId };
            this.things = [this.stored];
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
            var validator = this.containmentChainValidator.Object;
            var organizations = this.organizationService.Object;
            var memberService = this.organizationMemberService.Object;
            var policyService = this.organizationPolicyService.Object;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new OrganizationsOperations(null, memberService, policyService, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new OrganizationsOperations(organizations, null, policyService, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new OrganizationsOperations(organizations, memberService, null, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new OrganizationsOperations(organizations, memberService, policyService, null, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new OrganizationsOperations(organizations, memberService, policyService, thingPatcher, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(new OrganizationsOperations(organizations, memberService, policyService, thingPatcher, validator), Is.InstanceOf<IOrganizationsOperations>());
            }
        }

        [Test]
        public async Task VerifyGetOrganizationsAsync()
        {
            this.organizationService.Setup(service => service.ReadAllAsync(It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(this.things));

            var result = await this.operations.GetOrganizationsAsync(true, false, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(this.things));

            this.organizationService.Verify(service => service.ReadAllAsync(
                It.Is<QueryParameter>(query => query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);

            // An error of the service is passed on unchanged.
            this.organizationService.Setup(service => service.ReadAllAsync(It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("store.unexpected", "the store broke"));

            result = await this.operations.GetOrganizationsAsync(false, true, this.cancellation.Token);

            Assert.That(result.FirstError, Is.EqualTo(Error.Unexpected("store.unexpected", "the store broke")));

            this.organizationService.Verify(service => service.ReadAllAsync(
                It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            this.organizationService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateOrganizationAsync()
        {
            this.organizationService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(this.things));

            var result = await this.operations.CreateOrganizationAsync(this.things, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(this.things));

            // No acting user is recorded yet, so the service refuses the creation; the refusal is passed on unchanged.
            this.organizationService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ActingUserMissing);

            result = await this.operations.CreateOrganizationAsync(this.things, this.cancellation.Token);

            Assert.That(result.FirstError, Is.EqualTo(ActingUserMissing));

            this.organizationService.Verify(service => service.CreateAsync(this.things, this.cancellation.Token), Times.Exactly(2));
            this.organizationService.VerifyNoOtherCalls();

            // A body with every class that can be created with an organization reaches the service as it is.
            IReadOnlyList<IThing> body = [this.storedPolicy, this.stored, this.storedMember];

            this.organizationService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(body));

            result = await this.operations.CreateOrganizationAsync(body, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(body));

            this.organizationService.Verify(service => service.CreateAsync(body, this.cancellation.Token), Times.Once);

            // An empty body, a body without an organization or with two, and a body with an object of another class are refused, and no service is called.
            this.organizationService.Invocations.Clear();

            IReadOnlyList<IThing>[] refusedBodies =
            [
                [],
                [this.storedPolicy, this.storedMember],
                [this.stored, new Organization { Id = OtherOrganizationId }],
                [this.stored, new User { Id = UserId }]
            ];

            foreach (var refusedBody in refusedBodies)
            {
                result = await this.operations.CreateOrganizationAsync(refusedBody, this.cancellation.Token);

                Assert.That(result.FirstError.Code, Is.EqualTo(OperationErrors.BodyInvalidCode));
            }

            this.organizationService.VerifyNoOtherCalls();
            this.organizationMemberService.VerifyNoOtherCalls();
            this.organizationPolicyService.VerifyNoOtherCalls();

            await Assert.ThatAsync(() => this.operations.CreateOrganizationAsync(null, this.cancellation.Token), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyGetOrganizationAsync()
        {
            this.organizationService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(this.things));

            var result = await this.operations.GetOrganizationAsync(OrganizationId, true, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(this.things));

            this.organizationService.Verify(service => service.ReadByIdAsync(OrganizationId,
                It.Is<QueryParameter>(query => query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            // A not-found error of the service is passed on unchanged.
            var notFound = Error.NotFound("organization.notFound", "no such organization");

            this.organizationService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(notFound);

            result = await this.operations.GetOrganizationAsync(OrganizationId, false, false, this.cancellation.Token);

            Assert.That(result.FirstError, Is.EqualTo(notFound));

            this.organizationService.Verify(service => service.ReadByIdAsync(OrganizationId,
                It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);

            this.organizationService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyDeleteOrganizationAsync()
        {
            this.organizationService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var result = await this.operations.DeleteOrganizationAsync(OrganizationId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            // A not-found error of the service is passed on unchanged.
            var notFound = Error.NotFound("organization.notFound", "no such organization");

            this.organizationService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(notFound);

            result = await this.operations.DeleteOrganizationAsync(OrganizationId, this.cancellation.Token);

            Assert.That(result.FirstError, Is.EqualTo(notFound));

            this.organizationService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == OrganizationId), this.cancellation.Token),
                Times.Exactly(2));

            this.organizationService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateOrganizationAsync()
        {
            IReadOnlyList<IThing> updated = [new Organization { Id = OrganizationId, Name = "after" }];

            this.organizationService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(this.things));

            this.organizationService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(updated));

            var result = await this.operations.UpdateOrganizationAsync(OrganizationId, Patch<Organization>("""{"name":"after"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            // The stored object is read without includes, and the merged object, not the stored one, is updated.
            this.organizationService.Verify(service => service.ReadByIdAsync(OrganizationId,
                It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);

            this.organizationService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1 && merged[0] != this.stored
                && ((Organization)merged[0]).Id == OrganizationId && ((Organization)merged[0]).Name == "after"
                && ((Organization)merged[0]).Description == "the stored organization" && ((Organization)merged[0]).Policy == PolicyId), this.cancellation.Token), Times.Once);

            // The error of an update, such as the refusal for lack of an acting user, is passed on unchanged.
            this.organizationService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(ActingUserMissing);

            result = await this.operations.UpdateOrganizationAsync(OrganizationId, Patch<Organization>("""{"name":"after"}"""), this.cancellation.Token);

            Assert.That(result.FirstError, Is.EqualTo(ActingUserMissing));

            // A patch the patcher rejects is passed on, and nothing is updated.
            this.organizationService.Invocations.Clear();

            result = await this.operations.UpdateOrganizationAsync(OrganizationId, Patch<Organization>($$"""{"@id":"{{MemberId}}"}"""), this.cancellation.Token);

            Assert.That(result.FirstError.Code, Is.EqualTo(RequestBodyErrors.PatchIdMismatchCode));

            this.organizationService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Never);

            // An organization that does not exist is not found, and nothing is updated.
            var notFound = Error.NotFound("organization.notFound", "no such organization");

            this.organizationService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(notFound);

            result = await this.operations.UpdateOrganizationAsync(OrganizationId, Patch<Organization>("""{"name":"after"}"""), this.cancellation.Token);

            Assert.That(result.FirstError, Is.EqualTo(notFound));

            this.organizationService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Never);

            await Assert.ThatAsync(() => this.operations.UpdateOrganizationAsync(OrganizationId, null, this.cancellation.Token), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyGetOrganizationMembersAsync()
        {
            IReadOnlyList<IThing> members = [this.storedMember];

            this.SetUpOrganizationRead(ErrorOrFactory.From(this.things));

            this.organizationMemberService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(members));

            var result = await this.operations.GetOrganizationMembersAsync(OrganizationId, true, false, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(members));

            // The members are those the stored list of involved users of the organization names.
            this.VerifyOrganizationRead();

            this.organizationMemberService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == MemberId),
                It.Is<QueryParameter>(query => query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);

            // An organization that does not exist is not found, and no member is read.
            this.organizationMemberService.Invocations.Clear();
            this.SetUpOrganizationRead(NotFound);

            result = await this.operations.GetOrganizationMembersAsync(OrganizationId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.organizationMemberService.VerifyNoOtherCalls();
            this.organizationPolicyService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddOrganizationMemberAsync()
        {
            var member = new OrganizationMember { Id = MemberId, User = UserId };
            IReadOnlyList<IThing> created = [member];

            this.SetUpOrganizationRead(ErrorOrFactory.From(this.things));

            this.organizationMemberService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(created));

            var result = await this.operations.AddOrganizationMemberAsync(OrganizationId, member, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(created));

            // The organization is read first, and the membership is created with the organization of the route as its owner.
            this.VerifyOrganizationRead();

            this.organizationMemberService.Verify(service => service.CreateAsync(It.Is<IReadOnlyList<IThing>>(things => things.Count == 1 && things[0] == member
                && ((OrganizationMember)things[0]).OwningOrganization == OrganizationId), this.cancellation.Token), Times.Once);

            // A membership of another organization is refused, and nothing is created.
            this.organizationMemberService.Invocations.Clear();

            result = await this.operations.AddOrganizationMemberAsync(OrganizationId, new OrganizationMember { Id = MemberId, OwningOrganization = OtherOrganizationId },
                this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(MemberId, OtherOrganizationId, OrganizationId)]));

            this.organizationMemberService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateOrganizationMemberAsync()
        {
            IReadOnlyList<IThing> updated = [this.storedMember];

            this.SetUpMemberRead(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.storedMember]));

            this.organizationMemberService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(updated));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.UpdateOrganizationMemberAsync(OrganizationId, MemberId, Patch<OrganizationMember>($$"""{"user":"{{UserId}}"}"""),
                this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            // The member, not the organization, is read and validated against the route, and the merged member is updated.
            this.containmentChainValidator.VerifyValidated(this.storedMember, this.cancellation.Token, OrganizationId);

            this.organizationMemberService.Verify(service => service.ReadByIdAsync(MemberId, It.IsAny<QueryParameter>(), this.cancellation.Token), Times.Once);

            this.organizationMemberService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((OrganizationMember)merged[0]).User == UserId && ((OrganizationMember)merged[0]).OwningOrganization == OrganizationId), this.cancellation.Token),
                Times.Once);

            this.organizationService.VerifyNoOtherCalls();

            // The error of a route that does not hold is passed on unchanged, and nothing more is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.UpdateOrganizationMemberAsync(OrganizationId, MemberId, Patch<OrganizationMember>($$"""{"user":"{{UserId}}"}"""),
                this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.organizationMemberService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyRemoveOrganizationMemberAsync()
        {
            this.SetUpMemberRead(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.storedMember]));

            this.organizationMemberService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.RemoveOrganizationMemberAsync(OrganizationId, MemberId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.organizationMemberService.Verify(service => service.ReadByIdAsync(MemberId, It.IsAny<QueryParameter>(), this.cancellation.Token), Times.Once);

            this.organizationMemberService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == MemberId),
                this.cancellation.Token), Times.Once);

            this.organizationService.VerifyNoOtherCalls();

            this.containmentChainValidator.VerifyValidated(this.storedMember, this.cancellation.Token, OrganizationId);

            // The error of a route that does not hold is passed on unchanged, and nothing more is deleted.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.RemoveOrganizationMemberAsync(OrganizationId, MemberId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.organizationMemberService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyGetOrganizationPolicyAsync()
        {
            IReadOnlyList<IThing> policies = [this.storedPolicy];

            this.SetUpOrganizationRead(ErrorOrFactory.From(this.things));

            this.organizationPolicyService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(policies));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.GetOrganizationPolicyAsync(OrganizationId, false, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(policies));

            // The policy read is the one the stored policy reference of the organization names, with the include flags of the request.
            this.VerifyOrganizationRead();

            this.organizationPolicyService.Verify(service => service.ReadByIdAsync(PolicyId,
                It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            this.containmentChainValidator.VerifyValidated(this.storedPolicy, this.cancellation.Token, OrganizationId);

            // The error of a route that does not hold is passed on unchanged.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.GetOrganizationPolicyAsync(OrganizationId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            // An organization that does not exist is not found, and no policy is read.
            this.organizationPolicyService.Invocations.Clear();
            this.SetUpOrganizationRead(NotFound);

            result = await this.operations.GetOrganizationPolicyAsync(OrganizationId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.organizationPolicyService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateOrganizationPolicyAsync()
        {
            IReadOnlyList<IThing> updated = [this.storedPolicy];

            this.SetUpOrganizationRead(ErrorOrFactory.From(this.things));

            this.organizationPolicyService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.storedPolicy]));

            this.organizationPolicyService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(updated));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.UpdateOrganizationPolicyAsync(OrganizationId, Patch<OrganizationPolicy>("""{"allowProjectCreation":true}"""),
                this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            // The policy patched is the one the stored policy reference of the organization names.
            this.VerifyOrganizationRead();

            this.organizationPolicyService.Verify(service => service.ReadByIdAsync(PolicyId, It.IsAny<QueryParameter>(), this.cancellation.Token), Times.Once);

            this.organizationPolicyService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((OrganizationPolicy)merged[0]).Id == PolicyId && ((OrganizationPolicy)merged[0]).AllowProjectCreation
                && ((OrganizationPolicy)merged[0]).OwningOrganization == OrganizationId), this.cancellation.Token), Times.Once);

            this.containmentChainValidator.VerifyValidated(this.storedPolicy, this.cancellation.Token, OrganizationId);

            // The error of a route that does not hold is passed on unchanged, and nothing more is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.UpdateOrganizationPolicyAsync(OrganizationId, Patch<OrganizationPolicy>("""{"allowProjectCreation":true}"""),
                this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.organizationPolicyService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);

            // An organization that does not exist is not found, and no policy is read or updated.
            this.organizationPolicyService.Invocations.Clear();
            this.SetUpOrganizationRead(NotFound);

            result = await this.operations.UpdateOrganizationPolicyAsync(OrganizationId, Patch<OrganizationPolicy>("""{"allowProjectCreation":true}"""),
                this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.organizationPolicyService.VerifyNoOtherCalls();

            await Assert.ThatAsync(() => this.operations.UpdateOrganizationPolicyAsync(OrganizationId, null, this.cancellation.Token), Throws.TypeOf<ArgumentNullException>());
        }

        private static ThingPatch<TThing> Patch<TThing>(string json) where TThing : class, IThing
        {
            return new ThingPatch<TThing>(JsonNode.Parse(json).AsObject());
        }

        private void SetUpMemberRead(ErrorOr<IReadOnlyList<IThing>> read)
        {
            this.organizationMemberService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(read);
        }

        private void SetUpOrganizationRead(ErrorOr<IReadOnlyList<IThing>> read)
        {
            this.organizationService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(read);
        }

        private void VerifyOrganizationRead()
        {
            this.organizationService.Verify(service => service.ReadByIdAsync(OrganizationId,
                It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);
        }
    }
}
