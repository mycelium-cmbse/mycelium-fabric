// ------------------------------------------------------------------------------------------------
//  <copyright file="ServiceBaseTestFixture.cs" company="Starion Group S.A.">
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

    using FluentValidation;
    using FluentValidation.Results;

    using Microsoft.Extensions.Logging;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    using Npgsql;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceBaseTestFixture
    {
        private static readonly string[] ContainmentErrorCodes = ["thing.owner.missing", "thing.reference.unknown"];

        private readonly Guid actingUserId = Guid.NewGuid();
        private readonly Guid organizationId = Guid.NewGuid();
        private Mock<IDao<IFunctionalProject>> dao;
        private Mock<IValidator<IFunctionalProject>> validator;
        private Mock<IDatabaseHandler> databaseHandler;
        private Mock<ITransactionScope> transactionScope;
        private Mock<IDataStoreTransaction> transaction;
        private Mock<IThingRepository> thingRepository;
        private Mock<IThingServiceProvider> thingServiceProvider;
        private Mock<IThingService> otherService;
        private Mock<IManagedValueProvider> managedValueProvider;
        private Mock<ILogger<FunctionalProjectService>> logger;
        private List<IThing> storedThings;
        private FunctionalProjectService service;

        [SetUp]
        public void SetUp()
        {
            this.dao = new Mock<IDao<IFunctionalProject>>();
            this.dao.Setup(dao => dao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IFunctionalProject project, CancellationToken _) => project);

            this.dao.Setup(dao => dao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IFunctionalProject project, CancellationToken _) => project);

            this.validator = new Mock<IValidator<IFunctionalProject>>();
            this.validator.Setup(validator => validator.ValidateAsync(It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResult());

            this.transaction = new Mock<IDataStoreTransaction>();
            this.transactionScope = new Mock<ITransactionScope>();
            this.transactionScope.Setup(scope => scope.IsOwner).Returns(true);
            this.transactionScope.Setup(scope => scope.Transaction).Returns(this.transaction.Object);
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

            this.otherService = new Mock<IThingService>();

            this.otherService.Setup(service => service.PrepareCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.otherService.Setup(service => service.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IThing thing, IDataStoreTransaction _, CancellationToken _) => ErrorOrFactory.From(thing));

            this.otherService.Setup(service => service.CheckReadAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.otherService.Setup(service => service.DeleteThingAsync(It.IsAny<Guid>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Deleted);

            this.otherService.Setup(service => service.CreateRequiredParts(It.IsAny<IThing>())).Returns([]);
            this.thingServiceProvider = new Mock<IThingServiceProvider>();
            this.thingServiceProvider.Setup(provider => provider.Resolve(It.IsAny<string>())).Returns(this.otherService.Object);
            this.managedValueProvider = new Mock<IManagedValueProvider>();
            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Returns(this.actingUserId);
            this.logger = new Mock<ILogger<FunctionalProjectService>>();
            this.logger.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

            this.service = new FunctionalProjectService(this.dao.Object, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                this.thingServiceProvider.Object, this.managedValueProvider.Object, this.logger.Object);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new FunctionalProjectService(null, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                    this.thingServiceProvider.Object, this.managedValueProvider.Object, this.logger.Object), Throws.ArgumentNullException);

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                    this.thingServiceProvider.Object, this.managedValueProvider.Object, null), Throws.ArgumentNullException);
            }
        }

        [Test]
        public void VerifyThingServiceMembers()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();
            Dictionary<Type, HashSet<Guid>> idsByType = [];

            thingService.CollectOwnerIds(project, idsByType);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(thingService.RequiresOwner, Is.True);
                Assert.That(idsByType[typeof(IOrganization)], Is.EquivalentTo(new[] { this.organizationId }));
                Assert.That(() => thingService.CollectPartIds(new User(), idsByType), Throws.ArgumentException);
                Assert.That(() => thingService.CollectPartIds(null, idsByType), Throws.ArgumentNullException);
            }
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            var project = this.CreateProject();
            var created = await this.service.CreateAsync([project], CancellationToken.None);
            var policy = created.Value.OfType<IFunctionalProjectPolicy>().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.IsError, Is.False);
                Assert.That(created.Value, Has.Count.EqualTo(2));
                Assert.That(project.Policy, Is.EqualTo(policy.Id));
                Assert.That(policy.AllowVersionBranching, Is.True);
                Assert.That(project.CreatedBy, Is.EqualTo(this.actingUserId));
                Assert.That(project.UpdatedBy, Is.EqualTo(this.actingUserId));
            }

            this.otherService.Verify(service => service.AssignManagedValuesOnCreate(policy, this.actingUserId), Times.Once);
            this.transaction.Verify(transaction => transaction.DeferConstraintsAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Information, "Create of FunctionalProject completed", Times.Once());

            this.storedThings.Add(project);
            var duplicate = this.CreateProject();
            duplicate.Id = project.Id;
            var existing = await this.service.CreateAsync([duplicate], CancellationToken.None);
            Assert.That(existing.FirstError.Code, Is.EqualTo("thing.exists"));

            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Throws<InvalidOperationException>();
            var unauthorized = await this.service.CreateAsync([this.CreateProject()], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unauthorized.FirstError.Type, Is.EqualTo(ErrorType.Unauthorized));
                Assert.That(unauthorized.FirstError.Code, Is.EqualTo("actingUser.missing"));
            }

            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.dao.Verify(dao => dao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyCreateAsyncContainmentAndValidation()
        {
            var unknownOwner = this.CreateProject();
            unknownOwner.OwningOrganization = Guid.NewGuid();
            var withoutOwner = this.CreateProject();
            withoutOwner.OwningOrganization = Guid.Empty;

            var containment = await this.service.CreateAsync([unknownOwner, withoutOwner], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(containment.Errors.Select(error => error.Code), Is.EquivalentTo(ContainmentErrorCodes));

                Assert.That(containment.Errors.Single(error => error.Code == "thing.reference.unknown").Description,
                    Is.EqualTo($"No Organization with identifier {unknownOwner.OwningOrganization} exists in the request or in the data store"));
            }

            this.validator.Setup(validator => validator.ValidateAsync(It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ValidationResult([new ValidationFailure("Name", "The name is required.")]));

            var invalid = await this.service.CreateAsync([this.CreateProject()], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invalid.FirstError.Code, Is.EqualTo("thing.invalid"));
                Assert.That(invalid.FirstError.Description, Does.Contain("Name"));
            }

            this.dao.Verify(dao => dao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()), Times.Never);
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
            this.logger.VerifyLogged(LogLevel.Warning, "Create of FunctionalProject failed", Times.Exactly(2));
        }

        [Test]
        public async Task VerifyCreateAsyncJoiningTransaction()
        {
            this.transactionScope.Setup(scope => scope.IsOwner).Returns(false);

            var created = await this.service.CreateAsync([this.CreateProject()], CancellationToken.None);

            Assert.That(created.IsError, Is.False);
            this.logger.VerifyLogged(LogLevel.Information, "Create", Times.Never());
        }

        [Test]
        public async Task VerifyUpdateAsync()
        {
            var project = this.CreateProject();
            project.Policy = Guid.NewGuid();
            this.storedThings.Add(new FunctionalProjectPolicy { Id = project.Policy });

            var missing = await this.service.UpdateAsync([project], CancellationToken.None);

            Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));

            this.storedThings.Add(project);
            var updated = await this.service.UpdateAsync([project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.IsError, Is.False);
                Assert.That(project.UpdatedBy, Is.EqualTo(this.actingUserId));
                Assert.That(project.CreatedBy, Is.EqualTo(Guid.Empty));
            }

            this.dao.Verify(dao => dao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), project, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            var project = this.CreateProject();
            var policy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = project.Id };
            var user = new User { Id = Guid.NewGuid() };
            project.Policy = policy.Id;
            project.CreatedBy = user.Id;
            this.storedThings.AddRange([policy, user]);

            this.thingRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), project.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(project);

            var plain = await this.service.ReadByIdAsync(project.Id, new QueryParameter(), CancellationToken.None);
            var included = await this.service.ReadByIdAsync(project.Id, new QueryParameter { IncludeComposed = true, IncludeReferenced = true }, CancellationToken.None);
            var missing = await this.service.ReadByIdAsync(Guid.NewGuid(), new QueryParameter(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(plain.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(included.Value, Is.EquivalentTo(new IThing[] { project, policy, user }));
                Assert.That(missing.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(() => this.service.ReadByIdAsync(project.Id, null, CancellationToken.None), Throws.ArgumentNullException);
            }

            this.databaseHandler.Verify(handler => handler.BeginTransactionAsync(TransactionMode.ReadOnly, It.IsAny<CancellationToken>()), Times.Exactly(3));
        }

        [Test]
        public async Task VerifyReadByIdsAsync()
        {
            var project = this.CreateProject();

            this.thingRepository.Setup(repository => repository.ReadByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                It.IsAny<CancellationToken>())).ReturnsAsync([project]);

            var read = await this.service.ReadByIdsAsync([project.Id, Guid.NewGuid()], new QueryParameter(), CancellationToken.None);

            Assert.That(read.Value, Is.EqualTo(new IThing[] { project }));
            this.logger.VerifyLogged(LogLevel.Warning, "found no stored object", Times.Once());
        }

        [Test]
        public async Task VerifyReadByIndexAsync()
        {
            this.dao.Setup(dao => dao.ReadByIndexAsync(It.IsAny<IDataStoreTransaction>(), "unknown", "value", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ArgumentException("No such index.", "indexName"));

            var unknown = await this.service.ReadByIndexAsync("unknown", "value", new QueryParameter(), CancellationToken.None);

            Assert.That(unknown.FirstError.Code, Is.EqualTo("index.unknown"));
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            var project = this.CreateProject();
            var policy = new FunctionalProjectPolicy { Id = Guid.NewGuid() };
            this.storedThings.AddRange([project, policy]);

            var deleted = await this.service.DeleteAsync([project.Id, policy.Id], CancellationToken.None);
            var missing = await this.service.DeleteAsync([Guid.NewGuid()], CancellationToken.None);

            this.dao.Setup(dao => dao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), project.Id, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new PostgresException("refused", "ERROR", "ERROR", "23503"));

            var refused = await this.service.DeleteAsync([project.Id], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False);
                Assert.That(missing.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(refused.FirstError.Code, Is.EqualTo("thing.delete.refused"));
            }

            this.otherService.Verify(service => service.DeleteThingAsync(policy.Id, It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
            this.transactionScope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        private FunctionalProject CreateProject()
        {
            return new FunctionalProject { Id = Guid.NewGuid(), Name = "Project", OwningOrganization = this.organizationId };
        }
    }
}
