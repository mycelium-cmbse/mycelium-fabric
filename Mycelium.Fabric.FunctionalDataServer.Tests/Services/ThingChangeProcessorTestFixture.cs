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

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    using NUnit.Framework;

    [TestFixture]
    public class ThingChangeProcessorTestFixture
    {
        private const string ClassKind = "FunctionalProject";

        private static readonly string[] ContainmentErrorCodes = ["thing.owner.missing", "thing.reference.unknown"];

        private readonly Guid actingUserId = Guid.NewGuid();
        private readonly Guid organizationId = Guid.NewGuid();
        private Mock<IThingRepository> thingRepository;
        private Mock<IThingServiceProvider> thingServiceProvider;
        private Mock<IThingService> projectService;
        private Mock<IThingService> otherService;
        private Mock<IDatabaseHandler> databaseHandler;
        private Mock<ITransactionScope> transactionScope;
        private Mock<IDataStoreTransaction> transaction;
        private Mock<IManagedValueProvider> managedValueProvider;
        private Mock<ILogger<ThingChangeProcessor>> logger;
        private List<IThing> storedThings;
        private ThingChangeProcessor processor;

        [SetUp]
        public void SetUp()
        {
            this.transaction = new Mock<IDataStoreTransaction>();
            this.transactionScope = new Mock<ITransactionScope>();
            this.transactionScope.Setup(scope => scope.IsOwner).Returns(true);
            this.transactionScope.Setup(scope => scope.Transaction).Returns(this.transaction.Object);
            this.transactionScope.Setup(scope => scope.CommitAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success);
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

            this.projectService = CreateServiceMock();
            this.projectService.Setup(service => service.RequiresOwner).Returns(true);

            this.projectService.Setup(service => service.CollectOwnerIds(It.IsAny<IThing>(), It.IsAny<Dictionary<Type, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<Type, HashSet<Guid>>>((thing, idsByType) => AddIdWhenSet(idsByType, typeof(IOrganization),
                    ((IFunctionalProject)thing).OwningOrganization));

            this.projectService.Setup(service => service.CollectPartIds(It.IsAny<IThing>(), It.IsAny<Dictionary<Type, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<Type, HashSet<Guid>>>((thing, idsByType) => AddIdWhenSet(idsByType, typeof(IFunctionalProjectPolicy),
                    ((IFunctionalProject)thing).Policy));

            this.projectService.Setup(service => service.CollectReferencedIds(It.IsAny<IThing>(), It.IsAny<Dictionary<Type, HashSet<Guid>>>()))
                .Callback<IThing, Dictionary<Type, HashSet<Guid>>>((thing, idsByType) => AddIdWhenSet(idsByType, typeof(IUser),
                    ((IFunctionalProject)thing).CreatedBy));

            this.projectService.Setup(service => service.CreateRequiredParts(It.IsAny<IThing>())).Returns((IThing thing) => CreatePolicy((IFunctionalProject)thing));

            this.otherService = CreateServiceMock();
            this.thingServiceProvider = new Mock<IThingServiceProvider>();
            this.thingServiceProvider.Setup(provider => provider.Resolve(It.IsAny<string>())).Returns(this.otherService.Object);
            this.thingServiceProvider.Setup(provider => provider.Resolve(ClassKind)).Returns(this.projectService.Object);
            this.managedValueProvider = new Mock<IManagedValueProvider>();
            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Returns(this.actingUserId);
            this.logger = new Mock<ILogger<ThingChangeProcessor>>();
            this.logger.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

            this.processor = new ThingChangeProcessor(this.thingRepository.Object, this.thingServiceProvider.Object, this.databaseHandler.Object,
                this.managedValueProvider.Object, this.logger.Object);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ThingChangeProcessor(null, this.thingServiceProvider.Object, this.databaseHandler.Object, this.managedValueProvider.Object,
                    this.logger.Object), Throws.ArgumentNullException);

                Assert.That(() => new ThingChangeProcessor(this.thingRepository.Object, null, this.databaseHandler.Object, this.managedValueProvider.Object,
                    this.logger.Object), Throws.ArgumentNullException);

                Assert.That(() => new ThingChangeProcessor(this.thingRepository.Object, this.thingServiceProvider.Object, null, this.managedValueProvider.Object,
                    this.logger.Object), Throws.ArgumentNullException);

                Assert.That(() => new ThingChangeProcessor(this.thingRepository.Object, this.thingServiceProvider.Object, this.databaseHandler.Object, null,
                    this.logger.Object), Throws.ArgumentNullException);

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

            this.projectService.Verify(service => service.CheckReadAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.otherService.Verify(service => service.CheckReadAsync(policy, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.otherService.Verify(service => service.CheckReadAsync(user, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Setup(service => service.CheckReadAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Forbidden("thing.read.forbidden", "The project cannot be read"));

            var forbidden = await this.processor.ReadAsync(ClassKind, "ReadById", new QueryParameter(), _ => ReadResult([project]), CancellationToken.None);

            Assert.That(forbidden.FirstError.Code, Is.EqualTo("thing.read.forbidden"));
            this.databaseHandler.Verify(handler => handler.BeginTransactionAsync(TransactionMode.ReadOnly, It.IsAny<CancellationToken>()), Times.Exactly(4));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.logger.VerifyLogged(LogLevel.Information, "ReadById of FunctionalProject completed", Times.Exactly(2));
            this.logger.VerifyLogged(LogLevel.Warning, "ReadById of FunctionalProject failed", Times.Exactly(2));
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
            }

            this.projectService.Verify(service => service.AssignManagedValuesOnCreate(project, this.actingUserId), Times.Once);
            this.otherService.Verify(service => service.AssignManagedValuesOnCreate(policy, this.actingUserId), Times.Once);
            this.otherService.Verify(service => service.StoreCreateAsync(policy, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.transaction.Verify(transaction => transaction.DeferConstraintsAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Information, "Create of FunctionalProject completed with 2 objects", Times.Once());

            this.storedThings.Add(project);
            var duplicate = this.CreateProject();
            duplicate.Id = project.Id;
            var existing = await this.processor.CreateAsync(ClassKind, [duplicate], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(existing.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(existing.FirstError.Code, Is.EqualTo("thing.exists"));
            }

            var unknownOwner = this.CreateProject();
            unknownOwner.OwningOrganization = Guid.NewGuid();
            var withoutOwner = this.CreateProject();
            withoutOwner.OwningOrganization = Guid.Empty;
            var containment = await this.processor.CreateAsync(ClassKind, [unknownOwner, withoutOwner], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(containment.Errors.Select(error => error.Code), Is.EquivalentTo(ContainmentErrorCodes));

                Assert.That(containment.Errors.Single(error => error.Code == "thing.reference.unknown").Description,
                    Is.EqualTo($"No Organization with identifier {unknownOwner.OwningOrganization} exists in the request or in the data store"));
            }

            this.projectService.Setup(service => service.PrepareCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Validation("thing.invalid", "The FunctionalProject is invalid: Name: The name is required."));

            var invalid = await this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None);

            Assert.That(invalid.FirstError.Code, Is.EqualTo("thing.invalid"));

            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Throws<InvalidOperationException>();
            var unauthorized = await this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unauthorized.FirstError.Type, Is.EqualTo(ErrorType.Unauthorized));
                Assert.That(unauthorized.FirstError.Code, Is.EqualTo("actingUser.missing"));
                Assert.That(unauthorized.FirstError.Description, Does.Contain("Create of FunctionalProject"));
                Assert.That(() => this.processor.CreateAsync(ClassKind, null, CancellationToken.None), Throws.ArgumentNullException);
            }

            this.projectService.Verify(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(4));
            this.logger.VerifyLogged(LogLevel.Warning, "Create of FunctionalProject failed", Times.Exactly(4));
            this.logger.VerifyLogged(LogLevel.Error, "Create of FunctionalProject failed", Times.Never());
        }

        [Test]
        public async Task CreateAsync_WithCommitError_ReturnsCommitErrors()
        {
            var commitError = DataStoreErrors.UniqueViolated("organization_name_key");
            this.transactionScope.Setup(scope => scope.CommitAsync(It.IsAny<CancellationToken>())).ReturnsAsync(commitError);

            var created = await this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None);

            Assert.That(created.Errors, Is.EqualTo(new[] { commitError }));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
            this.logger.VerifyLogged(LogLevel.Warning, "Create of FunctionalProject failed: dataStore.unique.violated", Times.Once());
            this.logger.VerifyLogged(LogLevel.Information, "Create of FunctionalProject completed", Times.Never());
        }

        [Test]
        public async Task CreateAsync_WithUnexpectedStoreError_RollsBackAndLogsError()
        {
            var project = this.CreateProject();

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(DataStoreErrors.ReadOnlyViolated(ClassKind, project.Id));

            var created = await this.processor.CreateAsync(ClassKind, [project], CancellationToken.None);

            Assert.That(created.FirstError.Code, Is.EqualTo(DataStoreErrors.ReadOnlyViolatedCode));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            this.logger.VerifyLogged(LogLevel.Error, "Create of FunctionalProject failed: dataStore.readOnly.violated", Times.Once());
            this.logger.VerifyLogged(LogLevel.Warning, "Create of FunctionalProject failed", Times.Never());
        }

        [Test]
        public async Task CreateAsync_JoiningTransaction_LogsNothing()
        {
            this.transactionScope.Setup(scope => scope.IsOwner).Returns(false);

            var created = await this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None);

            Assert.That(created.IsError, Is.False);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("The store failed."));

            Assert.That(() => this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None), Throws.InvalidOperationException);
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Information, "Create", Times.Never());
            this.logger.VerifyLogged(LogLevel.Error, "Create", Times.Never());
        }

        [Test]
        public void CreateAsync_WithException_RollsBackLogsAndRethrows()
        {
            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("The store failed."));

            Assert.That(() => this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None), Throws.InvalidOperationException);
            this.logger.VerifyLogged(LogLevel.Error, "Create of FunctionalProject failed unexpectedly", Times.Once());

            this.projectService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException());

            Assert.That(() => this.processor.CreateAsync(ClassKind, [this.CreateProject()], CancellationToken.None), Throws.InstanceOf<OperationCanceledException>());
            this.logger.VerifyLogged(LogLevel.Error, "Create of FunctionalProject failed unexpectedly", Times.Once());
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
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

            this.projectService.Verify(service => service.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Never);

            this.storedThings.Add(project);
            var updated = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            Assert.That(updated.Value, Is.EqualTo(new IThing[] { project }));
            this.projectService.Verify(service => service.AssignManagedValuesOnUpdate(project, this.actingUserId), Times.Exactly(2));
            this.projectService.Verify(service => service.PrepareUpdateAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.projectService.Verify(service => service.StoreUpdateAsync(project, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Information, "Update of FunctionalProject completed with 1 objects", Times.Once());

            this.projectService.Setup(service => service.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(DataStoreErrors.NotFound(ClassKind, project.Id));

            var vanished = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            Assert.That(vanished.FirstError.Code, Is.EqualTo(DataStoreErrors.NotFoundCode));

            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Throws<InvalidOperationException>();
            var unauthorized = await this.processor.UpdateAsync(ClassKind, [project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unauthorized.FirstError.Code, Is.EqualTo("actingUser.missing"));
                Assert.That(() => this.processor.UpdateAsync(ClassKind, null, CancellationToken.None), Throws.ArgumentNullException);
            }

            this.databaseHandler.Verify(handler => handler.BeginTransactionAsync(TransactionMode.ReadWrite, It.IsAny<CancellationToken>()), Times.Exactly(4));
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
            this.projectService.Verify(service => service.AssignManagedValuesOnUpdate(project, this.actingUserId), Times.Exactly(3));
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            var project = this.CreateProject();
            var policy = new FunctionalProjectPolicy { Id = Guid.NewGuid() };
            this.storedThings.AddRange([project, policy]);

            var deleted = await this.processor.DeleteAsync(ClassKind, [project.Id, policy.Id], CancellationToken.None);
            var missingId = Guid.NewGuid();
            var missing = await this.processor.DeleteAsync(ClassKind, [project.Id, missingId], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False);
                Assert.That(missing.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(missing.FirstError.Description, Does.Contain(missingId.ToString()));
            }

            this.projectService.Verify(service => service.DeleteThingAsync(project.Id, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.otherService.Verify(service => service.DeleteThingAsync(policy.Id, this.transaction.Object, It.IsAny<CancellationToken>()), Times.Once);
            this.thingServiceProvider.Verify(provider => provider.Resolve("FunctionalProjectPolicy"), Times.Once);
            this.logger.VerifyLogged(LogLevel.Information, "Delete of FunctionalProject completed with 2 objects", Times.Once());

            var refusal = DataStoreErrors.ReferenceViolated(ClassKind, project.Id);

            this.projectService.Setup(service => service.DeleteThingAsync(project.Id, It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(refusal);

            var refused = await this.processor.DeleteAsync(ClassKind, [project.Id], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(refused.Errors, Is.EqualTo(new[] { refusal }));
                Assert.That(() => this.processor.DeleteAsync(ClassKind, null, CancellationToken.None), Throws.ArgumentNullException);
            }

            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Warning, "Delete of FunctionalProject failed", Times.Exactly(2));
        }

        private static Mock<IThingService> CreateServiceMock()
        {
            var service = new Mock<IThingService>();

            service.Setup(thingService => thingService.PrepareCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            service.Setup(thingService => thingService.PrepareUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            service.Setup(thingService => thingService.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IThing thing, IDataStoreTransaction _, CancellationToken _) => ErrorOrFactory.From(thing));

            service.Setup(thingService => thingService.StoreUpdateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IThing thing, IDataStoreTransaction _, CancellationToken _) => ErrorOrFactory.From(thing));

            service.Setup(thingService => thingService.CheckReadAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            service.Setup(thingService => thingService.DeleteThingAsync(It.IsAny<Guid>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            service.Setup(thingService => thingService.CreateRequiredParts(It.IsAny<IThing>())).Returns([]);

            return service;
        }

        private static void AddIdWhenSet(Dictionary<Type, HashSet<Guid>> idsByType, Type dtoType, Guid id)
        {
            if (id != Guid.Empty)
            {
                idsByType.AddId(dtoType, id);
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

        private FunctionalProject CreateProject()
        {
            return new FunctionalProject { Id = Guid.NewGuid(), Name = "Project", OwningOrganization = this.organizationId };
        }
    }
}
