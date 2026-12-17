// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectServiceTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Pim
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;
    using Mycelium.SDK.Library;

    using SysML2.NET.PIM.DTO;

    [TestFixture]
    public class ProjectServiceTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid BranchId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid ForeignBranchId = Guid.Parse("33333333-3333-3333-3333-444444444444");

        private static readonly StandardLibraryProject KernelLibraries = new StandardLibraryCatalog().GetProject(StandardLibraryNames.KernelLibraries);

        private ServiceMocks serviceMocks;

        private Mock<ILogger<ProjectService>> logger;

        private Mock<IProjectRepository> projectRepository;

        private Mock<IBranchRepository> branchRepository;

        private Mock<ICommitRepository> commitRepository;

        private Mock<IHeadRepository> headRepository;

        private ProjectService service;

        [SetUp]
        public void SetUp()
        {
            this.serviceMocks = new ServiceMocks(ProjectId);
            this.logger = new Mock<ILogger<ProjectService>>();
            this.logger.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
            this.projectRepository = new Mock<IProjectRepository>(MockBehavior.Strict);
            this.branchRepository = new Mock<IBranchRepository>(MockBehavior.Strict);
            this.commitRepository = new Mock<ICommitRepository>(MockBehavior.Strict);
            this.headRepository = new Mock<IHeadRepository>(MockBehavior.Strict);

            this.projectRepository.Setup(repository => repository.LockIdentifierAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.projectRepository.Setup(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Project>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Project created, CancellationToken _) => created);

            this.projectRepository.Setup(repository => repository.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Project>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Project updated, CancellationToken _) => updated);

            this.commitRepository.Setup(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Commit created, CancellationToken _) => created);

            this.branchRepository.Setup(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Branch>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Branch created, CancellationToken _) => created);

            this.headRepository.Setup(repository => repository.CreateHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.service = new ProjectService(this.serviceMocks.DatabaseHandler.Object, this.serviceMocks.ProjectScope.Object, this.projectRepository.Object,
                this.branchRepository.Object, this.commitRepository.Object, this.headRepository.Object, this.serviceMocks.PermissionService.Object, this.logger.Object);
        }

        [Test]
        public async Task VerifyCreateProjectAsync()
        {
            Assert.That(() => this.service.CreateProjectAsync(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            var unnamed = await this.service.CreateProjectAsync(new Project { Description = "no name" }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unnamed.FirstError.Code, Is.EqualTo("project.name.missing"));
                this.serviceMocks.DatabaseHandler.Verify(handler => handler.BeginTransactionAsync(It.IsAny<TransactionMode>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            var created = await this.service.CreateProjectAsync(new Project { Name = "the project", Description = "the description" }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.Value.Name, Is.EqualTo("the project"));
                Assert.That(created.Value.Alias, Does.Contain("the project"));
                Assert.That(created.Value.Description, Is.EqualTo("the description"));
                this.serviceMocks.VerifyCommitted(TransactionMode.ReadWrite);
            }

            this.branchRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(),
                It.Is<Branch>(branch => branch.Id == created.Value.DefaultBranch && branch.Name == ProjectService.DefaultBranchName && branch.OwningProject == created.Value.Id
                                        && branch.Head != Guid.Empty), It.IsAny<CancellationToken>()), Times.Once);

            this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(),
                It.Is<Commit>(commit => commit.OwningProject == created.Value.Id && commit.PreviousCommits.Count == 0 && commit.Change.Count == 0),
                    It.IsAny<CancellationToken>()), Times.Once);

            this.headRepository.Verify(repository => repository.CreateHeadAsync(It.IsAny<IDataStoreTransaction>(), created.Value.DefaultBranch, null,
                It.IsAny<CancellationToken>()), Times.Once);

            this.serviceMocks.Reset();

            this.headRepository.Setup(repository => repository.CreateHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.create"));

            var headless = await this.service.CreateProjectAsync(new Project { Name = "the project" }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(headless.FirstError.Code, Is.EqualTo("head.create"));
                this.serviceMocks.VerifyRolledBack();
            }

            this.serviceMocks.Reset();

            var storeException = new InvalidOperationException("the store failed");

            this.commitRepository.Setup(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("store.failed", metadata: new Dictionary<string, object> { ["exception"] = storeException }));

            var failed = await this.service.CreateProjectAsync(new Project { Name = "the project" }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failed.FirstError.Code, Is.EqualTo("store.failed"));
                this.serviceMocks.VerifyRolledBack();
                this.logger.Verify(log => log.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), storeException,
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once);
            }
        }

        [Test]
        public async Task VerifyGetProjectByIdAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ProjectService(this.serviceMocks.DatabaseHandler.Object, this.serviceMocks.ProjectScope.Object, this.projectRepository.Object,
                    this.branchRepository.Object, this.commitRepository.Object, null, this.serviceMocks.PermissionService.Object, this.logger.Object),
                    Throws.TypeOf<ArgumentNullException>());

                Assert.That(() => new ProjectService(this.serviceMocks.DatabaseHandler.Object, this.serviceMocks.ProjectScope.Object, this.projectRepository.Object,
                    this.branchRepository.Object, this.commitRepository.Object, this.headRepository.Object, null, this.logger.Object),
                    Throws.TypeOf<ArgumentNullException>());

                Assert.That(() => new ProjectService(this.serviceMocks.DatabaseHandler.Object, this.serviceMocks.ProjectScope.Object, this.projectRepository.Object,
                    this.branchRepository.Object, this.commitRepository.Object, this.headRepository.Object, this.serviceMocks.PermissionService.Object, null),
                    Throws.TypeOf<ArgumentNullException>());
            }

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Project { Id = ProjectId });

            var project = await this.service.GetProjectByIdAsync(ProjectId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(project.Value.Id, Is.EqualTo(ProjectId));
                this.logger.VerifyLogged(LogLevel.Warning, "GetProjectByIdAsync", Times.Never());
                this.logger.VerifyLogged(LogLevel.Error, "GetProjectByIdAsync", Times.Never());
            }

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("project.notFound"));

            await this.service.GetProjectByIdAsync(ProjectId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                this.logger.VerifyLogged(LogLevel.Warning, "GetProjectByIdAsync failed with project.notFound", Times.Once());
                this.logger.VerifyLogged(LogLevel.Error, "GetProjectByIdAsync", Times.Never());
            }

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Error> { Error.NotFound("project.notFound"), Error.Unexpected("store.failed") });

            await this.service.GetProjectByIdAsync(ProjectId, CancellationToken.None);

            this.logger.VerifyLogged(LogLevel.Error, "GetProjectByIdAsync failed with project.notFound, store.failed", Times.Once());

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new TimeoutException());

            Assert.That(() => this.service.GetProjectByIdAsync(ProjectId, CancellationToken.None), Throws.TypeOf<TimeoutException>());

            this.logger.VerifyLogged(LogLevel.Error, "GetProjectByIdAsync threw TimeoutException", Times.Once());

            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException());

            Assert.That(() => this.service.GetProjectByIdAsync(ProjectId, cancellation.Token), Throws.InstanceOf<OperationCanceledException>());

            this.logger.VerifyLogged(LogLevel.Error, "threw OperationCanceledException", Times.Never());
        }

        [Test]
        public async Task VerifyUpdateProjectAsync()
        {
            Assert.That(() => this.service.UpdateProjectAsync(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            this.projectRepository.Setup(repository => repository.ReadForUpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("project.notFound"));

            this.projectRepository.Setup(repository => repository.ReadForUpdateAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new Project { Id = ProjectId, Name = "old name", Alias = ["old name"], Description = "old description", DefaultBranch = BranchId });

            this.branchRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Branch { Id = BranchId, OwningProject = ProjectId });

            this.branchRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ForeignBranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Branch { Id = ForeignBranchId, OwningProject = Guid.NewGuid() });

            var unchanged = await this.service.UpdateProjectAsync(new Project { Id = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unchanged.Value.Name, Is.EqualTo("old name"));
                Assert.That(unchanged.Value.Description, Is.EqualTo("old description"));
                Assert.That(unchanged.Value.DefaultBranch, Is.EqualTo(BranchId));
            }

            var renamed = await this.service.UpdateProjectAsync(new Project { Id = ProjectId, Name = "new name", DefaultBranch = BranchId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(renamed.Value.Name, Is.EqualTo("new name"));
                Assert.That(renamed.Value.Alias, Is.EquivalentTo(["old name", "new name"]));
            }

            var foreignBranch = await this.service.UpdateProjectAsync(new Project { Id = ProjectId, DefaultBranch = ForeignBranchId }, CancellationToken.None);

            Assert.That(foreignBranch.FirstError.Type, Is.EqualTo(ErrorType.NotFound));

            var unknownProject = await this.service.UpdateProjectAsync(new Project { Id = Guid.NewGuid(), Name = "any" }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unknownProject.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                this.projectRepository.Verify(repository => repository.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Project>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            }

            this.serviceMocks.PermissionService.Verify(service => service.AuthorizeAsync(ProjectId, ProjectOperation.Administer, It.IsAny<CancellationToken>()),
                Times.AtLeastOnce);

            this.DenyAdministration(KernelLibraries.Id);

            var library = await this.service.UpdateProjectAsync(new Project { Id = KernelLibraries.Id, Name = "renamed library" }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(library.FirstError.Code, Is.EqualTo("project.readOnly"));

                this.projectRepository.Verify(repository => repository.ReadForUpdateAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.Id, It.IsAny<CancellationToken>()),
                    Times.Never);
            }
        }

        [Test]
        public async Task VerifyDeleteProjectAsync()
        {
            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("project.notFound"));

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Project { Id = ProjectId });

            this.projectRepository.Setup(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Deleted);

            var deleted = await this.service.DeleteProjectAsync(ProjectId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Value.Id, Is.EqualTo(ProjectId));
                this.serviceMocks.VerifyCommitted(TransactionMode.ReadWrite);
            }

            Assert.That((await this.service.DeleteProjectAsync(Guid.NewGuid(), CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.NotFound));

            this.serviceMocks.Reset();

            this.projectRepository.Setup(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Conflict("project.used"));

            var used = await this.service.DeleteProjectAsync(ProjectId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(used.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                this.serviceMocks.VerifyRolledBack();
            }

            this.DenyAdministration(KernelLibraries.Id);

            var library = await this.service.DeleteProjectAsync(KernelLibraries.Id, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(library.FirstError.Code, Is.EqualTo("project.readOnly"));

                this.projectRepository.Verify(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.Id, It.IsAny<CancellationToken>()),
                    Times.Never);
            }
        }

        [Test]
        public async Task VerifyProvisionStandardLibraryProjectAsync()
        {
            Assert.That(() => this.service.ProvisionStandardLibraryProjectAsync(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("project.notFound"));

            var created = await this.service.ProvisionStandardLibraryProjectAsync(KernelLibraries, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.Value.Id, Is.EqualTo(KernelLibraries.Id));
                Assert.That(created.Value.Name, Is.EqualTo(KernelLibraries.Name));
                Assert.That(created.Value.DefaultBranch, Is.EqualTo(KernelLibraries.DefaultBranchId));
                this.serviceMocks.VerifyCommitted(TransactionMode.ReadWrite);

                this.projectRepository.Verify(repository => repository.LockIdentifierAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.Id,
                    It.IsAny<CancellationToken>()), Times.Once);
            }

            this.headRepository.Verify(repository => repository.CreateHeadAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.DefaultBranchId, null,
                It.IsAny<CancellationToken>()), Times.Once);

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(created.Value);

            var existing = await this.service.ProvisionStandardLibraryProjectAsync(KernelLibraries, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(existing.Value, Is.SameAs(created.Value));

                this.projectRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Project>(), It.IsAny<CancellationToken>()),
                    Times.Once);
            }

            this.projectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("store.failed"));

            Assert.That((await this.service.ProvisionStandardLibraryProjectAsync(KernelLibraries, CancellationToken.None)).FirstError.Code, Is.EqualTo("store.failed"));

            this.projectRepository.Setup(repository => repository.LockIdentifierAsync(It.IsAny<IDataStoreTransaction>(), KernelLibraries.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("lock.failed"));

            Assert.That((await this.service.ProvisionStandardLibraryProjectAsync(KernelLibraries, CancellationToken.None)).FirstError.Code, Is.EqualTo("lock.failed"));

            this.DenyAdministration(KernelLibraries.Id);

            var denied = await this.service.ProvisionStandardLibraryProjectAsync(KernelLibraries, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(denied.FirstError.Code, Is.EqualTo("project.readOnly"));
                this.projectRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Project>(), It.IsAny<CancellationToken>()),
                    Times.Once);
            }
        }

        private void DenyAdministration(Guid projectId)
        {
            this.serviceMocks.PermissionService.Setup(service => service.AuthorizeAsync(projectId, ProjectOperation.Administer, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Forbidden("project.readOnly"));
        }
    }
}
