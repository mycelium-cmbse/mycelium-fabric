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
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    using NUnit.Framework;

    [TestFixture]
    public class ServiceBaseTestFixture
    {
        private const string ClassKind = "FunctionalProject";

        private const string OwnerClassKind = "Organization";

        private static readonly string[] CollectedOwnerClassKinds = ["Organization"];

        private readonly Guid organizationId = Guid.NewGuid();
        private Mock<IDao<IFunctionalProject>> dao;
        private Mock<IValidator<IFunctionalProject>> validator;
        private Mock<IThingChangeProcessor> thingChangeProcessor;
        private Mock<IDataStoreTransaction> transaction;
        private FakeLogger<FunctionalProjectService> logger;
        private FunctionalProjectService service;

        [SetUp]
        public void SetUp()
        {
            this.dao = new Mock<IDao<IFunctionalProject>>(MockBehavior.Strict);

            this.dao.Setup(dao => dao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IFunctionalProject project, CancellationToken _) => project.ToErrorOr());

            this.dao.Setup(dao => dao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, IFunctionalProject project, CancellationToken _) => project.ToErrorOr());

            this.dao.Setup(dao => dao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            this.validator = new Mock<IValidator<IFunctionalProject>>();
            this.validator.Setup(validator => validator.ValidateAsync(It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResult());
            this.transaction = new Mock<IDataStoreTransaction>();
            this.thingChangeProcessor = new Mock<IThingChangeProcessor>(MockBehavior.Strict);

            this.thingChangeProcessor.Setup(processor => processor.ReadAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<QueryParameter>(),
                    It.IsAny<Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>>>(), It.IsAny<CancellationToken>()))
                .Returns((string _, string _, QueryParameter _, Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>> read, CancellationToken _) =>
                    read(this.transaction.Object));

            this.logger = new FakeLogger<FunctionalProjectService>();

            this.service = new FunctionalProjectService(this.dao.Object, this.validator.Object, this.thingChangeProcessor.Object, this.logger);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new FunctionalProjectService(null, this.validator.Object, this.thingChangeProcessor.Object, this.logger),
                    Throws.ArgumentNullException);

                Assert.That(() => new FunctionalProjectService(this.dao.Object, null, this.thingChangeProcessor.Object, this.logger),
                    Throws.ArgumentNullException);

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, null, this.logger), Throws.ArgumentNullException);

                Assert.That(() => new FunctionalProjectService(this.dao.Object, this.validator.Object, this.thingChangeProcessor.Object, null),
                    Throws.ArgumentNullException);
            }
        }

        [Test]
        public void VerifyThingServiceMembers()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();
            var actingUserId = Guid.NewGuid();
            Dictionary<string, HashSet<Guid>> idsByClassKind = new(StringComparer.Ordinal);

            thingService.CollectOwnerIds(project, idsByClassKind);
            var parts = thingService.CreateRequiredParts(project);
            thingService.AssignManagedValuesOnCreate(project, actingUserId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(thingService.ClassKind, Is.EqualTo(ClassKind));
                Assert.That(thingService.RequiresOwner, Is.True);
                Assert.That(idsByClassKind.Keys, Is.EquivalentTo(CollectedOwnerClassKinds));
                Assert.That(idsByClassKind["Organization"], Is.EquivalentTo(new[] { this.organizationId }));
                Assert.That(parts, Has.Count.EqualTo(1));
                Assert.That(parts[0], Is.TypeOf<FunctionalProjectPolicy>());
                Assert.That(project.Policy, Is.EqualTo(parts[0].Id));
                Assert.That(((IFunctionalProjectPolicy)parts[0]).OwningProject, Is.EqualTo(project.Id));
                Assert.That(thingService.CreateRequiredParts(project), Has.Count.EqualTo(0));
                Assert.That(project.CreatedBy, Is.EqualTo(actingUserId));
                Assert.That(project.UpdatedBy, Is.EqualTo(actingUserId));
            }

            var updatingUserId = Guid.NewGuid();
            thingService.AssignManagedValuesOnUpdate(project, updatingUserId);
            thingService.CollectPartIds(project, idsByClassKind);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(project.CreatedBy, Is.EqualTo(actingUserId));
                Assert.That(project.UpdatedBy, Is.EqualTo(updatingUserId));
                Assert.That(idsByClassKind["FunctionalProjectPolicy"], Is.EquivalentTo(new[] { project.Policy }));
                Assert.That(() => thingService.CollectOwnerIds(project, null), Throws.ArgumentNullException);
                Assert.That(() => thingService.CollectPartIds(new User { Id = Guid.NewGuid() }, idsByClassKind), Throws.ArgumentException);
                Assert.That(() => thingService.CollectPartIds(null, idsByClassKind), Throws.ArgumentNullException);
                Assert.That(() => thingService.CreateRequiredParts(new User { Id = Guid.NewGuid() }), Throws.ArgumentException.With.Message.Contains(ClassKind));
            }
        }

        [Test]
        public async Task VerifyPrepareCreateAsync()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();

            var valid = await thingService.PrepareCreateAsync(project, this.transaction.Object, CancellationToken.None);

            this.validator.Setup(validator => validator.ValidateAsync(It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ValidationResult([new ValidationFailure("Name", "The name is required."), new ValidationFailure("Policy", "The policy is required.")]));

            var invalid = await thingService.PrepareCreateAsync(project, this.transaction.Object, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(valid.IsError, Is.False);
                Assert.That(invalid.Errors, Has.Count.EqualTo(2));
                Assert.That(invalid.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(invalid.FirstError.Code, Is.EqualTo("thing.invalid"));
                Assert.That(invalid.FirstError.Description, Does.Contain($"{ClassKind} {project.Id}").And.Contain("Name"));
                Assert.That(() => thingService.PrepareCreateAsync(new User(), this.transaction.Object, CancellationToken.None), Throws.ArgumentException);
            }

            this.validator.Verify(validator => validator.ValidateAsync(project, It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Test]
        public async Task VerifyPrepareUpdateAsync()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();

            var valid = await thingService.PrepareUpdateAsync(project, this.transaction.Object, CancellationToken.None);

            this.validator.Setup(validator => validator.ValidateAsync(It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ValidationResult([new ValidationFailure("Name", "The name is required.")]));

            var invalid = await thingService.PrepareUpdateAsync(project, this.transaction.Object, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(valid.IsError, Is.False);
                Assert.That(invalid.FirstError.Code, Is.EqualTo("thing.invalid"));
                Assert.That(invalid.FirstError.Description, Does.Contain("Name"));
                Assert.That(() => thingService.PrepareUpdateAsync(null, this.transaction.Object, CancellationToken.None), Throws.ArgumentNullException);
            }
        }

        [Test]
        public async Task VerifyStoreCreateAsync()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();

            var stored = await thingService.StoreCreateAsync(project, this.transaction.Object, CancellationToken.None);

            var refusal = DataStoreErrors.UniqueViolated(ClassKind, project.Id);

            this.dao.Setup(dao => dao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(refusal);

            var refused = await thingService.StoreCreateAsync(project, this.transaction.Object, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(stored.Value, Is.SameAs(project));
                Assert.That(refused.Errors, Is.EqualTo(new[] { refusal }));
                Assert.That(() => thingService.StoreCreateAsync(new User(), this.transaction.Object, CancellationToken.None), Throws.ArgumentException);
            }

            this.dao.Verify(dao => dao.CreateAsync(this.transaction.Object, project, It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Test]
        public async Task VerifyStoreUpdateAsync()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();

            var stored = await thingService.StoreUpdateAsync(project, this.transaction.Object, CancellationToken.None);

            this.dao.Setup(dao => dao.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(DataStoreErrors.NotFound(ClassKind, project.Id));

            var missing = await thingService.StoreUpdateAsync(project, this.transaction.Object, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(stored.Value, Is.SameAs(project));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Code, Is.EqualTo(DataStoreErrors.NotFoundCode));
                Assert.That(missing.FirstError.Description, Does.Contain($"{ClassKind} {project.Id}"));
            }

            this.dao.Verify(dao => dao.UpdateAsync(this.transaction.Object, project, It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Test]
        public async Task VerifyApplyOppositeCollectionsAsync()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();
            var secondProject = this.CreateProject();
            using var cancellationTokenSource = new CancellationTokenSource();

            this.dao.Setup(dao => dao.ApplyOppositeCollectionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<IFunctionalProject>>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await thingService.ApplyOppositeCollectionsAsync([project, secondProject], this.transaction.Object, cancellationTokenSource.Token);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => thingService.ApplyOppositeCollectionsAsync([project, new User { Id = Guid.NewGuid() }], this.transaction.Object,
                    CancellationToken.None), Throws.ArgumentException.With.Message.Contains(ClassKind));

                Assert.That(() => thingService.ApplyOppositeCollectionsAsync(null, this.transaction.Object, CancellationToken.None), Throws.ArgumentNullException);
            }

            this.dao.Verify(dao => dao.ApplyOppositeCollectionsAsync(this.transaction.Object,
                It.Is<IReadOnlyList<IFunctionalProject>>(projects => projects.SequenceEqual(new IFunctionalProject[] { project, secondProject })),
                cancellationTokenSource.Token), Times.Once);

            this.dao.Verify(dao => dao.ApplyOppositeCollectionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<IFunctionalProject>>(),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyDeleteThingAsync()
        {
            IThingService thingService = this.service;
            var id = Guid.NewGuid();

            var deleted = await thingService.DeleteThingAsync(id, this.transaction.Object, CancellationToken.None);

            this.dao.Setup(dao => dao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), id, It.IsAny<CancellationToken>())).ReturnsAsync(false);
            var alreadyRemoved = await thingService.DeleteThingAsync(id, this.transaction.Object, CancellationToken.None);

            var refusal = DataStoreErrors.ReferenceViolated(ClassKind, id);
            this.dao.Setup(dao => dao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), id, It.IsAny<CancellationToken>())).ReturnsAsync(refusal);
            var refused = await thingService.DeleteThingAsync(id, this.transaction.Object, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Value, Is.EqualTo(Result.Deleted));
                Assert.That(alreadyRemoved.Value, Is.EqualTo(Result.Deleted));
                Assert.That(refused.Errors, Is.EqualTo(new[] { refusal }));
            }

            this.dao.Verify(dao => dao.DeleteAsync(this.transaction.Object, id, It.IsAny<CancellationToken>()), Times.Exactly(3));
        }

        [Test]
        public async Task VerifyCheckReadAsync()
        {
            IThingService thingService = this.service;

            var checkedRead = await thingService.CheckReadAsync(this.CreateProject(), this.transaction.Object, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(checkedRead.IsError, Is.False);
                Assert.That(() => thingService.CheckReadAsync(new User(), this.transaction.Object, CancellationToken.None), Throws.ArgumentException);
            }
        }

        [Test]
        public async Task VerifyReadThingAsync()
        {
            var project = this.CreateProject();
            var missingId = Guid.NewGuid();
            using var cancellation = new CancellationTokenSource();
            var afterRead = new Mock<Func<IFunctionalProject, IDataStoreTransaction, CancellationToken, Task<ErrorOr<Success>>>>(MockBehavior.Strict);

            IThingService thingService = new AfterReadProjectService(this.dao.Object, this.validator.Object, this.thingChangeProcessor.Object, this.logger,
                afterRead.Object);

            this.dao.Setup(dao => dao.ReadByIdAsync(this.transaction.Object, project.Id, cancellation.Token)).ReturnsAsync(project);
            this.dao.Setup(dao => dao.ReadByIdAsync(this.transaction.Object, missingId, cancellation.Token)).ReturnsAsync((IFunctionalProject)null);
            afterRead.Setup(hook => hook(project, this.transaction.Object, cancellation.Token)).ReturnsAsync(Result.Success);

            var read = await thingService.ReadThingAsync(project.Id, this.transaction.Object, cancellation.Token);

            Assert.That(read.Value, Is.SameAs(project));
            afterRead.Verify(hook => hook(project, this.transaction.Object, cancellation.Token), Times.Once);

            // An object that is not stored reaches no hook.
            var missing = await thingService.ReadThingAsync(missingId, this.transaction.Object, cancellation.Token);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(missing.Errors, Has.Count.EqualTo(1));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(missing.FirstError.Description, Does.Contain($"{ClassKind} {missingId}"));
            }

            afterRead.VerifyNoOtherCalls();

            // The error of the hook is returned instead of the object read.
            var refusal = Error.Forbidden("read.refused", "the hook refuses the object");
            afterRead.Setup(hook => hook(project, this.transaction.Object, cancellation.Token)).ReturnsAsync(refusal);

            var refused = await thingService.ReadThingAsync(project.Id, this.transaction.Object, cancellation.Token);

            Assert.That(refused.Errors, Is.EqualTo([refusal]));

            // The read runs in the transaction it is given, so the processor opens none.
            this.thingChangeProcessor.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyValidateOwnersAsync()
        {
            IThingService thingService = this.service;
            var project = this.CreateProject();
            var organization = new Organization { Id = this.organizationId };
            var otherId = Guid.NewGuid();
            using var cancellation = new CancellationTokenSource();
            var ownerService = new Mock<IThingService>(MockBehavior.Strict);
            var thingServiceProvider = new Mock<IThingServiceProvider>(MockBehavior.Strict);

            // An empty chain names no owner, so nothing is resolved or read.
            var empty = await thingService.ValidateOwnersAsync(project, ReadOnlyMemory<Guid>.Empty, thingServiceProvider.Object, this.transaction.Object,
                cancellation.Token);

            Assert.That(empty.IsError, Is.False);

            // Only the last identifier is compared with the owner reference, so the owner named at another place of the chain is refused.
            var otherOwner = await thingService.ValidateOwnersAsync(project, new[] { this.organizationId, otherId }, thingServiceProvider.Object,
                this.transaction.Object, cancellation.Token);

            AssertContainerNotFound(otherOwner, project.Id, otherId);

            // An object that holds no owner reference has no owner a chain could name.
            var ownerless = new FunctionalProject { Id = Guid.NewGuid() };

            var noOwner = await thingService.ValidateOwnersAsync(ownerless, new[] { otherId }, thingServiceProvider.Object, this.transaction.Object,
                cancellation.Token);

            AssertContainerNotFound(noOwner, ownerless.Id, otherId);
            thingServiceProvider.VerifyNoOtherCalls();

            // The owner is read through its own service, which validates the rest of the chain.
            thingServiceProvider.Setup(provider => provider.Resolve(OwnerClassKind)).Returns(ownerService.Object);
            ownerService.Setup(service => service.ReadThingAsync(this.organizationId, this.transaction.Object, cancellation.Token)).ReturnsAsync(organization);

            ownerService.Setup(service => service.ValidateOwnersAsync(organization, It.Is<ReadOnlyMemory<Guid>>(ownerIds => ownerIds.ToArray().SequenceEqual(new[] { otherId })),
                    thingServiceProvider.Object, this.transaction.Object, cancellation.Token))
                .ReturnsAsync(Result.Success);

            var validated = await thingService.ValidateOwnersAsync(project, new[] { otherId, this.organizationId }, thingServiceProvider.Object,
                this.transaction.Object, cancellation.Token);

            Assert.That(validated.IsError, Is.False);
            ownerService.Verify(service => service.ReadThingAsync(this.organizationId, this.transaction.Object, cancellation.Token), Times.Once);

            ownerService.Verify(service => service.ValidateOwnersAsync(organization, It.IsAny<ReadOnlyMemory<Guid>>(), thingServiceProvider.Object,
                this.transaction.Object, cancellation.Token), Times.Once);

            // What the service of the owner answers for the rest of the chain is returned unchanged.
            var ownerError = Error.NotFound(IContainmentChainValidator.ContainerNotFoundCode, "the owner has another owner");

            ownerService.Setup(service => service.ValidateOwnersAsync(organization, It.IsAny<ReadOnlyMemory<Guid>>(), thingServiceProvider.Object,
                    this.transaction.Object, cancellation.Token))
                .ReturnsAsync(ownerError);

            var refusedByOwner = await thingService.ValidateOwnersAsync(project, new[] { otherId, this.organizationId }, thingServiceProvider.Object,
                this.transaction.Object, cancellation.Token);

            Assert.That(refusedByOwner.Errors, Is.EqualTo([ownerError]));

            // An error of the read of the owner, such as that of its after-read hook, ends the walk.
            var refusal = Error.Forbidden("read.refused", "the hook refuses the owner");
            ownerService.Setup(service => service.ReadThingAsync(this.organizationId, this.transaction.Object, cancellation.Token)).ReturnsAsync(refusal);
            ownerService.Invocations.Clear();

            var refusedRead = await thingService.ValidateOwnersAsync(project, new[] { otherId, this.organizationId }, thingServiceProvider.Object,
                this.transaction.Object, cancellation.Token);

            Assert.That(refusedRead.Errors, Is.EqualTo([refusal]));
            ownerService.Verify(service => service.ReadThingAsync(this.organizationId, this.transaction.Object, cancellation.Token), Times.Once);
            ownerService.VerifyNoOtherCalls();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => thingService.ValidateOwnersAsync(null, new[] { otherId }, thingServiceProvider.Object, this.transaction.Object, cancellation.Token),
                    Throws.ArgumentNullException);

                Assert.That(() => thingService.ValidateOwnersAsync(new User { Id = Guid.NewGuid() }, new[] { otherId }, thingServiceProvider.Object,
                    this.transaction.Object, cancellation.Token), Throws.ArgumentException.With.Message.Contains(ClassKind));
            }
        }

        [Test]
        public async Task ValidateOwnersAsync_ThroughTheServicesOfTwoOwners_RunsTheAfterReadHookOfEachOwner()
        {
            var project = this.CreateProject();
            var organization = new Organization { Id = this.organizationId };
            var otherId = Guid.NewGuid();
            using var cancellation = new CancellationTokenSource();

            // Through the generated services of two owners, each owner is read once and passes the after-read hook of its own service.
            var policy = new FunctionalProjectPolicy { Id = Guid.NewGuid(), OwningProject = project.Id };
            var organizationDao = new Mock<IDao<IOrganization>>(MockBehavior.Strict);
            var afterProjectRead = new Mock<Func<IFunctionalProject, IDataStoreTransaction, CancellationToken, Task<ErrorOr<Success>>>>(MockBehavior.Strict);
            var afterOrganizationRead = new Mock<Func<IOrganization, IDataStoreTransaction, CancellationToken, Task<ErrorOr<Success>>>>(MockBehavior.Strict);
            var ownerServiceProvider = new Mock<IThingServiceProvider>(MockBehavior.Strict);

            IThingService policyService = new FunctionalProjectPolicyService(new Mock<IDao<IFunctionalProjectPolicy>>(MockBehavior.Strict).Object,
                new Mock<IValidator<IFunctionalProjectPolicy>>().Object, this.thingChangeProcessor.Object, new FakeLogger<FunctionalProjectPolicyService>());

            ownerServiceProvider.Setup(provider => provider.Resolve(ClassKind)).Returns(new AfterReadProjectService(this.dao.Object, this.validator.Object,
                this.thingChangeProcessor.Object, this.logger, afterProjectRead.Object));

            ownerServiceProvider.Setup(provider => provider.Resolve(OwnerClassKind)).Returns(new AfterReadOrganizationService(organizationDao.Object,
                new Mock<IValidator<IOrganization>>().Object, this.thingChangeProcessor.Object, new FakeLogger<OrganizationService>(), afterOrganizationRead.Object));

            this.dao.Setup(dao => dao.ReadByIdAsync(this.transaction.Object, project.Id, cancellation.Token)).ReturnsAsync(project);
            organizationDao.Setup(dao => dao.ReadByIdAsync(this.transaction.Object, this.organizationId, cancellation.Token)).ReturnsAsync(organization);
            afterProjectRead.Setup(hook => hook(project, this.transaction.Object, cancellation.Token)).ReturnsAsync(Result.Success);
            afterOrganizationRead.Setup(hook => hook(organization, this.transaction.Object, cancellation.Token)).ReturnsAsync(Result.Success);

            var twoOwners = await policyService.ValidateOwnersAsync(policy, new[] { this.organizationId, project.Id }, ownerServiceProvider.Object,
                this.transaction.Object, cancellation.Token);

            Assert.That(twoOwners.IsError, Is.False);
            this.dao.Verify(dao => dao.ReadByIdAsync(this.transaction.Object, project.Id, cancellation.Token), Times.Once);
            this.dao.VerifyNoOtherCalls();
            afterProjectRead.Verify(hook => hook(project, this.transaction.Object, cancellation.Token), Times.Once);
            afterProjectRead.VerifyNoOtherCalls();
            organizationDao.Verify(dao => dao.ReadByIdAsync(this.transaction.Object, this.organizationId, cancellation.Token), Times.Once);
            organizationDao.VerifyNoOtherCalls();
            afterOrganizationRead.Verify(hook => hook(organization, this.transaction.Object, cancellation.Token), Times.Once);
            afterOrganizationRead.VerifyNoOtherCalls();

            // The hook of the second owner ends the walk: the identifier above it, which names no owner of the organization, is not reached.
            var secondRefusal = Error.Forbidden("read.refused", "the hook refuses the organization");
            afterOrganizationRead.Setup(hook => hook(organization, this.transaction.Object, cancellation.Token)).ReturnsAsync(secondRefusal);
            ownerServiceProvider.Invocations.Clear();

            var refusedSecondOwner = await policyService.ValidateOwnersAsync(policy, new[] { otherId, this.organizationId, project.Id }, ownerServiceProvider.Object,
                this.transaction.Object, cancellation.Token);

            Assert.That(refusedSecondOwner.Errors, Is.EqualTo([secondRefusal]));
            ownerServiceProvider.Verify(provider => provider.Resolve(ClassKind), Times.Once);
            ownerServiceProvider.Verify(provider => provider.Resolve(OwnerClassKind), Times.Once);
            ownerServiceProvider.VerifyNoOtherCalls();

            // The hook of the first owner ends the walk before the second owner is read.
            var firstRefusal = Error.Forbidden("read.refused", "the hook refuses the project");
            afterProjectRead.Setup(hook => hook(project, this.transaction.Object, cancellation.Token)).ReturnsAsync(firstRefusal);
            organizationDao.Invocations.Clear();
            afterOrganizationRead.Invocations.Clear();

            var refusedFirstOwner = await policyService.ValidateOwnersAsync(policy, new[] { this.organizationId, project.Id }, ownerServiceProvider.Object,
                this.transaction.Object, cancellation.Token);

            Assert.That(refusedFirstOwner.Errors, Is.EqualTo([firstRefusal]));
            organizationDao.VerifyNoOtherCalls();
            afterOrganizationRead.VerifyNoOtherCalls();
        }

        [Test]
        public async Task VerifyReadByIdAsync()
        {
            var project = this.CreateProject();
            var otherId = Guid.NewGuid();
            var queryParameter = new QueryParameter { IncludeComposed = true };

            this.dao.Setup(dao => dao.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IFunctionalProject)null);

            this.dao.Setup(dao => dao.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), project.Id, It.IsAny<CancellationToken>())).ReturnsAsync(project);

            var found = await this.service.ReadByIdAsync(project.Id, queryParameter, CancellationToken.None);
            var missing = await this.service.ReadByIdAsync(otherId, queryParameter, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(found.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(missing.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(missing.FirstError.Code, Is.EqualTo("thing.notFound"));
                Assert.That(missing.FirstError.Description, Does.Contain($"{ClassKind} {otherId}"));
            }

            this.thingChangeProcessor.Verify(processor => processor.ReadAsync(ClassKind, "ReadById", queryParameter,
                It.IsAny<Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

            this.dao.Verify(dao => dao.ReadByIdAsync(this.transaction.Object, otherId, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyReadByIdsAsync()
        {
            var project = this.CreateProject();
            var missingId = Guid.NewGuid();

            this.dao.Setup(dao => dao.ReadByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([project]);

            var complete = await this.service.ReadByIdsAsync([project.Id], new QueryParameter(), CancellationToken.None);

            Assert.That(this.logger.Collector.Count, Is.EqualTo(0));

            var partial = await this.service.ReadByIdsAsync([project.Id, missingId], new QueryParameter(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(complete.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(partial.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(() => this.service.ReadByIdsAsync(null, new QueryParameter(), CancellationToken.None), Throws.ArgumentNullException);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.logger.Collector.Count, Is.EqualTo(1));
                Assert.That(this.logger.LatestRecord.Level, Is.EqualTo(LogLevel.Warning));
                Assert.That(this.logger.LatestRecord.Message, Is.EqualTo($"ReadByIds of {ClassKind} found no stored object for the identifiers {missingId}"));
            }

            this.thingChangeProcessor.Verify(processor => processor.ReadAsync(ClassKind, "ReadByIds", It.IsAny<QueryParameter>(),
                It.IsAny<Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Test]
        public async Task VerifyReadAllAsync()
        {
            var project = this.CreateProject();

            this.dao.Setup(dao => dao.ReadAllAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>())).ReturnsAsync([project]);

            var read = await this.service.ReadAllAsync(new QueryParameter(), CancellationToken.None);

            this.dao.Setup(dao => dao.ReadAllAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

            var empty = await this.service.ReadAllAsync(new QueryParameter(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(read.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(empty.Value, Has.Count.EqualTo(0));
            }

            this.thingChangeProcessor.Verify(processor => processor.ReadAsync(ClassKind, "ReadAll", It.IsAny<QueryParameter>(),
                It.IsAny<Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Test]
        public async Task VerifyReadByIndexAsync()
        {
            var project = this.CreateProject();

            this.dao.Setup(dao => dao.HasIndex("name")).Returns(true);
            this.dao.Setup(dao => dao.ReadByIndexAsync(It.IsAny<IDataStoreTransaction>(), "name", "Project", It.IsAny<CancellationToken>())).ReturnsAsync([project]);
            this.dao.Setup(dao => dao.HasIndex("unknown")).Returns(false);

            var found = await this.service.ReadByIndexAsync("name", "Project", new QueryParameter(), CancellationToken.None);
            var unknown = await this.service.ReadByIndexAsync("unknown", "value", new QueryParameter(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(found.Value, Is.EqualTo(new IThing[] { project }));
                Assert.That(unknown.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(unknown.FirstError.Code, Is.EqualTo("index.unknown"));
                Assert.That(unknown.FirstError.Description, Does.Contain(ClassKind).And.Contain("unknown"));
                Assert.That(() => this.service.ReadByIndexAsync(null, "value", new QueryParameter(), CancellationToken.None), Throws.ArgumentNullException);
                Assert.That(() => this.service.ReadByIndexAsync("name", null, new QueryParameter(), CancellationToken.None), Throws.ArgumentNullException);
            }

            this.thingChangeProcessor.Verify(processor => processor.ReadAsync(ClassKind, "ReadByIndex", It.IsAny<QueryParameter>(),
                It.IsAny<Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

            this.dao.Verify(dao => dao.ReadByIndexAsync(It.IsAny<IDataStoreTransaction>(), "unknown", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task VerifyCreateAsync()
        {
            List<IThing> things = [this.CreateProject()];
            ErrorOr<IReadOnlyList<IThing>> expected = things;

            this.thingChangeProcessor.Setup(processor => processor.CreateAsync(ClassKind, things, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

            var created = await this.service.CreateAsync(things, CancellationToken.None);

            Assert.That(created.Value, Is.SameAs(things));
            this.thingChangeProcessor.Verify(processor => processor.CreateAsync(ClassKind, things, It.IsAny<CancellationToken>()), Times.Once);
            this.dao.Verify(dao => dao.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IFunctionalProject>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task VerifyUpdateAsync()
        {
            List<IThing> things = [this.CreateProject()];
            ErrorOr<IReadOnlyList<IThing>> expected = Error.NotFound("thing.notFound", "missing");

            this.thingChangeProcessor.Setup(processor => processor.UpdateAsync(ClassKind, things, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

            var updated = await this.service.UpdateAsync(things, CancellationToken.None);

            Assert.That(updated.FirstError.Code, Is.EqualTo("thing.notFound"));
            this.thingChangeProcessor.Verify(processor => processor.UpdateAsync(ClassKind, things, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyDeleteAsync()
        {
            List<Guid> ids = [Guid.NewGuid()];

            this.thingChangeProcessor.Setup(processor => processor.DeleteAsync(ClassKind, ids, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var deleted = await this.service.DeleteAsync(ids, CancellationToken.None);

            Assert.That(deleted.IsError, Is.False);
            this.thingChangeProcessor.Verify(processor => processor.DeleteAsync(ClassKind, ids, It.IsAny<CancellationToken>()), Times.Once);
            this.dao.Verify(dao => dao.DeleteAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        private static void AssertContainerNotFound(ErrorOr<Success> result, Guid id, Guid ownerId)
        {
            Assert.That(result.IsError, Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Errors, Has.Count.EqualTo(1));
                Assert.That(result.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(result.FirstError.Code, Is.EqualTo(IContainmentChainValidator.ContainerNotFoundCode));
                Assert.That(result.FirstError.Description, Is.EqualTo($"The data store holds no {ClassKind} {id} owned by {ownerId}"));
            }
        }

        private FunctionalProject CreateProject()
        {
            return new FunctionalProject { Id = Guid.NewGuid(), Name = "Project", OwningOrganization = this.organizationId };
        }

        // Overrides the after-read hook as a handwritten partial of a generated service does, and passes it to a mock.
        private sealed class AfterReadProjectService(IDao<IFunctionalProject> dao, IValidator<IFunctionalProject> validator, IThingChangeProcessor thingChangeProcessor,
            ILogger<FunctionalProjectService> logger, Func<IFunctionalProject, IDataStoreTransaction, CancellationToken, Task<ErrorOr<Success>>> afterRead)
            : FunctionalProjectService(dao, validator, thingChangeProcessor, logger)
        {
            protected override Task<ErrorOr<Success>> OnAfterReadAsync(IFunctionalProject thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
            {
                return afterRead(thing, transaction, cancellationToken);
            }
        }

        // The same override for the service of the owner of a project.
        private sealed class AfterReadOrganizationService(IDao<IOrganization> dao, IValidator<IOrganization> validator, IThingChangeProcessor thingChangeProcessor,
            ILogger<OrganizationService> logger, Func<IOrganization, IDataStoreTransaction, CancellationToken, Task<ErrorOr<Success>>> afterRead)
            : OrganizationService(dao, validator, thingChangeProcessor, logger)
        {
            protected override Task<ErrorOr<Success>> OnAfterReadAsync(IOrganization thing, IDataStoreTransaction transaction, CancellationToken cancellationToken)
            {
                return afterRead(thing, transaction, cancellationToken);
            }
        }
    }
}
