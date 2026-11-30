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
    using System.Data.Common;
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

    using NUnit.Framework;

    [TestFixture]
    public class ServiceBaseTestFixture
    {
        private static readonly ErrorOr<Success> Succeeded = Result.Success;

        private static readonly ErrorOr<Deleted> DeletedResult = Result.Deleted;

        private static readonly IReadOnlyList<(string PropertyName, Guid Id)> NoReferences = [];

        private static readonly IReadOnlyList<IThing> NoParts = [];

        private Mock<IDao<IFunctionalProject>> dao;

        private Mock<IValidator<IFunctionalProject>> validator;

        private Mock<IDatabaseHandler> databaseHandler;

        private Mock<ITransactionScope> scope;

        private Mock<IDataStoreTransaction> transaction;

        private Mock<IThingRepository> thingRepository;

        private Mock<IThingServiceProvider> thingServiceProvider;

        private Mock<IManagedValueProvider> managedValueProvider;

        private Mock<ILogger<FunctionalProjectService>> logger;

        private Mock<IThingService> otherService;

        private Dictionary<Guid, IThing> stored;

        private FunctionalProjectService service;

        [SetUp]
        public void SetUp()
        {
            this.dao = new Mock<IDao<IFunctionalProject>>();
            this.validator = new Mock<IValidator<IFunctionalProject>>();
            this.databaseHandler = new Mock<IDatabaseHandler>();
            this.scope = new Mock<ITransactionScope>();
            this.transaction = new Mock<IDataStoreTransaction>();
            this.thingRepository = new Mock<IThingRepository>();
            this.thingServiceProvider = new Mock<IThingServiceProvider>();
            this.managedValueProvider = new Mock<IManagedValueProvider>();
            this.logger = new Mock<ILogger<FunctionalProjectService>>();
            this.otherService = new Mock<IThingService>();
            this.stored = [];

            this.scope.Setup(transactionScope => transactionScope.IsOwner).Returns(true);
            this.scope.Setup(transactionScope => transactionScope.Transaction).Returns(this.transaction.Object);

            this.databaseHandler.Setup(handler => handler.BeginTransactionAsync(It.IsAny<TransactionMode>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(this.scope.Object);

            this.thingRepository.Setup(repository => repository.ReadClassKindsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IReadOnlyList<Guid> ids, CancellationToken _) => this.QueryStoredClassKinds(ids));

            this.thingRepository.Setup(repository => repository.ReadByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IReadOnlyList<Guid> ids, CancellationToken _) => this.QueryStoredThings(ids));

            this.validator.Setup(projectValidator => projectValidator.ValidateAsync(It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ValidationResult());

            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Returns(Guid.NewGuid());
            this.logger.Setup(log => log.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

            this.otherService.Setup(other => other.RequiresOwner).Returns(true);
            this.otherService.Setup(other => other.QueryOwnerIds(It.IsAny<IThing>())).Returns(NoReferences);
            this.otherService.Setup(other => other.QueryPartIds(It.IsAny<IThing>())).Returns(NoReferences);
            this.otherService.Setup(other => other.QueryReferencedIds(It.IsAny<IThing>())).Returns(NoReferences);
            this.otherService.Setup(other => other.CreateRequiredParts(It.IsAny<IThing>())).Returns(NoParts);

            this.otherService.Setup(other => other.PrepareCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Succeeded);

            this.otherService.Setup(other => other.StoreCreateAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IThing thing, IDataStoreTransaction _, CancellationToken _) => ErrorOrFactory.From(thing));

            this.otherService.Setup(other => other.CheckReadAsync(It.IsAny<IThing>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Succeeded);

            this.otherService.Setup(other => other.DeleteThingAsync(It.IsAny<Guid>(), It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(DeletedResult);

            this.dao.Setup(projectDao => projectDao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IFunctionalProject project, CancellationToken _) => project);

            this.dao.Setup(projectDao => projectDao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IFunctionalProject project, CancellationToken _) => project);

            this.dao.Setup(projectDao => projectDao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            this.service = new FunctionalProjectService(this.dao.Object, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                this.thingServiceProvider.Object, this.managedValueProvider.Object, this.logger.Object);

            this.thingServiceProvider.Setup(provider => provider.Resolve(nameof(FunctionalProject))).Returns(this.service);
            this.thingServiceProvider.Setup(provider => provider.Resolve(nameof(FunctionalProjectPolicy))).Returns(this.otherService.Object);
            this.thingServiceProvider.Setup(provider => provider.Resolve(nameof(Organization))).Returns(this.otherService.Object);
            this.thingServiceProvider.Setup(provider => provider.Resolve(nameof(User))).Returns(this.otherService.Object);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new FunctionalProjectService(null, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                    this.thingServiceProvider.Object, this.managedValueProvider.Object, this.logger.Object),
                    Throws.ArgumentNullException.With.Property("ParamName").EqualTo("dao"));

                Assert.That(() => new FunctionalProjectService(this.dao.Object, null, this.databaseHandler.Object, this.thingRepository.Object,
                    this.thingServiceProvider.Object, this.managedValueProvider.Object, this.logger.Object),
                    Throws.ArgumentNullException.With.Property("ParamName").EqualTo("validator"));

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, null, this.thingRepository.Object,
                    this.thingServiceProvider.Object, this.managedValueProvider.Object, this.logger.Object),
                    Throws.ArgumentNullException.With.Property("ParamName").EqualTo("databaseHandler"));

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, this.databaseHandler.Object, null,
                    this.thingServiceProvider.Object, this.managedValueProvider.Object, this.logger.Object),
                    Throws.ArgumentNullException.With.Property("ParamName").EqualTo("thingRepository"));

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                    null, this.managedValueProvider.Object, this.logger.Object), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("thingServiceProvider"));

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                    this.thingServiceProvider.Object, null, this.logger.Object), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("managedValueProvider"));

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, this.databaseHandler.Object, this.thingRepository.Object,
                    this.thingServiceProvider.Object, this.managedValueProvider.Object, null), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("logger"));
            }
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            Assert.That(() => this.service.CreateAsync(null, CancellationToken.None), Throws.ArgumentNullException);

            var organization = this.Store(new Organization { Id = Guid.NewGuid() });
            var existing = this.Store(new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = organization.Id, Name = "existing" });

            var project = new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = organization.Id, Name = "project" };

            var created = await this.service.CreateAsync([project], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.IsError, Is.False);
                Assert.That(project.Policy, Is.Not.EqualTo(Guid.Empty));
                Assert.That(created.Value.Select(thing => thing.Id), Is.EquivalentTo(new[] { project.Id, project.Policy }));
            }

            this.transaction.Verify(dataStoreTransaction => dataStoreTransaction.DeferConstraintsAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.scope.Verify(transactionScope => transactionScope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Information, "CreateAsync", Times.Once());

            List<ValidationFailure> failures = [new("Name", "'Name' must not be empty.")];

            this.validator.Setup(projectValidator => projectValidator.ValidateAsync(It.Is<IFunctionalProject>(thing => thing.Name == null), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ValidationResult(failures));

            var invalid = await this.service.CreateAsync([new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = organization.Id }], CancellationToken.None);
            var unknownOwner = await this.service.CreateAsync([new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = Guid.NewGuid(), Name = "orphan" }],
                CancellationToken.None);

            var unlistedPart = await this.service.CreateAsync([new FunctionalProjectPolicy { Id = Guid.NewGuid() }], CancellationToken.None);
            var duplicate = await this.service.CreateAsync([new FunctionalProject { Id = existing.Id, BelongsTo = organization.Id, Name = "again" }],
                CancellationToken.None);

            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Throws(new InvalidOperationException("No acting user."));

            var unauthorized = await this.service.CreateAsync([new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = organization.Id, Name = "user" }],
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invalid.FirstError.Code, Is.EqualTo("thing.invalid"));
                Assert.That(invalid.FirstError.Description, Does.Contain("Name"));
                Assert.That(unknownOwner.FirstError.Code, Is.EqualTo("thing.reference.unknown"));
                Assert.That(unknownOwner.FirstError.Description, Does.Contain("belongsTo"));
                Assert.That(unlistedPart.FirstError.Code, Is.EqualTo("thing.owner.missing"));
                Assert.That(duplicate.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(duplicate.FirstError.Code, Is.EqualTo("thing.exists"));
                Assert.That(unauthorized.FirstError.Type, Is.EqualTo(ErrorType.Unauthorized));
            }

            this.dao.Verify(projectDao => projectDao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()),
                Times.Once);

            this.scope.Verify(transactionScope => transactionScope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(5));
            this.logger.VerifyLogged(LogLevel.Warning, "CreateAsync", Times.Exactly(5));
        }

        [Test]
        public async Task VerifyUpdateAsync()
        {
            Assert.That(() => this.service.UpdateAsync(null, CancellationToken.None), Throws.ArgumentNullException);

            var organization = this.Store(new Organization { Id = Guid.NewGuid() });
            var policy = this.Store(new FunctionalProjectPolicy { Id = Guid.NewGuid() });
            var project = this.Store(new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = organization.Id, Policy = policy.Id, Name = "project" });
            var conflicting = this.Store(new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = organization.Id, Name = "conflicting" });
            var failing = this.Store(new FunctionalProject { Id = Guid.NewGuid(), BelongsTo = organization.Id, Name = "failing" });

            var uniqueViolation = new Mock<DbException>();
            uniqueViolation.Setup(exception => exception.SqlState).Returns("23505");

            this.dao.Setup(projectDao => projectDao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.Is<IFunctionalProject>(thing => thing.Id == conflicting.Id),
                It.IsAny<CancellationToken>())).ThrowsAsync(uniqueViolation.Object);

            this.dao.Setup(projectDao => projectDao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.Is<IFunctionalProject>(thing => thing.Id == failing.Id),
                It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("The connection broke."));

            var updated = await this.service.UpdateAsync([project], CancellationToken.None);
            var missingId = Guid.NewGuid();
            var missing = await this.service.UpdateAsync([new FunctionalProject { Id = missingId, BelongsTo = organization.Id, Name = "missing" }], CancellationToken.None);
            var conflict = await this.service.UpdateAsync([conflicting], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.IsError, Is.False);
                Assert.That(updated.Value, Is.EqualTo(new[] { project }));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Description, Does.Contain(missingId.ToString()));
                Assert.That(conflict.FirstError.Code, Is.EqualTo("thing.unique.violated"));
                Assert.That(() => this.service.UpdateAsync([failing], CancellationToken.None), Throws.InvalidOperationException);
            }

            this.dao.Verify(projectDao => projectDao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.Is<IFunctionalProject>(thing => thing.Id == missingId),
                It.IsAny<CancellationToken>()), Times.Never);

            this.logger.VerifyLogged(LogLevel.Information, "UpdateAsync", Times.Once());
            this.logger.VerifyLogged(LogLevel.Warning, "UpdateAsync", Times.Exactly(2));
            this.logger.VerifyLogged(LogLevel.Error, "UpdateAsync", Times.Once());

            this.managedValueProvider.Setup(provider => provider.QueryActingUserId()).Throws(new InvalidOperationException("No acting user."));

            var unauthorized = await this.service.UpdateAsync([project], CancellationToken.None);

            Assert.That(unauthorized.FirstError.Code, Is.EqualTo("actingUser.missing"));
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            Assert.That(() => this.service.ReadByIdAsync(Guid.NewGuid(), null, CancellationToken.None), Throws.ArgumentNullException);

            var user = this.Store(new User { Id = Guid.NewGuid() });
            var policy = this.Store(new FunctionalProjectPolicy { Id = Guid.NewGuid() });
            var project = this.Store(new FunctionalProject { Id = Guid.NewGuid(), Policy = policy.Id, CreatedBy = user.Id, UpdatedBy = user.Id });

            var plain = await this.service.ReadByIdAsync(project.Id, new QueryParameter(), CancellationToken.None);
            var composed = await this.service.ReadByIdAsync(project.Id, new QueryParameter { IncludeComposed = true }, CancellationToken.None);
            var referenced = await this.service.ReadByIdAsync(project.Id, new QueryParameter { IncludeReferenced = true }, CancellationToken.None);
            var both = await this.service.ReadByIdAsync(project.Id, new QueryParameter { IncludeComposed = true, IncludeReferenced = true }, CancellationToken.None);
            var missingId = Guid.NewGuid();
            var missing = await this.service.ReadByIdAsync(missingId, new QueryParameter(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(plain.Value.Select(thing => thing.Id), Is.EqualTo(new[] { project.Id }));
                Assert.That(composed.Value.Select(thing => thing.Id), Is.EqualTo(new[] { project.Id, policy.Id }));
                Assert.That(referenced.Value.Select(thing => thing.Id), Is.EqualTo(new[] { project.Id, user.Id }));
                Assert.That(both.Value.Select(thing => thing.Id), Is.EqualTo(new[] { project.Id, policy.Id, user.Id }));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Description, Does.Contain(missingId.ToString()));
            }

            this.databaseHandler.Verify(handler => handler.BeginTransactionAsync(TransactionMode.ReadOnly, It.IsAny<CancellationToken>()), Times.Exactly(5));
            this.logger.VerifyLogged(LogLevel.Information, "ReadByIdAsync", Times.Exactly(4));
        }

        [Test]
        public async Task VerifyReadByIdsAsync()
        {
            Assert.That(() => this.service.ReadByIdsAsync(null, new QueryParameter(), CancellationToken.None), Throws.ArgumentNullException);

            var policy = this.Store(new FunctionalProjectPolicy { Id = Guid.NewGuid() });
            var project = this.Store(new FunctionalProject { Id = Guid.NewGuid(), Policy = policy.Id });
            Guid[] missingIds = [Guid.NewGuid(), Guid.NewGuid()];

            var found = await this.service.ReadByIdsAsync([project.Id, policy.Id], new QueryParameter(), CancellationToken.None);

            this.logger.VerifyLogged(LogLevel.Warning, "ReadByIdsAsync", Times.Never());

            var partlyFound = await this.service.ReadByIdsAsync([project.Id, .. missingIds], new QueryParameter(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(found.Value.Select(thing => thing.Id), Is.EquivalentTo(new[] { project.Id, policy.Id }));
                Assert.That(partlyFound.IsError, Is.False);
                Assert.That(partlyFound.Value.Select(thing => thing.Id), Is.EqualTo(new[] { project.Id }));
            }

            this.logger.VerifyLogged(LogLevel.Warning, "ReadByIdsAsync", Times.Once());
            this.logger.VerifyLogged(LogLevel.Warning, $"{missingIds[0]}, {missingIds[1]}", Times.Once());
            this.logger.VerifyLogged(LogLevel.Information, "ReadByIdsAsync", Times.Exactly(2));
        }

        [Test]
        public async Task VerifyReadAllAsync()
        {
            Assert.That(() => this.service.ReadAllAsync(null, CancellationToken.None), Throws.ArgumentNullException);

            var project = new FunctionalProject { Id = Guid.NewGuid() };

            this.dao.Setup(projectDao => projectDao.ReadAllAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<IFunctionalProject> { project });

            var all = await this.service.ReadAllAsync(new QueryParameter(), CancellationToken.None);

            Assert.That(all.Value, Is.EqualTo(new[] { project }));

            this.scope.Verify(transactionScope => transactionScope.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Information, "ReadAllAsync", Times.Once());
        }

        [Test]
        public async Task VerifyReadByIndexAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.service.ReadByIndexAsync(null, "value", new QueryParameter(), CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(() => this.service.ReadByIndexAsync("name", null, new QueryParameter(), CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(() => this.service.ReadByIndexAsync("name", "value", null, CancellationToken.None), Throws.ArgumentNullException);
            }

            var project = new FunctionalProject { Id = Guid.NewGuid(), Name = "alpha" };

            this.dao.Setup(projectDao => projectDao.ReadByIndexAsync(It.IsAny<IDataStoreTransaction>(), "name", "alpha", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<IFunctionalProject> { project });

            this.dao.Setup(projectDao => projectDao.ReadByIndexAsync(It.IsAny<IDataStoreTransaction>(), "unknown", It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ArgumentException("The class FunctionalProject has no index named unknown.", "indexName"));

            var found = await this.service.ReadByIndexAsync("name", "alpha", new QueryParameter(), CancellationToken.None);
            var unknown = await this.service.ReadByIndexAsync("unknown", "alpha", new QueryParameter(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(found.Value, Is.EqualTo(new[] { project }));
                Assert.That(unknown.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(unknown.FirstError.Code, Is.EqualTo("index.unknown"));
                Assert.That(unknown.FirstError.Description, Does.Contain("unknown"));
            }
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            Assert.That(() => this.service.DeleteAsync(null, CancellationToken.None), Throws.ArgumentNullException);

            var policy = this.Store(new FunctionalProjectPolicy { Id = Guid.NewGuid() });
            var project = this.Store(new FunctionalProject { Id = Guid.NewGuid(), Policy = policy.Id });
            var referencedProject = this.Store(new FunctionalProject { Id = Guid.NewGuid() });

            var refusal = new Mock<DbException>();
            refusal.Setup(exception => exception.SqlState).Returns("23503");

            this.dao.Setup(projectDao => projectDao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), referencedProject.Id, It.IsAny<CancellationToken>()))
                .ThrowsAsync(refusal.Object);

            var deleted = await this.service.DeleteAsync([project.Id, policy.Id], CancellationToken.None);
            var missingId = Guid.NewGuid();
            var missing = await this.service.DeleteAsync([project.Id, missingId], CancellationToken.None);
            var refused = await this.service.DeleteAsync([referencedProject.Id], CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.IsError, Is.False);
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Description, Does.Contain(missingId.ToString()));
                Assert.That(refused.FirstError.Code, Is.EqualTo("thing.delete.refused"));
                Assert.That(refused.FirstError.Description, Does.Contain(referencedProject.Id.ToString()));
            }

            this.dao.Verify(projectDao => projectDao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), project.Id, It.IsAny<CancellationToken>()), Times.Once);
            this.otherService.Verify(other => other.DeleteThingAsync(policy.Id, It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
            this.logger.VerifyLogged(LogLevel.Warning, "DeleteAsync", Times.Exactly(2));

            this.scope.Setup(transactionScope => transactionScope.IsOwner).Returns(false);

            var joined = await this.service.DeleteAsync([referencedProject.Id], CancellationToken.None);

            Assert.That(joined.FirstError.Code, Is.EqualTo("thing.delete.refused"));

            this.scope.Verify(transactionScope => transactionScope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
            this.logger.VerifyLogged(LogLevel.Warning, "DeleteAsync", Times.Exactly(2));
        }

        private T Store<T>(T thing) where T : IThing
        {
            this.stored[thing.Id] = thing;

            return thing;
        }

        private IReadOnlyList<(Guid Id, string ClassKind)> QueryStoredClassKinds(IReadOnlyList<Guid> ids)
        {
            return [.. ids.Distinct().Where(this.stored.ContainsKey).Select(id => (id, this.stored[id].GetType().Name))];
        }

        private IReadOnlyList<IThing> QueryStoredThings(IReadOnlyList<Guid> ids)
        {
            return [.. ids.Distinct().Where(this.stored.ContainsKey).Select(id => this.stored[id])];
        }
    }
}
