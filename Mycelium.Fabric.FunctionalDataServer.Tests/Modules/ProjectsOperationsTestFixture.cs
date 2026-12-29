// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectsOperationsTestFixture.cs" company="Starion Group S.A.">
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
    public class ProjectsOperationsTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid OtherProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid MemberId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OwnershipId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid RuleId = Guid.Parse("55555555-5555-5555-5555-555555555555");

        private static readonly Guid UserId = Guid.Parse("66666666-6666-6666-6666-666666666666");

        private static readonly Guid PolicyId = Guid.Parse("77777777-7777-7777-7777-777777777777");

        private static readonly Error NotFound = Error.NotFound("thing.notFound", "the data store holds no such object");

        private CancellationTokenSource cancellation;

        private ProjectsOperations operations;

        private Mock<IFunctionalProjectService> functionalProjectService;

        private Mock<IProjectMemberService> projectMemberService;

        private Mock<IOwnershipService> ownershipService;

        private Mock<IBranchProtectionRuleService> branchProtectionRuleService;

        private Mock<IContainmentChainValidator> containmentChainValidator;

        private FunctionalProject project;

        private ProjectMember member;

        private Ownership ownership;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.functionalProjectService = new Mock<IFunctionalProjectService>();
            this.projectMemberService = new Mock<IProjectMemberService>();
            this.ownershipService = new Mock<IOwnershipService>();
            this.branchProtectionRuleService = new Mock<IBranchProtectionRuleService>();
            this.containmentChainValidator = new Mock<IContainmentChainValidator>(MockBehavior.Strict);

            this.operations = new ProjectsOperations(this.functionalProjectService.Object, this.projectMemberService.Object, this.ownershipService.Object,
                this.branchProtectionRuleService.Object, new ThingPatcher(new Serializer(), new DeSerializer()), this.containmentChainValidator.Object);

            this.project = new FunctionalProject { Id = ProjectId, Name = "before", Description = "the project", Involves = [MemberId], Defines = [OwnershipId], BranchRules = [RuleId] };
            this.member = new ProjectMember { Id = MemberId, OwningProject = ProjectId };
            this.ownership = new Ownership { Id = OwnershipId, OwningProject = ProjectId, Name = "before", ShortName = "before", Description = "the ownership" };

            this.functionalProjectService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.project]));
        }

        [TearDown]
        public void TearDown()
        {
            this.cancellation.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            var projects = this.functionalProjectService.Object;
            var members = this.projectMemberService.Object;
            var ownerships = this.ownershipService.Object;
            var rules = this.branchProtectionRuleService.Object;
            var thingPatcher = new Mock<IThingPatcher>().Object;
            var validator = this.containmentChainValidator.Object;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ProjectsOperations(null, members, ownerships, rules, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ProjectsOperations(projects, null, ownerships, rules, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ProjectsOperations(projects, members, null, rules, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ProjectsOperations(projects, members, ownerships, null, thingPatcher, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ProjectsOperations(projects, members, ownerships, rules, null, validator), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ProjectsOperations(projects, members, ownerships, rules, thingPatcher, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(new ProjectsOperations(projects, members, ownerships, rules, thingPatcher, validator), Is.InstanceOf<IProjectsOperations>());
            }
        }

        [Test]
        public async Task VerifyGetProjectsAsync()
        {
            IReadOnlyList<IThing> projects = [this.project];

            this.functionalProjectService.Setup(service => service.ReadAllAsync(It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(projects));

            var result = await this.operations.GetProjectsAsync(true, false, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(projects));

            this.functionalProjectService.Verify(service => service.ReadAllAsync(It.Is<QueryParameter>(query => query.IncludeReferenced && !query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            // An error of the service is passed on unchanged.
            this.functionalProjectService.Setup(service => service.ReadAllAsync(It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>())).ReturnsAsync(NotFound);

            result = await this.operations.GetProjectsAsync(false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));
        }

        [Test]
        public async Task VerifyCreateProjectAsync()
        {
            IReadOnlyList<IThing> things = [this.project, new FunctionalProjectPolicy { Id = PolicyId }, this.member, this.ownership, new BranchProtectionRule { Id = RuleId }];

            this.functionalProjectService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(things));

            var result = await this.operations.CreateProjectAsync(things, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(things));

            // The body, with an object of every class that can be created with a project, is passed to the service as it is.
            this.functionalProjectService.Verify(service => service.CreateAsync(things, this.cancellation.Token), Times.Once);

            this.functionalProjectService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>())).ReturnsAsync(NotFound);

            result = await this.operations.CreateProjectAsync(things, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            // An empty body, a body without a project or with two, and a body with an object of another class are refused, and no service is called.
            this.functionalProjectService.Invocations.Clear();

            IReadOnlyList<IThing>[] refusedBodies =
            [
                [],
                [this.member, this.ownership],
                [this.project, new FunctionalProject { Id = OtherProjectId }],
                [this.project, new User { Id = UserId }]
            ];

            foreach (var refusedBody in refusedBodies)
            {
                result = await this.operations.CreateProjectAsync(refusedBody, this.cancellation.Token);

                Assert.That(result.FirstError.Code, Is.EqualTo(OperationErrors.BodyInvalidCode));
            }

            this.functionalProjectService.VerifyNoOtherCalls();
            this.projectMemberService.VerifyNoOtherCalls();
            this.ownershipService.VerifyNoOtherCalls();
            this.branchProtectionRuleService.VerifyNoOtherCalls();

            await Assert.ThatAsync(() => this.operations.CreateProjectAsync(null, this.cancellation.Token), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyGetProjectAsync()
        {
            var result = await this.operations.GetProjectAsync(ProjectId, false, true, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo([this.project]));

            this.functionalProjectService.Verify(service => service.ReadByIdAsync(ProjectId, It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed),
                this.cancellation.Token), Times.Once);

            this.SetUpProjectRead(NotFound);

            result = await this.operations.GetProjectAsync(ProjectId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));
        }

        [Test]
        public async Task VerifyDeleteProjectAsync()
        {
            this.functionalProjectService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var result = await this.operations.DeleteProjectAsync(ProjectId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.functionalProjectService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == ProjectId), this.cancellation.Token),
                Times.Once);

            this.functionalProjectService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(NotFound);

            result = await this.operations.DeleteProjectAsync(ProjectId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));
        }

        [Test]
        public async Task VerifyUpdateProjectAsync()
        {
            IReadOnlyList<IThing> updated = [this.project];

            this.functionalProjectService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(updated));

            var result = await this.operations.UpdateProjectAsync(ProjectId, Patch<FunctionalProject>("""{"name":"after"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            this.VerifyProjectRead();

            this.functionalProjectService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((FunctionalProject)merged[0]).Id == ProjectId && ((FunctionalProject)merged[0]).Name == "after"), this.cancellation.Token), Times.Once);

            // A project that does not exist is not found, and nothing is updated.
            this.SetUpProjectRead(NotFound);

            result = await this.operations.UpdateProjectAsync(ProjectId, Patch<FunctionalProject>("""{"name":"after"}"""), this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.functionalProjectService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyGetBranchProtectionRulesAsync()
        {
            IReadOnlyList<IThing> rules = [new BranchProtectionRule { Id = RuleId, OwningProject = ProjectId }];

            this.branchProtectionRuleService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(rules));

            var result = await this.operations.GetBranchProtectionRulesAsync(ProjectId, true, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(rules));

            // The rules are those the stored list of branch rules of the project names.
            this.VerifyProjectRead();

            this.branchProtectionRuleService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == RuleId),
                It.Is<QueryParameter>(query => query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            // A project that does not exist is not found, and no rule is read.
            this.branchProtectionRuleService.Invocations.Clear();
            this.SetUpProjectRead(NotFound);

            result = await this.operations.GetBranchProtectionRulesAsync(ProjectId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.branchProtectionRuleService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyGetProjectMembersAsync()
        {
            IReadOnlyList<IThing> members = [this.member];

            this.projectMemberService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(members));

            var result = await this.operations.GetProjectMembersAsync(ProjectId, false, true, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(members));

            // The members are those the stored list of involved members of the project names.
            this.VerifyProjectRead();

            this.projectMemberService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == MemberId),
                It.Is<QueryParameter>(query => !query.IncludeReferenced && query.IncludeComposed), this.cancellation.Token), Times.Once);

            this.projectMemberService.Invocations.Clear();
            this.SetUpProjectRead(NotFound);

            result = await this.operations.GetProjectMembersAsync(ProjectId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.projectMemberService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyAddProjectMemberAsync()
        {
            var added = new ProjectMember { Id = MemberId, User = UserId };
            IReadOnlyList<IThing> created = [added];

            this.projectMemberService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(created));

            var result = await this.operations.AddProjectMemberAsync(ProjectId, added, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(created));

            // The project is read first, and the membership is created with the project of the route as its owner.
            this.VerifyProjectRead();

            this.projectMemberService.Verify(service => service.CreateAsync(It.Is<IReadOnlyList<IThing>>(things => things.Count == 1 && things[0] == added
                && ((ProjectMember)things[0]).OwningProject == ProjectId), this.cancellation.Token), Times.Once);

            // A membership of another project is refused, and nothing is created.
            this.projectMemberService.Invocations.Clear();

            result = await this.operations.AddProjectMemberAsync(ProjectId, new ProjectMember { Id = MemberId, OwningProject = OtherProjectId }, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(MemberId, OtherProjectId, ProjectId)]));

            this.projectMemberService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateProjectMemberAsync()
        {
            IReadOnlyList<IThing> updated = [this.member];

            this.projectMemberService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.member]));

            this.projectMemberService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(updated));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.UpdateProjectMemberAsync(ProjectId, MemberId, Patch<ProjectMember>($$"""{"user":"{{UserId}}"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            this.projectMemberService.Verify(service => service.ReadByIdAsync(MemberId, It.IsAny<QueryParameter>(), this.cancellation.Token), Times.Once);

            this.projectMemberService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((ProjectMember)merged[0]).User == UserId && ((ProjectMember)merged[0]).OwningProject == ProjectId), this.cancellation.Token), Times.Once);

            this.functionalProjectService.VerifyNoOtherCalls();

            this.containmentChainValidator.VerifyValidated(this.member, this.cancellation.Token, ProjectId);

            // The error of a route that does not hold is passed on unchanged, and nothing more is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.UpdateProjectMemberAsync(ProjectId, MemberId, Patch<ProjectMember>($$"""{"user":"{{UserId}}"}"""), this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.projectMemberService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyRemoveProjectMemberAsync()
        {
            this.projectMemberService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.member]));

            this.projectMemberService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.RemoveProjectMemberAsync(ProjectId, MemberId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.projectMemberService.Verify(service => service.ReadByIdAsync(MemberId, It.IsAny<QueryParameter>(), this.cancellation.Token), Times.Once);

            this.projectMemberService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == MemberId), this.cancellation.Token),
                Times.Once);

            this.functionalProjectService.VerifyNoOtherCalls();

            this.containmentChainValidator.VerifyValidated(this.member, this.cancellation.Token, ProjectId);

            // The error of a route that does not hold is passed on unchanged, and nothing more is deleted.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.RemoveProjectMemberAsync(ProjectId, MemberId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.projectMemberService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyGetProjectOwnershipsAsync()
        {
            IReadOnlyList<IThing> ownerships = [this.ownership];

            this.ownershipService.Setup(service => service.ReadByIdsAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(ownerships));

            var result = await this.operations.GetProjectOwnershipsAsync(ProjectId, true, false, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(ownerships));

            // The ownerships are those the stored list of defined ownerships of the project names.
            this.VerifyProjectRead();

            this.ownershipService.Verify(service => service.ReadByIdsAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == OwnershipId),
                It.Is<QueryParameter>(query => query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);

            this.ownershipService.Invocations.Clear();
            this.SetUpProjectRead(NotFound);

            result = await this.operations.GetProjectOwnershipsAsync(ProjectId, false, false, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.ownershipService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyCreateProjectOwnershipAsync()
        {
            var defined = new Ownership { Id = OwnershipId, Name = "the ownership" };
            IReadOnlyList<IThing> created = [defined];

            this.ownershipService.Setup(service => service.CreateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(created));

            var result = await this.operations.CreateProjectOwnershipAsync(ProjectId, defined, this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(created));

            this.VerifyProjectRead();

            this.ownershipService.Verify(service => service.CreateAsync(It.Is<IReadOnlyList<IThing>>(things => things.Count == 1 && things[0] == defined
                && ((Ownership)things[0]).OwningProject == ProjectId), this.cancellation.Token), Times.Once);

            // A project that does not exist is not found, and nothing is created.
            this.ownershipService.Invocations.Clear();
            this.SetUpProjectRead(NotFound);

            result = await this.operations.CreateProjectOwnershipAsync(ProjectId, new Ownership { Id = OwnershipId }, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([NotFound]));

            this.ownershipService.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyUpdateProjectOwnershipAsync()
        {
            IReadOnlyList<IThing> updated = [this.ownership];

            this.ownershipService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.ownership]));

            this.ownershipService.Setup(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(updated));

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.UpdateProjectOwnershipAsync(ProjectId, OwnershipId, Patch<Ownership>("""{"name":"after"}"""), this.cancellation.Token);

            Assert.That(result.Value, Is.SameAs(updated));

            this.ownershipService.Verify(service => service.ReadByIdAsync(OwnershipId, It.IsAny<QueryParameter>(), this.cancellation.Token), Times.Once);

            this.ownershipService.Verify(service => service.UpdateAsync(It.Is<IReadOnlyList<IThing>>(merged => merged.Count == 1
                && ((Ownership)merged[0]).Name == "after" && ((Ownership)merged[0]).OwningProject == ProjectId), this.cancellation.Token), Times.Once);

            this.containmentChainValidator.VerifyValidated(this.ownership, this.cancellation.Token, ProjectId);

            // A patch that moves the ownership to another project is refused, and nothing more is updated.
            result = await this.operations.UpdateProjectOwnershipAsync(ProjectId, OwnershipId, Patch<Ownership>($$"""{"owningProject":"{{OtherProjectId}}"}"""),
                this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([OperationErrors.OwnerMismatch(OwnershipId, OtherProjectId, ProjectId)]));

            // The error of a route that does not hold is passed on unchanged, and nothing more is updated.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.UpdateProjectOwnershipAsync(ProjectId, OwnershipId, Patch<Ownership>("""{"name":"after"}"""), this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.ownershipService.Verify(service => service.UpdateAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyDeleteProjectOwnershipAsync()
        {
            this.ownershipService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<IThing>>([this.ownership]));

            this.ownershipService.Setup(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            this.containmentChainValidator.SetUpValidation(Result.Success);

            var result = await this.operations.DeleteProjectOwnershipAsync(ProjectId, OwnershipId, this.cancellation.Token);

            Assert.That(result.Value, Is.EqualTo(Result.Deleted));

            this.ownershipService.Verify(service => service.ReadByIdAsync(OwnershipId, It.IsAny<QueryParameter>(), this.cancellation.Token), Times.Once);

            this.ownershipService.Verify(service => service.DeleteAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.Count == 1 && ids[0] == OwnershipId), this.cancellation.Token),
                Times.Once);

            this.containmentChainValidator.VerifyValidated(this.ownership, this.cancellation.Token, ProjectId);

            // The error of a route that does not hold is passed on unchanged, and nothing more is deleted.
            this.containmentChainValidator.SetUpValidation(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            result = await this.operations.DeleteProjectOwnershipAsync(ProjectId, OwnershipId, this.cancellation.Token);

            Assert.That(result.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));

            this.ownershipService.Verify(service => service.DeleteAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        private static ThingPatch<TThing> Patch<TThing>(string json) where TThing : class, IThing
        {
            return new ThingPatch<TThing>(JsonNode.Parse(json).AsObject());
        }

        private void SetUpProjectRead(ErrorOr<IReadOnlyList<IThing>> read)
        {
            this.functionalProjectService.Setup(service => service.ReadByIdAsync(It.IsAny<Guid>(), It.IsAny<QueryParameter>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(read);
        }

        private void VerifyProjectRead()
        {
            this.functionalProjectService.Verify(service => service.ReadByIdAsync(ProjectId,
                It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed), this.cancellation.Token), Times.Once);
        }
    }
}
