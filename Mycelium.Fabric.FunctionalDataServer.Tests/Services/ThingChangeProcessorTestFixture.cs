// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingChangeProcessorTestFixture.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    using NUnit.Framework;

    [TestFixture]
    public class ThingChangeProcessorTestFixture
    {
        private const string ClassKind = "FunctionalProject";

        private const string PolicyClassKind = "FunctionalProjectPolicy";

        private static readonly string[] ContainmentErrorCodes = ["thing.owner.missing", "thing.reference.unknown"];

        private static readonly string[] CreateSteps =
        [
            $"StoreCreateAsync {ClassKind}", $"StoreCreateAsync {PolicyClassKind}", $"ApplyOppositeCollectionsAsync {ClassKind}",
            $"ApplyOppositeCollectionsAsync {PolicyClassKind}", "CommitAsync"
        ];

        private static readonly string[] UpdateSteps = [$"StoreUpdateAsync {ClassKind}", $"ApplyOppositeCollectionsAsync {ClassKind}", "CommitAsync"];

        private readonly Guid actingUserId = Guid.NewGuid();
        private readonly Guid organizationId = Guid.NewGuid();
        private Mock<IThingRepository> thingRepository;
        private Mock<IThingServiceProvider> thingServiceProvider;
        private Mock<IThingService> projectService;
        private Mock<IThingService> policyService;
        private Mock<IDatabaseHandler> databaseHandler;
        private Mock<ITransactionScope> transactionScope;
        private Mock<IDataStoreTransaction> transaction;
        private Mock<IManagedValueProvider> managedValueProvider;
        private FakeLogger<ThingChangeProcessor> logger;
        private List<IThing> storedThings;
        private List<string> steps;
        private ThingChangeProcessor processor;

        [SetUp]
        public void SetUp()
        {
            this.steps = [];
            this.transaction = new Mock<IDataStoreTransaction>();
            this.transactionScope = new Mock<ITransactionScope>(MockBehavior.Strict);
            this.transactionScope.Setup(scope => scope.Transaction).Returns(this.transaction.Object);

            this.transactionScope.Setup(scope => scope.CommitAsync(It.IsAny<CancellationToken>())).Callback(() => this.steps.Add("CommitAsync"))
                .ReturnsAsync(Result.Success);

            this.transactionScope.Setup(scope => scope.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            this.transactionScope.Setup(scope => scope.DisposeAsync()).Returns(ValueTask.CompletedTask);
            this.databaseHandler = new Mock<IDatabaseHandler>();

            this.databaseHandler.Setup(handler => handler.BeginTransactionAsync(It.IsAny<TransactionMode>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(this.transactionScope.Object);

            this.storedThings = [new Organization { Id = this.organizationId }];
            this.thingRepository = new Mock<IThingRepository>();

            this.thingRepository.Setup(repository => repository.ReadByTypeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, string _, IReadOnlyList<Guid> ids, CancellationToken _) => [.. this.storedThings.Where(thing => ids.Contains(thing.Id))]);

            this.thingRepository.Setup(repository => repository.ReadClassKindsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IReadOnlyList<Guid> ids, CancellationToken _) =>
                    [.. this.storedThings.Where(thing => ids.Contains(thing.Id)).Select(thing => (thing.Id, thing.GetType().Name))]);

            this.thingRepository.Setup(repository => repository.QueryConcreteClassKinds(It.IsAny<string>())).Returns((string classKind) => [classKind]);

            this.projectService = CreateServiceMock(ClassKind);

            this.projectService.Setup(service => service.CollectOwnerIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<string, HashSet<Guid>>>((thing, idsByClassKind) => AddIdWhenSet(idsByClassKind, "Organization",
                    ((IFunctionalProject)thing).OwningOrganization));

            this.projectService.Setup(service => service.CollectPartIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<string, HashSet<Guid>>>((thing, idsByClassKind) => AddIdWhenSet(idsByClassKind, PolicyClassKind,
                    ((IFunctionalProject)thing).Policy));

            this.projectService.Setup(service => service.CollectReferencedIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<string, HashSet<Guid>>>((thing, idsByClassKind) => AddIdWhenSet(idsByClassKind, "User",
                    ((IFunctionalProject)thing).CreatedBy));

            this.projectService.Setup(service => service.CreateRequiredParts(It.IsAny<IThing>())).Returns((IThing thing) => CreatePolicy((IFunctionalProject)thing));

            this.policyService = CreateServiceMock(PolicyClassKind);

            this.policyService.Setup(service => service.CollectOwnerIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<string, HashSet<Guid>>>((thing, idsByClassKind) =>
                    AddIdWhenSet(idsByClassKind, ClassKind, (thing as IFunctionalProjectPolicy)?.OwningProject ?? Guid.Empty));

            this.policyService.Setup(service => service.CollectPartIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()));
            this.policyService.Setup(service => service.CollectReferencedIds(It.IsAny<IThing>(), It.IsAny<Dictionary<string, HashSet<Guid>>>()));
            this.policyService.Setup(service => service.CreateRequiredParts(It.IsAny<IThing>())).Returns([]);

            this.thingServiceProvider = new Mock<IThingServiceProvider>();
            this.thingServiceProvider.Setup(provider => provider.Resolve(It.IsAny<IThing>())).Returns(this.policyService.Object);
            this.thingServiceProvider.Setup(provider => provider.Resolve(It.Is<IThing>(thing => thing is IFunctionalProject))).Returns(this.projectService.Object);
            this.thingServiceProvider.Setup(provider => provider.Resolve(ClassKind)).Returns(this.projectService.Object);
            this.managedValueProvider = new Mock<IManagedValueProvider>();
            var recordedActingUserId = this.actingUserId;
            this.managedValueProvider.Setup(provider => provider.TryQueryActingUserId(out recordedActingUserId)).Returns(true);
            this.logger = new FakeLogger<ThingChangeProcessor>();

            this.processor = new ThingChangeProcessor(this.thingRepository.Object, this.thingServiceProvider.Object, this.databaseHandler.Object,
                this.managedValueProvider.Object, this.logger);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ThingChangeProcessor(null, this.thingServiceProvider.Object, this.databaseHandler.Object, this.managedValueProvider.Object,
                    this.logger), Throws.ArgumentNullException);

                Assert.That(() => new ThingChangeProcessor(this.thingRepository.Object, null, this.databaseHandler.Object, this.managedValueProvider.Object,
                    this.logger), Throws.ArgumentNullException);

                Assert.That(() => new ThingChangeProcessor(this.thingRepository.Object, this.thingServiceProvider.Object, null, this.managedValueProvider.Object,
                    this.logger), Throws.ArgumentNullException);

                Assert.That(() => new ThingChangeProcessor(this.thingRepository.Object, this.thingServiceProvider.Object, this.databaseHandler.Object, null,
                    this.logger), Throws.ArgumentNullException);

                Assert.That(() => new ThingChangeProcessor(this.thingRepository.Object, this.thingServiceProvider.Object, this.databaseHandler.Object,
                    this.managedValueProvider.Object, null), Throws.ArgumentNullException);
            }
        }

        [Test]
        public async Task VerifyReadAsync()
        {
            var project = this.CreateProject();
            var policy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = project.Id };
            var user = new User { Id = Guid.NewGuid() };
            project.Policy = policy.Id;
            project.CreatedBy = user.Id;
            this.storedThings.AddRange([policy, user]);

            var plain = await this.processor.ReadAsync(ClassKind, "ReadById", new QueryParameter(), _ => ReadResult([project]), CancellationToken.None);

            var included = await this.processor.ReadAsync(ClassKind, "ReadById", new QueryParameter { IncludeComposed = true, IncludeReferenced = true },
                _ => ReadResult([project, project]), CancellationToken.None);

            var failed = await this.processor.ReadAsync(ClassKind, "ReadById", new QueryParameter(),
                _ => Task.FromResult<ErrorOr<IReadOnlyList<IThing>>>(Error.NotFound("thing.notFound", "missing")), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(plain.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(included.Value, Is.EquivalentTo(new IThing[] { project, policy, user }));
                Assert.That(failed.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(() => this.processor.ReadAsync(ClassKind, "ReadById", null, _ => ReadResult([project]), CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(() => this.processor.ReadAsync(ClassKind, "ReadById", new QueryParameter(), null, CancellationToken.None), Throws.ArgumentNullException);
            }

            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(this.transaction.Object, PolicyClassKind, It.IsAny<IReadOnlyList<Guid>>(),
                It.IsAny<CancellationToken>()), Times.Once);

            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(this.transaction.Object, "User", It.IsAny<IReadOnlyList<Guid>>(),
                It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Verify(service => service.CheckReadAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.policyService.Verify(service => service.CheckReadAsync(policy, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.policyService.Verify(service => service.CheckReadAsync(user, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Setup(service => service.CheckReadAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Forbidden("thing.read.forbidden", "The project cannot be read"));

            var forbidden = await this.processor.ReadAsync(ClassKind, "ReadById", new QueryParameter(), _ => ReadResult([project]), CancellationToken.None);

            Assert.That(forbidden.FirstError.Code, Is.EqualTo("thing.read.forbidden"));
            this.databaseHandler.Verify(handler => handler.BeginTransactionAsync(TransactionMode.ReadOnly, It.IsAny<CancellationToken>()), Times.Exactly(4));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.DisposeAsync(), Times.Exactly(4));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.CountLogged(LogLevel.Information, "ReadById of FunctionalProject completed with 1 objects"), Is.EqualTo(1));
                Assert.That(this.CountLogged(LogLevel.Information, "ReadById of FunctionalProject completed with 3 objects"), Is.EqualTo(1));
                Assert.That(this.CountLogged(LogLevel.Warning, "ReadById of FunctionalProject failed"), Is.EqualTo(2));
            }
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            var project = this.CreateProject();
            var created = await this.processor.CreateAsync(ClassKind, [project], CancellationToken.None);
            var policy = created.Value.OfType<IFunctionalProjectPolicy>().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.IsError, Is.False);
                Assert.That(created.Value, Has.Count.EqualTo(2));
                Assert.That(created.Value[0], Is.SameAs(project));
                Assert.That(project.Policy, Is.EqualTo(policy.Id));
                Assert.That(policy.OwningProject, Is.EqualTo(project.Id));
                Assert.That(this.CountLogged(LogLevel.Information, "Create of FunctionalProject completed with 2 objects"), Is.EqualTo(1));
                Assert.That(this.steps, Is.EqualTo(CreateSteps));
            }

            // The collections stored through their opposite are put back once per class, with the objects of that class.
            this.projectService.Verify(service => service.ApplyOppositeCollectionsAsync(It.Is<IReadOnlyList<IThing>>(things => things.SequenceEqual(new IThing[] { project })),
                this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);

            this.policyService.Verify(service => service.ApplyOppositeCollectionsAsync(It.Is<IReadOnlyList<IThing>>(things => things.SequenceEqual(new IThing[] { policy })),
                this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Verify(service => service.AssignManagedValuesOnCreate(project, this.actingUserId), Times.Once);
            this.policyService.Verify(service => service.AssignManagedValuesOnCreate(policy, this.actingUserId), Times.Once);
            this.policyService.Verify(service => service.PrepareCreateAsync(policy, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.policyService.Verify(service => service.StoreCreateAsync(policy, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.thingRepository.Verify(repository => repository.QueryConcreteClassKinds(PolicyClassKind), Times.Once);

            // The policy and the project are found in the request, and the organization in the data store.
            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);

            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(this.transaction.Object, "Organization",
                It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { this.organizationId })), It.IsAny<CancellationToken>()), Times.Once);

            this.transaction.Verify(transaction => transaction.DeferConstraintsAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);

            this.storedThings.Add(project);
            var duplicate = this.CreateProject();
            duplicate.Id = project.Id;
            var existing = await this.processor.CreateAsync(ClassKind, [duplicate], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(existing.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(existing.FirstError.Code, Is.EqualTo("thing.exists"));
            }

            this.projectService.Setup(service => service.PrepareCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Validation("thing.invalid", "The FunctionalProject is invalid: Name: The name is required."));

            var invalid = await this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None);

            Assert.That(invalid.FirstError.Code, Is.EqualTo("thing.invalid"));

            var noActingUserId = Guid.Empty;
            this.managedValueProvider.Setup(provider => provider.TryQueryActingUserId(out noActingUserId)).Returns(false);
            var unauthorized = await this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unauthorized.FirstError.Type, Is.EqualTo(ErrorType.Unauthorized));
                Assert.That(unauthorized.FirstError.Code, Is.EqualTo("actingUser.missing"));
                Assert.That(unauthorized.FirstError.Description, Does.Contain("Create of FunctionalProject"));
                Assert.That(() => this.processor.CreateAsync(ClassKind, null, CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(this.CountLogged(LogLevel.Warning, "Create of FunctionalProject failed"), Is.EqualTo(3));
                Assert.That(this.CountLogged(LogLevel.Error, "Create of FunctionalProject failed"), Is.EqualTo(0));
            }

            this.projectService.Verify(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Once);

            // The failed creates put back no collection.
            this.projectService.Verify(service => service.ApplyOppositeCollectionsAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<IDataStoreTransaction>(),
                It.IsAny<CancellationToken>()), Times.Once);

            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
        }

        [Test]
        public async Task CreateAsync_WithContainmentViolations_ReturnsValidationErrors()
        {
            var unknownOwner = this.CreateProject();
            unknownOwner.OwningOrganization = Guid.NewGuid();
            var withoutOwner = this.CreateProject();
            withoutOwner.OwningOrganization = Guid.Empty;
            var unknownAndMissing = await this.processor.CreateAsync(ClassKind, [unknownOwner, withoutOwner], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unknownAndMissing.Errors.Select(error => error.Code), Is.EquivalentTo(ContainmentErrorCodes));

                Assert.That(unknownAndMissing.Errors.Single(error => error.Code == "thing.reference.unknown").Description,
                    Is.EqualTo($"No Organization with identifier {unknownOwner.OwningOrganization} exists in the request or in the data store"));

                Assert.That(unknownAndMissing.Errors.Single(error => error.Code == "thing.owner.missing").Description,
                    Is.EqualTo($"The FunctionalProject {withoutOwner.Id} requires an owner and references none"));
            }

            // A part listed by its owner in the request still needs its own owner reference.
            var listingProject = this.CreateProject();
            var unownedPolicy = new FunctionalProjectPolicy { Id = Guid.NewGuid() };
            listingProject.Policy = unownedPolicy.Id;
            var listedWithoutOwner = await this.processor.CreateAsync(ClassKind, [listingProject, unownedPolicy], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(listedWithoutOwner.Errors, Has.Count.EqualTo(1));
                Assert.That(listedWithoutOwner.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(listedWithoutOwner.FirstError.Code, Is.EqualTo("thing.owner.missing"));
                Assert.That(listedWithoutOwner.FirstError.Description, Does.Contain($"{PolicyClassKind} {unownedPolicy.Id}"));
            }

            var otherProject = this.CreateProject();
            var mismatchedPolicy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = otherProject.Id };
            listingProject.Policy = mismatchedPolicy.Id;
            otherProject.Policy = Guid.NewGuid();
            this.storedThings.Add(new FunctionalProjectPolicy { Id = otherProject.Policy });
            var mismatch = await this.processor.CreateAsync(ClassKind, [listingProject, mismatchedPolicy, otherProject], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(mismatch.Errors, Has.Count.EqualTo(1));
                Assert.That(mismatch.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(mismatch.FirstError.Code, Is.EqualTo("thing.owner.mismatch"));

                Assert.That(mismatch.FirstError.Description,
                    Is.EqualTo($"The {PolicyClassKind} {mismatchedPolicy.Id} references the owner {otherProject.Id} but is listed as a part by the "
                               + $"{ClassKind} {listingProject.Id}"));
            }

            // An object of the request matches a key only when the class kind of its service is among the concrete class kinds of the key.
            this.thingRepository.Setup(repository => repository.QueryConcreteClassKinds(PolicyClassKind)).Returns(["OrganizationPolicy"]);
            var ownedPolicy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = listingProject.Id };
            listingProject.Policy = ownedPolicy.Id;
            var unmatched = await this.processor.CreateAsync(ClassKind, [listingProject, ownedPolicy], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unmatched.Errors, Has.Count.EqualTo(1));
                Assert.That(unmatched.FirstError.Code, Is.EqualTo("thing.reference.unknown"));
                Assert.That(unmatched.FirstError.Description, Does.Contain($"No {PolicyClassKind} with identifier {ownedPolicy.Id}"));
                Assert.That(this.CountLogged(LogLevel.Warning, "Create of FunctionalProject failed"), Is.EqualTo(4));
            }

            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(this.transaction.Object, PolicyClassKind,
                It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { ownedPolicy.Id })), It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Verify(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
            this.transaction.Verify(transaction => transaction.DeferConstraintsAsync(It.IsAny<CancellationToken>()), Times.Never);
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(4));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task CreateAsync_WithStoredParts_ChecksTheirOwnerReferences()
        {
            var project = this.CreateProject();
            var otherOwnerId = Guid.NewGuid();
            var storedPolicy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = otherOwnerId };
            project.Policy = storedPolicy.Id;
            this.storedThings.Add(storedPolicy);

            var mismatch = await this.processor.CreateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(mismatch.Errors, Has.Count.EqualTo(1));
                Assert.That(mismatch.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(mismatch.FirstError.Code, Is.EqualTo("thing.owner.mismatch"));

                Assert.That(mismatch.FirstError.Description,
                    Is.EqualTo($"The {PolicyClassKind} {storedPolicy.Id} references the owner {otherOwnerId} but is listed as a part by the "
                               + $"{ClassKind} {project.Id}"));
            }

            // The stored part is the one read for its key: its owner check reads nothing more, and a stored owner is not checked as a part.
            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(this.transaction.Object, PolicyClassKind,
                It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { storedPolicy.Id })), It.IsAny<CancellationToken>()), Times.Once);

            this.policyService.Verify(service => service.CollectOwnerIds(storedPolicy, It.IsAny<Dictionary<string, HashSet<Guid>>>()), Times.Once);

            this.policyService.Verify(service => service.CollectOwnerIds(It.Is<IThing>(thing => thing is Organization),
                It.IsAny<Dictionary<string, HashSet<Guid>>>()), Times.Never);

            this.projectService.Verify(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Never);

            storedPolicy.OwningProject = project.Id;
            var owned = await this.processor.CreateAsync(ClassKind, [project], CancellationToken.None);
            storedPolicy.OwningProject = Guid.Empty;
            var unowned = await this.processor.CreateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(owned.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(unowned.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(this.CountLogged(LogLevel.Warning, "Create of FunctionalProject failed: thing.owner.mismatch"), Is.EqualTo(1));
            }

            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Exactly(6));

            this.projectService.Verify(service => service.StoreCreateAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Test]
        public async Task CreateAsync_WithCommitError_ReturnsCommitErrors()
        {
            var commitError = DataStoreErrors.UniqueViolated("organization_name_key");
            this.transactionScope.Setup(scope => scope.CommitAsync(It.IsAny<CancellationToken>())).ReturnsAsync(commitError);

            var created = await this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.Errors, Is.EqualTo(new[] { commitError }));
                Assert.That(this.CountLogged(LogLevel.Warning, "Create of FunctionalProject failed: dataStore.unique.violated"), Is.EqualTo(1));
                Assert.That(this.CountLogged(LogLevel.Information, "Create of FunctionalProject completed"), Is.EqualTo(0));
            }

            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task CreateAsync_WithUnexpectedStoreError_RollsBackAndLogsError()
        {
            var project = this.CreateProject();

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(DataStoreErrors.ReadOnlyViolated(ClassKind, project.Id));

            var created = await this.processor.CreateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.FirstError.Code, Is.EqualTo(DataStoreErrors.ReadOnlyViolatedCode));
                Assert.That(this.CountLogged(LogLevel.Error, "Create of FunctionalProject failed: dataStore.readOnly.violated"), Is.EqualTo(1));
                Assert.That(this.CountLogged(LogLevel.Warning, "Create of FunctionalProject failed"), Is.EqualTo(0));
            }

            this.projectService.Verify(service => service.ApplyOppositeCollectionsAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<IDataStoreTransaction>(),
                It.IsAny<CancellationToken>()), Times.Never);

            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public void CreateAsync_WithException_RollsBackLogsAndRethrows()
        {
            // The token that stopped the operation is cancelled: the rollback after the exception does not use it.
            var cancelledToken = new CancellationToken(true);

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("The store failed."));

            Assert.That(() => this.processor.CreateAsync(ClassKind, [this.CreateProject()], cancelledToken), Throws.InvalidOperationException);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.CountLogged(LogLevel.Error, "Create of FunctionalProject failed unexpectedly"), Is.EqualTo(1));
                Assert.That(this.logger.LatestRecord.Exception, Is.TypeOf<InvalidOperationException>());
            }

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException());

            Assert.That(() => this.processor.CreateAsync(ClassKind, [this.CreateProject()], cancelledToken), Throws.InstanceOf<OperationCanceledException>());
            Assert.That(this.CountLogged(LogLevel.Error, "Create of FunctionalProject failed unexpectedly"), Is.EqualTo(1));
            this.transactionScope.Verify(scope => scope.RollbackAsync(CancellationToken.None), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.RollbackAsync(cancelledToken), Times.Never);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            this.transactionScope.Verify(scope => scope.DisposeAsync(), Times.Exactly(2));
        }

        [Test]
        public void CreateAsync_WithExceptionAndFailingRollback_LogsBothAndRethrowsTheOriginalException()
        {
            var storeFailure = new InvalidOperationException("The store failed.");
            var rollbackFailure = new TimeoutException("The rollback failed.");

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(storeFailure);

            this.transactionScope.Setup(scope => scope.RollbackAsync(It.IsAny<CancellationToken>())).ThrowsAsync(rollbackFailure);

            Assert.That(() => this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None),
                Throws.InvalidOperationException.And.SameAs(storeFailure));

            var errorRecords = this.logger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Error).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(errorRecords, Has.Count.EqualTo(2));
                Assert.That(errorRecords[0].Message, Is.EqualTo("Create of FunctionalProject failed to roll back after an exception"));
                Assert.That(errorRecords[0].Exception, Is.SameAs(rollbackFailure));
                Assert.That(errorRecords[^1].Message, Is.EqualTo("Create of FunctionalProject failed unexpectedly"));
                Assert.That(errorRecords[^1].Exception, Is.SameAs(storeFailure));
            }

            // A cancelled operation whose rollback fails logs the rollback failure only, and rethrows the cancellation.
            var cancellation = new OperationCanceledException();

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(cancellation);

            Assert.That(() => this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None),
                Throws.InstanceOf<OperationCanceledException>().And.SameAs(cancellation));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.CountLogged(LogLevel.Error, "Create of FunctionalProject failed to roll back after an exception"), Is.EqualTo(2));
                Assert.That(this.CountLogged(LogLevel.Error, "Create of FunctionalProject failed unexpectedly"), Is.EqualTo(1));
            }

            this.transactionScope.Verify(scope => scope.RollbackAsync(CancellationToken.None), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            this.transactionScope.Verify(scope => scope.DisposeAsync(), Times.Exactly(2));
        }

        [Test]
        public async Task VerifyUpdateAsync()
        {
            var project = this.CreateProject();
            project.Policy = Guid.NewGuid();
            this.storedThings.Add(new FunctionalProjectPolicy { Id = project.Policy });

            var missing = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(missing.FirstError.Description, Does.Contain($"FunctionalProject {project.Id}"));
            }

            // A stored object of another class kind does not satisfy the update.
            var policyAsProject = new FunctionalProjectPolicy { Id = project.Id };
            this.storedThings.Add(policyAsProject);
            var otherClass = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            Assert.That(otherClass.FirstError.Code, Is.EqualTo("thing.notFound"));
            this.projectService.Verify(service => service.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Never);

            this.storedThings.Remove(policyAsProject);
            this.storedThings.Add(project);
            var updated = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(this.CountLogged(LogLevel.Information, "Update of FunctionalProject completed with 1 objects"), Is.EqualTo(1));
                Assert.That(this.steps, Is.EqualTo(UpdateSteps));
            }

            this.projectService.Verify(service => service.ApplyOppositeCollectionsAsync(It.Is<IReadOnlyList<IThing>>(things => things.SequenceEqual(new IThing[] { project })),
                this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Verify(service => service.AssignManagedValuesOnUpdate(project, this.actingUserId), Times.Exactly(3));
            this.projectService.Verify(service => service.PrepareUpdateAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Exactly(3));
            this.projectService.Verify(service => service.StoreUpdateAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Setup(service => service.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(DataStoreErrors.NotFound(ClassKind, project.Id));

            var vanished = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            Assert.That(vanished.FirstError.Code, Is.EqualTo(DataStoreErrors.NotFoundCode));

            // A write error ends the update before the collections are put back.
            this.projectService.Verify(service => service.ApplyOppositeCollectionsAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<IDataStoreTransaction>(),
                It.IsAny<CancellationToken>()), Times.Once);

            var noActingUserId = Guid.Empty;
            this.managedValueProvider.Setup(provider => provider.TryQueryActingUserId(out noActingUserId)).Returns(false);
            var unauthorized = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unauthorized.FirstError.Code, Is.EqualTo("actingUser.missing"));
                Assert.That(() => this.processor.UpdateAsync(ClassKind, null, CancellationToken.None), Throws.ArgumentNullException);
            }

            this.databaseHandler.Verify(handler => handler.BeginTransactionAsync(TransactionMode.ReadWrite, It.IsAny<CancellationToken>()), Times.Exactly(5));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(4));
            this.projectService.Verify(service => service.AssignManagedValuesOnUpdate(project, this.actingUserId), Times.Exactly(4));
        }

        [Test]
        public async Task UpdateAsync_WithoutRequiredOwner_ReturnsValidationError()
        {
            var project = this.CreateProject();
            project.OwningOrganization = Guid.Empty;
            this.storedThings.Add(project);

            var updated = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.Errors, Has.Count.EqualTo(1));
                Assert.That(updated.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(updated.FirstError.Code, Is.EqualTo("thing.owner.missing"));
                Assert.That(updated.FirstError.Description, Is.EqualTo($"The {ClassKind} {project.Id} requires an owner and references none"));
                Assert.That(this.CountLogged(LogLevel.Warning, "Update of FunctionalProject failed: thing.owner.missing"), Is.EqualTo(1));
            }

            this.projectService.Verify(service => service.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task UpdateAsync_WithStoredParts_ChecksTheirOwnerReferences()
        {
            var project = this.CreateProject();
            var otherOwnerId = Guid.NewGuid();
            var storedPolicy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = otherOwnerId };
            project.Policy = storedPolicy.Id;
            this.storedThings.AddRange([project, storedPolicy]);

            var mismatch = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(mismatch.Errors, Has.Count.EqualTo(1));
                Assert.That(mismatch.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(mismatch.FirstError.Code, Is.EqualTo("thing.owner.mismatch"));

                Assert.That(mismatch.FirstError.Description,
                    Is.EqualTo($"The {PolicyClassKind} {storedPolicy.Id} references the owner {otherOwnerId} but is listed as a part by the "
                               + $"{ClassKind} {project.Id}"));
            }

            // The stored part is the one read for its key: its owner check reads nothing more.
            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

            this.policyService.Verify(service => service.CollectOwnerIds(storedPolicy, It.IsAny<Dictionary<string, HashSet<Guid>>>()), Times.Once);
            this.projectService.Verify(service => service.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Never);

            storedPolicy.OwningProject = project.Id;
            var owned = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);
            storedPolicy.OwningProject = Guid.Empty;
            var unowned = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(owned.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(unowned.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(this.CountLogged(LogLevel.Warning, "Update of FunctionalProject failed: thing.owner.mismatch"), Is.EqualTo(1));
            }

            this.thingRepository.Verify(repository => repository.ReadByTypeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<string>(),
                It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Exactly(6));

            this.projectService.Verify(service => service.StoreUpdateAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            var project = this.CreateProject();
            var secondProject = this.CreateProject();
            var policy = new FunctionalProjectPolicy { Id = Guid.NewGuid() };
            this.storedThings.AddRange([project, secondProject, policy]);

            var deleted = await this.processor.DeleteAsync(ClassKind, [project.Id, secondProject.Id], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False);
                Assert.That(this.CountLogged(LogLevel.Information, "Delete of FunctionalProject completed with 2 objects"), Is.EqualTo(1));
            }

            this.projectService.Verify(service => service.DeleteThingAsync(project.Id, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.projectService.Verify(service => service.DeleteThingAsync(secondProject.Id, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);

            var otherClass = await this.processor.DeleteAsync(ClassKind, [project.Id, policy.Id], CancellationToken.None);
            var missingId = Guid.NewGuid();
            var missing = await this.processor.DeleteAsync(ClassKind, [project.Id, missingId], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(otherClass.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(otherClass.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(otherClass.FirstError.Description, Is.EqualTo($"The data store holds no {ClassKind} with the identifiers {policy.Id}"));
                Assert.That(missing.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(missing.FirstError.Description, Does.Contain(missingId.ToString()).And.Not.Contain(project.Id.ToString()));
            }

            this.projectService.Verify(service => service.DeleteThingAsync(project.Id, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.policyService.Verify(service => service.DeleteThingAsync(It.IsAny<Guid>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Never);

            var refusal = DataStoreErrors.ReferenceViolated(ClassKind, project.Id);

            this.projectService.Setup(service => service.DeleteThingAsync(project.Id, It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(refusal);

            var refused = await this.processor.DeleteAsync(ClassKind, [project.Id], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(refused.Errors, Is.EqualTo(new[] { refusal }));
                Assert.That(() => this.processor.DeleteAsync(ClassKind, null, CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(this.CountLogged(LogLevel.Warning, "Delete of FunctionalProject failed"), Is.EqualTo(3));
            }

            this.thingServiceProvider.Verify(provider => provider.Resolve(PolicyClassKind), Times.Never);
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        private static void AddIdWhenSet(Dictionary<string, HashSet<Guid>> idsByClassKind, string classKind, Guid id)
        {
            if (id != Guid.Empty)
            {
                idsByClassKind.AddId(classKind, id);
            }
        }

        private static IReadOnlyList<IThing> CreatePolicy(IFunctionalProject project)
        {
            if (project.Policy != Guid.Empty)
            {
                return [];
            }

            var policy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = project.Id };
            project.Policy = policy.Id;

            return [policy];
        }

        private static Task<ErrorOr<IReadOnlyList<IThing>>> ReadResult(IReadOnlyList<IThing> things)
        {
            return Task.FromResult(ErrorOrFactory.From(things));
        }

        private Mock<IThingService> CreateServiceMock(string classKind)
        {
            var service = new Mock<IThingService>(MockBehavior.Strict);

            service.Setup(thingService => thingService.ClassKind).Returns(classKind);
            service.Setup(thingService => thingService.RequiresOwner).Returns(true);
            service.Setup(thingService => thingService.AssignManagedValuesOnCreate(It.IsAny<IThing>(), It.IsAny<Guid>()));
            service.Setup(thingService => thingService.AssignManagedValuesOnUpdate(It.IsAny<IThing>(), It.IsAny<Guid>()));

            service.Setup(thingService => thingService.PrepareCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            service.Setup(thingService => thingService.PrepareUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            service.Setup(thingService => thingService.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.steps.Add($"StoreCreateAsync {classKind}"))
                .ReturnsAsync((IThing thing, IDataStoreTransaction _, CancellationToken _) => ErrorOrFactory.From(thing));

            service.Setup(thingService => thingService.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.steps.Add($"StoreUpdateAsync {classKind}"))
                .ReturnsAsync((IThing thing, IDataStoreTransaction _, CancellationToken _) => ErrorOrFactory.From(thing));

            service.Setup(thingService => thingService.ApplyOppositeCollectionsAsync(It.IsAny<IReadOnlyList<IThing>>(), It.IsAny<IDataStoreTransaction>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => this.steps.Add($"ApplyOppositeCollectionsAsync {classKind}"))
                .Returns(Task.CompletedTask);

            service.Setup(thingService => thingService.CheckReadAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            service.Setup(thingService => thingService.DeleteThingAsync(It.IsAny<Guid>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            return service;
        }

        private FunctionalProject CreateProject()
        {
            return new FunctionalProject { Id = Guid.NewGuid(), Name = "Project", OwningOrganization = this.organizationId };
        }

        private int CountLogged(LogLevel level, string text)
        {
            return this.logger.Collector.GetSnapshot().Count(record => record.Level == level && record.Message.Contains(text, StringComparison.Ordinal));
        }
    }
}
