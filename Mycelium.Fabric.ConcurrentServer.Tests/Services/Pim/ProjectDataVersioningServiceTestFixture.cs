// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectDataVersioningServiceTestFixture.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Pim;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services;
    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;
    using Mycelium.SDK.Library;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.Core.DTO.Root.Dependencies;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    [TestFixture]
    public class ProjectDataVersioningServiceTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid OtherProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid UnknownProjectId = Guid.Parse("11111111-1111-1111-1111-999999999999");

        private static readonly Guid BranchId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid FeatureBranchId = Guid.Parse("33333333-3333-3333-3333-555555555555");

        private static readonly Guid OtherBranchId = Guid.Parse("33333333-3333-3333-3333-444444444444");

        private static readonly Guid BaseCommitId = Guid.Parse("44444444-4444-4444-4444-000000000000");

        private static readonly Guid HeadCommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid TheirCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        private static readonly Guid SecondTheirCommitId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid DescendantCommitId = Guid.Parse("44444444-4444-4444-4444-555555555555");

        private static readonly Guid ForeignCommitId = Guid.Parse("44444444-4444-4444-4444-333333333333");

        private static readonly Guid ElementXId = Guid.Parse("55555555-5555-5555-5555-000000000001");

        private static readonly Guid ElementYId = Guid.Parse("55555555-5555-5555-5555-000000000002");

        private static readonly Guid ElementZId = Guid.Parse("55555555-5555-5555-5555-000000000003");

        private static readonly Guid RelationshipId = Guid.Parse("55555555-5555-5555-5555-000000000004");

        private static readonly Guid UsageId = Guid.Parse("55555555-5555-5555-5555-000000000005");

        private static readonly string[] CommitOperations =
        [
            nameof(IHeadRepository.BeginChangeAsync), nameof(ICommitGraphRepository.ReadHeadVersionsByIdsAsync), nameof(IDataVersionRepository.CreateIdentitiesAsync),
            nameof(IHeadRepository.PutAsync),
            nameof(IHeadRepository.ReadChangesAsync), nameof(IHeadRepository.ReadUnsettledAsync), nameof(IHeadRepository.ReadOwnershipCyclesAsync),
            nameof(IChangeValidator.ValidateAsync),
            nameof(ICommitRepository.CreateAsync), nameof(IDataVersionRepository.CreateChangeAsync), nameof(IHeadRepository.SetVersionsAsync),
            nameof(ICommitGraphRepository.MoveHeadAsync)
        ];

        private ServiceMocks serviceMocks;

        private Mock<ILogger<ProjectDataVersioningService>> logger;

        private Mock<IBranchRepository> branchRepository;

        private Mock<ITagRepository> tagRepository;

        private Mock<ICommitRepository> commitRepository;

        private Mock<IDataVersionRepository> dataVersionRepository;

        private Mock<ICommitGraphRepository> commitGraphRepository;

        private Mock<IDataRepository> dataRepository;

        private Mock<IHeadRepository> headRepository;

        private Mock<IReferenceCatalog> referenceCatalog;

        private Mock<IChangeExpander> changeExpander;

        private Mock<IChangeValidator> changeValidator;

        private Dictionary<Guid, Commit> commits;

        private Dictionary<Guid, Guid[]> branchesAtOrAfter;

        private Dictionary<(Guid Ancestor, Guid Descendant), Guid[]> changedSince;

        private List<string> calls;

        private List<HeadChange> captured;

        private HashSet<Guid> goneFromHead;

        private List<Guid[]> headStateReads;

        private Dictionary<Guid, HeadChange[]> cascades;

        private Dictionary<Guid, List<DataVersion>> states;

        private Branch branch;

        private ProjectDataVersioningService service;

        [SetUp]
        public void SetUp()
        {
            this.serviceMocks = new ServiceMocks(ProjectId);
            this.logger = new Mock<ILogger<ProjectDataVersioningService>>();
            this.logger.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
            this.branchRepository = new Mock<IBranchRepository>(MockBehavior.Strict);
            this.tagRepository = new Mock<ITagRepository>(MockBehavior.Strict);
            this.commitRepository = new Mock<ICommitRepository>(MockBehavior.Strict);
            this.dataVersionRepository = new Mock<IDataVersionRepository>(MockBehavior.Strict);
            this.commitGraphRepository = new Mock<ICommitGraphRepository>(MockBehavior.Strict);
            this.dataRepository = new Mock<IDataRepository>(MockBehavior.Strict);
            this.headRepository = new Mock<IHeadRepository>(MockBehavior.Strict);
            this.referenceCatalog = new Mock<IReferenceCatalog>(MockBehavior.Strict);
            this.changeExpander = new Mock<IChangeExpander>(MockBehavior.Strict);

            this.changeExpander.Setup(expander => expander.ComputeEffectsAsync(It.IsAny<IChangeContext>(), It.IsAny<IReadOnlyList<DataVersion>>(), It.IsAny<EffectPhase>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>(Array.Empty<DataVersion>()));

            this.changeValidator = new Mock<IChangeValidator>(MockBehavior.Strict);

            this.changeValidator.Setup(validator => validator.ValidateAsync(It.IsAny<IChangeContext>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IChangeValidator.ValidateAsync)))
                .ReturnsAsync(Result.Success);

            this.commits = new Dictionary<Guid, Commit>
            {
                [BaseCommitId] = new() { Id = BaseCommitId, OwningProject = ProjectId, Created = DateTime.UtcNow.AddDays(-2) },
                [HeadCommitId] = new() { Id = HeadCommitId, OwningProject = ProjectId, Created = DateTime.UtcNow.AddDays(1), PreviousCommits = [BaseCommitId] },
                [TheirCommitId] = new() { Id = TheirCommitId, OwningProject = ProjectId, Created = DateTime.UtcNow.AddDays(-1), PreviousCommits = [BaseCommitId] },
                [SecondTheirCommitId] = new() { Id = SecondTheirCommitId, OwningProject = ProjectId, Created = DateTime.UtcNow.AddDays(-1), PreviousCommits = [BaseCommitId] },
                [DescendantCommitId] = new() { Id = DescendantCommitId, OwningProject = ProjectId, Created = DateTime.UtcNow.AddHours(-1), PreviousCommits = [TheirCommitId] },
                [ForeignCommitId] = new() { Id = ForeignCommitId, OwningProject = OtherProjectId, Created = DateTime.UtcNow.AddDays(-1) }
            };

            this.states = new Dictionary<Guid, List<DataVersion>>
            {
                [BaseCommitId] = [Version(ElementXId), Version(ElementYId)],
                [ForeignCommitId] = []
            };

            this.states[HeadCommitId] = [.. this.states[BaseCommitId]];
            this.states[TheirCommitId] = [.. this.states[BaseCommitId]];
            this.states[SecondTheirCommitId] = [.. this.states[BaseCommitId]];
            this.states[DescendantCommitId] = [.. this.states[BaseCommitId]];

            this.branch = new Branch { Id = BranchId, Name = "main", OwningProject = ProjectId, Head = HeadCommitId };

            this.serviceMocks.ProjectRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new Project { Id = ProjectId, Name = "project", DefaultBranch = BranchId });

            this.serviceMocks.ProjectRepository.Setup(repository => repository.ReadForUpdateAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new Project { Id = ProjectId, Name = "project", DefaultBranch = BranchId });

            this.branchRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("branch.notFound"));

            this.branchRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<CancellationToken>())).ReturnsAsync(() => this.branch);

            this.branchRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), FeatureBranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Branch { Id = FeatureBranchId, OwningProject = ProjectId, Head = TheirCommitId });

            this.branchRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), OtherBranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Branch { Id = OtherBranchId, OwningProject = OtherProjectId, Head = ForeignCommitId });

            this.branchRepository.Setup(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Branch>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Branch created, CancellationToken _) => created);

            this.branchRepository.Setup(repository => repository.ReadByFilterAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<SearchFilter>(), It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<Branch>());

            this.commitRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, CancellationToken _) =>
                    this.commits.TryGetValue(commitId, out var commit) ? commit : Error.NotFound("commit.notFound"));

            this.commitRepository.Setup(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(ICommitRepository.CreateAsync)))
                .ReturnsAsync((IDataStoreTransaction _, Commit created, CancellationToken _) => created);

            this.commitGraphRepository.Setup(repository => repository.ReadVersionedDataAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, CancellationToken _) => ErrorOrFactory.From<IReadOnlyList<DataVersion>>(this.states[commitId]));

            this.commitGraphRepository.Setup(repository => repository.ReadHeadVersionsByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .Callback((IDataStoreTransaction _, Guid _, IReadOnlyCollection<Guid> identityIds, CancellationToken _) =>
                {
                    this.Called(nameof(ICommitGraphRepository.ReadHeadVersionsByIdsAsync));
                    this.headStateReads.Add([.. identityIds]);
                })
                .ReturnsAsync((IDataStoreTransaction _, Guid branchId, IReadOnlyCollection<Guid> identityIds, CancellationToken _) =>
                    this.HeadStateOf(branchId, identityIds));

            this.commitGraphRepository.Setup(repository => repository.ReadHeadVersionsOfKindsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.Is<IReadOnlyCollection<ClassKind>>(classKinds => classKinds.SequenceEqual(new[] { ClassKind.ProjectUsage })), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid branchId, IReadOnlyCollection<ClassKind> _, CancellationToken _) =>
                    ErrorOrFactory.From<IReadOnlyList<DataVersion>>([.. this.HeadState(branchId).Where(version => version.Payload is ProjectUsage)]));

            this.commitGraphRepository.Setup(repository => repository.ReadVersionsByIdsInHistoryAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, IReadOnlyCollection<Guid> identityIds, CancellationToken _) => this.StateOf(commitId, identityIds));

            this.commitGraphRepository.Setup(repository => repository.ReadVersionsOfKindsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.Is<IReadOnlyCollection<ClassKind>>(classKinds => classKinds.SequenceEqual(new[] { ClassKind.ProjectUsage })), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, IReadOnlyCollection<ClassKind> _, CancellationToken _) =>
                    ErrorOrFactory.From<IReadOnlyList<DataVersion>>([.. this.states[commitId].Where(version => version.Payload is ProjectUsage)]));

            this.commitGraphRepository.Setup(repository => repository.ReadAncestryAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, CancellationToken _) =>
                    ErrorOrFactory.From<IReadOnlyList<Commit>>([this.commits[commitId], .. this.commits[commitId].PreviousCommits.Select(parentId => this.commits[parentId])]));

            this.commitGraphRepository.Setup(repository => repository.ReadAncestryAsync(It.IsAny<IDataStoreTransaction>(), HeadCommitId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<Commit>>([this.commits[HeadCommitId], this.commits[BaseCommitId]]));

            this.commitGraphRepository.Setup(repository => repository.ReadMergeBaseAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(this.commits[BaseCommitId]);

            this.commitGraphRepository.Setup(repository => repository.MoveHeadAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<Guid?>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(ICommitGraphRepository.MoveHeadAsync)))
                .ReturnsAsync((IDataStoreTransaction _, Guid _, Guid? expectedHeadId, Guid newHeadId, CancellationToken _) => this.MoveHead(expectedHeadId, newHeadId));

            this.dataVersionRepository.Setup(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                It.IsAny<IReadOnlyList<DataVersion>>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IDataVersionRepository.CreateChangeAsync)))
                .ReturnsAsync(Result.Success);

            this.calls = [];
            this.captured = [];
            this.goneFromHead = [];
            this.headStateReads = [];
            this.branchesAtOrAfter = [];
            this.changedSince = [];

            this.commitGraphRepository.Setup(repository => repository.ReadBranchesAtOrAfterAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid commitId, Guid _, CancellationToken _) =>
                    ErrorOrFactory.From<IReadOnlyList<Guid>>(this.branchesAtOrAfter.GetValueOrDefault(commitId, [])));

            this.commitGraphRepository.Setup(repository => repository.ReadIdentitiesChangedSinceAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid ancestorId, Guid descendantId, CancellationToken _) =>
                    this.changedSince.TryGetValue((ancestorId, descendantId), out var changedIds)
                        ? ErrorOrFactory.From<IReadOnlyList<Guid>>(changedIds)
                        : Error.Conflict("commit.notAncestor"));
            this.cascades = [];

            this.SetUpHead();

            this.referenceCatalog.Setup(catalog => catalog.Describe(It.IsAny<IData>(), It.IsAny<Guid>()))
                .Returns((IData data, Guid versionId) => new HeadElement(data.Id, versionId, ClassKind.PartUsage, null, false, false, false, []));

            this.referenceCatalog.Setup(catalog => catalog.WithoutReferencesTo(It.IsAny<IData>(), It.IsAny<ISet<Guid>>()))
                .Returns((IData data, ISet<Guid> _) => data);

            this.referenceCatalog.Setup(catalog => catalog.ConcreteKindsOf(It.IsAny<string>()))
                .Returns((string metaclassName) => new HashSet<ClassKind> { Enum.Parse<ClassKind>(metaclassName) });

            this.dataVersionRepository.Setup(repository => repository.CreateIdentitiesAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, It.IsAny<IReadOnlyList<IData>>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IDataVersionRepository.CreateIdentitiesAsync)))
                .ReturnsAsync(Result.Success);

            this.commitGraphRepository.Setup(repository => repository.ReadLastLiveVersionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>(Array.Empty<DataVersion>()));

            this.service = new ProjectDataVersioningService(this.serviceMocks.DatabaseHandler.Object, this.serviceMocks.ProjectScope.Object,
                this.serviceMocks.ProjectRepository.Object, this.branchRepository.Object, this.tagRepository.Object, this.commitRepository.Object,
                this.dataVersionRepository.Object, this.commitGraphRepository.Object, this.dataRepository.Object, this.headRepository.Object,
                this.referenceCatalog.Object, this.changeExpander.Object, this.changeValidator.Object, Options.Create(new ProjectDataVersioningOptions()),
                this.serviceMocks.PermissionService.Object, this.logger.Object);
        }

        [Test]
        public async Task VerifyGetBranchByIdAsync()
        {
            var branch = await this.service.GetBranchByIdAsync(ProjectId, BranchId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(branch.Value, Is.SameAs(this.branch));
                this.serviceMocks.VerifyCommitted(TransactionMode.ReadOnly);
            }

            var foreignBranch = await this.service.GetBranchByIdAsync(ProjectId, OtherBranchId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreignBranch.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(foreignBranch.FirstError.Code, Is.EqualTo("branch.notFound"));
                this.serviceMocks.Scope.Verify(scope => scope.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            }

            Assert.That((await this.service.GetBranchByIdAsync(ProjectId, Guid.NewGuid(), CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.NotFound));

            Assert.That(() => this.service.GetBranchByIdAsync(OtherProjectId, BranchId, CancellationToken.None), Throws.TypeOf<InvalidOperationException>());

            this.logger.VerifyLogged(LogLevel.Error, "while the request is scoped to project", Times.Once());

            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(UnknownProjectId);

            var unknownProject = await this.service.GetBranchByIdAsync(UnknownProjectId, BranchId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unknownProject.FirstError.Code, Is.EqualTo("project.notFound"));
                this.branchRepository.Verify(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Test]
        public async Task VerifyGetBranchesAsync()
        {
            var branches = await this.service.GetBranchesAsync(ProjectId, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(branches.IsError, Is.False);

                this.branchRepository.Verify(repository => repository.ReadByFilterAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<PrimitiveSearchFilter>(filter => filter.Property == "owningProject" && filter.Value[0] == ProjectId), It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()), Times.Once);
            }

            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(UnknownProjectId);

            var unknownProject = await this.service.GetBranchesAsync(UnknownProjectId, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unknownProject.FirstError.Code, Is.EqualTo("project.notFound"));

                this.branchRepository.Verify(repository => repository.ReadByFilterAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<SearchFilter>(), It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Test]
        public async Task VerifyGetBranchOrDefaultAsync()
        {
            this.branch.Head = null;

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.service.GetBranchOrDefaultAsync(ProjectId, null, CancellationToken.None)).Value, Is.SameAs(this.branch));
                Assert.That((await this.service.GetBranchOrDefaultAsync(ProjectId, null, CancellationToken.None)).Value.Head, Is.Null);
                Assert.That((await this.service.GetBranchOrDefaultAsync(ProjectId, FeatureBranchId, CancellationToken.None)).Value.Head, Is.EqualTo(TheirCommitId));
                Assert.That((await this.service.GetBranchOrDefaultAsync(ProjectId, Guid.NewGuid(), CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That((await this.service.GetBranchOrDefaultAsync(ProjectId, OtherBranchId, CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.Validation));
            }
        }

        [Test]
        public async Task VerifyCreateBranchAsync()
        {
            Assert.That(() => this.service.CreateBranchAsync(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            var unnamed = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Head = HeadCommitId }, CancellationToken.None);

            Assert.That(unnamed.FirstError.Code, Is.EqualTo("branch.name.missing"));

            var noHead = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "feature" }, CancellationToken.None);

            Assert.That(noHead.FirstError.Code, Is.EqualTo("branch.head.missing"));

            var foreignHead = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "feature", Head = ForeignCommitId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreignHead.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(foreignHead.FirstError.Code, Is.EqualTo("commit.invalid"));
            }

            var missingHead = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "feature", Head = Guid.NewGuid() }, CancellationToken.None);

            Assert.That(missingHead.FirstError.Type, Is.EqualTo(ErrorType.NotFound));

            var created = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "feature", Head = HeadCommitId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.Value.Id, Is.Not.EqualTo(Guid.Empty));
                Assert.That(created.Value.Head, Is.EqualTo(HeadCommitId));
                Assert.That(created.Value.OwningProject, Is.EqualTo(ProjectId));
                Assert.That(created.Value.Alias, Does.Contain("feature"));
                this.headRepository.Verify(repository => repository.StageHeadAsync(It.IsAny<IDataStoreTransaction>(), created.Value.Id, null, It.IsAny<CancellationToken>()),
                    Times.Once);

                this.headRepository.Verify(repository => repository.AttachHeadAsync(It.IsAny<IDataStoreTransaction>(), created.Value.Id, It.IsAny<CancellationToken>()),
                    Times.Once);

                this.headRepository.Verify(repository => repository.LoadHeadAsync(It.IsAny<IDataStoreTransaction>(), created.Value.Id, ProjectId, HeadCommitId,
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.PutAsync(It.IsAny<IDataStoreTransaction>(), created.Value.Id, ProjectId,
                    It.Is<IReadOnlyList<HeadElement>>(elements => elements.Select(element => element.IdentityId).SequenceEqual(new[] { ElementXId, ElementYId })),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.logger.VerifyLogged(LogLevel.Information, $"Built the head graph of branch {created.Value.Id}", Times.Once());
            }

            this.branchRepository.Setup(repository => repository.ReadByFilterAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<SearchFilter>(), It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<Branch> { Records = [this.branch] });

            var homonym = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "main", Head = HeadCommitId }, CancellationToken.None);

            Assert.That(homonym.FirstError.Type, Is.EqualTo(ErrorType.Conflict));

            this.branchRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Branch>(), It.IsAny<CancellationToken>()), Times.Once);

            this.branchRepository.Setup(repository => repository.ReadByFilterAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<SearchFilter>(), It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<Branch>());

            this.branchesAtOrAfter[HeadCommitId] = [BranchId];
            this.commitGraphRepository.Invocations.Clear();

            var copied = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "copy", Head = HeadCommitId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(copied.IsError, Is.False, () => copied.FirstError.Description);
                this.headRepository.Verify(repository => repository.StageHeadAsync(It.IsAny<IDataStoreTransaction>(), copied.Value.Id, BranchId, It.IsAny<CancellationToken>()),
                    Times.Once);

                this.headRepository.Verify(repository => repository.AttachHeadAsync(It.IsAny<IDataStoreTransaction>(), copied.Value.Id, It.IsAny<CancellationToken>()),
                    Times.Once);

                this.headRepository.Verify(repository => repository.RewindStagedHeadAsync(It.IsAny<IDataStoreTransaction>(), copied.Value.Id, It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyList<HeadElement>>(), It.IsAny<CancellationToken>()), Times.Never);

                this.headRepository.Verify(repository => repository.LoadHeadAsync(It.IsAny<IDataStoreTransaction>(), copied.Value.Id, It.IsAny<Guid>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()), Times.Never);

                this.commitGraphRepository.Verify(repository => repository.ReadVersionedDataAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()), Times.Never);
            }

            this.branchesAtOrAfter[BaseCommitId] = [BranchId];
            this.changedSince[(BaseCommitId, HeadCommitId)] = [ElementXId, ElementZId];
            this.commitGraphRepository.Invocations.Clear();

            var atAnAncestor = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "at an ancestor", Head = BaseCommitId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(atAnAncestor.IsError, Is.False, () => atAnAncestor.FirstError.Description);

                this.headRepository.Verify(repository => repository.StageHeadAsync(It.IsAny<IDataStoreTransaction>(), atAnAncestor.Value.Id, BranchId,
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.RewindStagedHeadAsync(It.IsAny<IDataStoreTransaction>(), atAnAncestor.Value.Id, ProjectId,
                    It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(new[] { ElementXId, ElementZId })),
                    It.Is<IReadOnlyList<HeadElement>>(restored => restored.Count == 1 && restored[0].IdentityId == ElementXId
                                                                  && restored[0].VersionId == this.states[BaseCommitId][0].Id),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.AttachHeadAsync(It.IsAny<IDataStoreTransaction>(), atAnAncestor.Value.Id, It.IsAny<CancellationToken>()),
                    Times.Once);

                this.commitGraphRepository.Verify(repository => repository.ReadVersionedDataAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()), Times.Never);

                this.headRepository.Verify(repository => repository.LoadHeadAsync(It.IsAny<IDataStoreTransaction>(), atAnAncestor.Value.Id, It.IsAny<Guid>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()), Times.Never);
            }

            this.changedSince.Remove((BaseCommitId, HeadCommitId));

            var offTheLine = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "off the line", Head = BaseCommitId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(offTheLine.IsError, Is.False, () => offTheLine.FirstError.Description);
                this.headRepository.Verify(repository => repository.ResetStagedHeadAsync(It.IsAny<IDataStoreTransaction>(), offTheLine.Value.Id, It.IsAny<CancellationToken>()),
                    Times.Once);

                this.headRepository.Verify(repository => repository.LoadHeadAsync(It.IsAny<IDataStoreTransaction>(), offTheLine.Value.Id, ProjectId, BaseCommitId,
                    It.IsAny<CancellationToken>()), Times.Once);
            }

            this.headRepository.Setup(repository => repository.StageHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), BranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid?)null);

            var besideAGoneSource = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "beside a gone source", Head = HeadCommitId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(besideAGoneSource.IsError, Is.False, () => besideAGoneSource.FirstError.Description);

                this.headRepository.Verify(repository => repository.LoadHeadAsync(It.IsAny<IDataStoreTransaction>(), besideAGoneSource.Value.Id, ProjectId, HeadCommitId,
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.RewindStagedHeadAsync(It.IsAny<IDataStoreTransaction>(), besideAGoneSource.Value.Id, It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyList<HeadElement>>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            this.SetUpHead();
            this.serviceMocks.Reset();

            this.headRepository.Setup(repository => repository.StageHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.stage"));

            var unstaged = await this.service.CreateBranchAsync(new Branch { OwningProject = ProjectId, Name = "unstaged", Head = HeadCommitId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unstaged.FirstError.Code, Is.EqualTo("head.stage"));
                this.serviceMocks.VerifyRolledBack();
            }

            this.SetUpHead();
            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(UnknownProjectId);

            var unknownProject = await this.service.CreateBranchAsync(new Branch { OwningProject = UnknownProjectId, Name = "feature", Head = HeadCommitId },
                CancellationToken.None);

            Assert.That(unknownProject.FirstError.Code, Is.EqualTo("project.notFound"));
        }

        [Test]
        public async Task VerifyDeleteBranchAsync()
        {
            var deletedOn = DateTime.UtcNow;

            this.branchRepository.Setup(repository => repository.MarkDeletedAsync(It.IsAny<IDataStoreTransaction>(), FeatureBranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Branch { Id = FeatureBranchId, OwningProject = ProjectId, Head = TheirCommitId, Deleted = deletedOn });

            var defaultBranch = await this.service.DeleteBranchAsync(ProjectId, BranchId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(defaultBranch.FirstError.Code, Is.EqualTo("branch.default"));
                this.serviceMocks.VerifyRolledBack();
            }

            var deleted = await this.service.DeleteBranchAsync(ProjectId, FeatureBranchId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Value.Id, Is.EqualTo(FeatureBranchId));
                Assert.That(deleted.Value.Deleted, Is.EqualTo(deletedOn));
                this.branchRepository.Verify(repository => repository.MarkDeletedAsync(It.IsAny<IDataStoreTransaction>(), FeatureBranchId, It.IsAny<CancellationToken>()), Times.Once);
                Assert.That(this.headRepository.Invocations, Is.Empty);
            }

            Assert.That((await this.service.DeleteBranchAsync(ProjectId, OtherBranchId, CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That((await this.service.DeleteBranchAsync(ProjectId, Guid.NewGuid(), CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.NotFound));
        }

        [Test]
        public async Task VerifySetDefaultBranchAsync()
        {
            this.serviceMocks.ProjectRepository.Setup(repository => repository.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Project>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Project updated, CancellationToken _) => updated);

            var foreign = await this.service.SetDefaultBranchAsync(ProjectId, OtherBranchId, CancellationToken.None);
            var unknown = await this.service.SetDefaultBranchAsync(ProjectId, Guid.NewGuid(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreign.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(unknown.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                this.serviceMocks.ProjectRepository.Verify(repository => repository.UpdateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Project>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            var updated = await this.service.SetDefaultBranchAsync(ProjectId, FeatureBranchId, CancellationToken.None);

            Assert.That(updated.Value.DefaultBranch, Is.EqualTo(FeatureBranchId));
        }

        [Test]
        public async Task VerifyGetDefaultBranchAsync()
        {
            Assert.That((await this.service.GetDefaultBranchAsync(ProjectId, CancellationToken.None)).Value, Is.SameAs(this.branch));

            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(UnknownProjectId);

            Assert.That((await this.service.GetDefaultBranchAsync(UnknownProjectId, CancellationToken.None)).FirstError.Code, Is.EqualTo("project.notFound"));
        }

        [Test]
        public async Task VerifyGetHeadCommitAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.service.GetHeadCommitAsync(ProjectId, null, CancellationToken.None)).Value.Id, Is.EqualTo(HeadCommitId));
                Assert.That((await this.service.GetHeadCommitAsync(ProjectId, FeatureBranchId, CancellationToken.None)).Value.Id, Is.EqualTo(TheirCommitId));
                Assert.That((await this.service.GetHeadCommitAsync(ProjectId, Guid.NewGuid(), CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That((await this.service.GetHeadCommitAsync(ProjectId, OtherBranchId, CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.Validation));
            }

            this.branch.Head = null;

            var headless = await this.service.GetHeadCommitAsync(ProjectId, null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(headless.FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That(headless.FirstError.Code, Is.EqualTo("branch.head.none"));
            }
        }

        [Test]
        public async Task VerifyGetCommitByIdAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.service.GetCommitByIdAsync(ProjectId, HeadCommitId, CancellationToken.None)).Value.Id, Is.EqualTo(HeadCommitId));
                Assert.That((await this.service.GetCommitByIdAsync(ProjectId, ForeignCommitId, CancellationToken.None)).FirstError.Code, Is.EqualTo("commit.notFound"));
                Assert.That((await this.service.GetCommitByIdAsync(ProjectId, Guid.NewGuid(), CancellationToken.None)).FirstError.Type, Is.EqualTo(ErrorType.NotFound));
            }
        }

        [Test]
        public async Task VerifyGetDataVersionsByIdsAsync()
        {
            IReadOnlyList<DataVersion> versions = [Version(ElementXId)];
            Guid[] versionIds = [versions[0].Id, Guid.NewGuid()];

            this.dataVersionRepository.Setup(repository => repository.ReadByIdsAsync(It.IsAny<IDataStoreTransaction>(), ProjectId, versionIds, It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From(versions));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.service.GetDataVersionsByIdsAsync(ProjectId, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.service.GetDataVersionsByIdsAsync(OtherProjectId, versionIds, CancellationToken.None), Throws.TypeOf<InvalidOperationException>());
                Assert.That((await this.service.GetDataVersionsByIdsAsync(ProjectId, versionIds, CancellationToken.None)).Value, Is.SameAs(versions));
            }

            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(UnknownProjectId);

            Assert.That((await this.service.GetDataVersionsByIdsAsync(UnknownProjectId, versionIds, CancellationToken.None)).FirstError.Code, Is.EqualTo("project.notFound"));
        }

        [Test]
        public async Task VerifyCreateCommitAsync()
        {
            Assert.That(() => this.service.CreateCommitAsync(null, BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None),
                Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = OtherProjectId }, CancellationToken.None),
                Throws.TypeOf<InvalidOperationException>());
            Assert.That((await this.service.CreateCommitAsync([], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None)).FirstError.Code,
                Is.EqualTo("change.missing"));

            Assert.That((await this.service.CreateCommitAsync([new DataVersion { Payload = new PartUsage() }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None)).FirstError.Code, Is.EqualTo("change.payload.id.missing"));

            this.serviceMocks.Reset();

            var newElement = new PartUsage { Id = Guid.NewGuid(), DeclaredName = "new part" };
            var updatedElement = new PartUsage { Id = ElementXId, DeclaredName = "renamed part" };
            var clientCommitId = Guid.NewGuid();
            var clientVersionId = Guid.NewGuid();

            List<DataVersion> change =
            [
                new() { Id = clientVersionId, Payload = newElement },
                new() { Identity = new DataIdentity { Id = ElementXId }, Payload = updatedElement }
            ];

            var commit = await this.service.CreateCommitAsync(change, null, new Commit { Id = clientCommitId, OwningProject = ProjectId, Description = "the change" },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(commit.Value.Id, Is.Not.EqualTo(clientCommitId));
                Assert.That(commit.Value.Change, Has.Count.EqualTo(2));
                Assert.That(commit.Value.Change, Does.Not.Contain(clientVersionId));
                Assert.That(commit.Value.PreviousCommits, Is.EqualTo([HeadCommitId]));
                Assert.That(commit.Value.Created, Is.GreaterThan(this.commits[HeadCommitId].Created));
                Assert.That(commit.Value.Created.Ticks % 10, Is.Zero);
                Assert.That(commit.Value.Description, Is.EqualTo("the change"));
                Assert.That(this.branch.Head, Is.EqualTo(commit.Value.Id));
                this.serviceMocks.VerifyCommitted(TransactionMode.ReadWrite);
            }

            this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Identity.Id == newElement.Id
                                                                                  && version.Payload == newElement && version.Commit == commit.Value.Id)),
                It.IsAny<CancellationToken>()),
                Times.Once);

            this.changeValidator.Verify(validator => validator.ValidateAsync(
                It.Is<IChangeContext>(context => context.Change.Count == 2 && context.Change.Any(version => version.Payload == updatedElement)), It.IsAny<CancellationToken>()),
                Times.Once);

            this.logger.VerifyLogged(LogLevel.Information, $"Created commit {commit.Value.Id} in project {ProjectId}, recording 2 versions for 2 requested", Times.Once());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.calls.Where(CommitOperations.Contains).Distinct(), Is.EqualTo(CommitOperations));
                Assert.That(this.calls, Does.Not.Contain(nameof(IHeadRepository.CleanUpCascadeAsync)));

                Assert.That(this.calls[^3..], Is.EqualTo([nameof(IDataVersionRepository.CreateChangeAsync), nameof(IHeadRepository.SetVersionsAsync),
                    nameof(ICommitGraphRepository.MoveHeadAsync)]));

                this.headRepository.Verify(repository => repository.SetVersionsAsync(It.IsAny<IDataStoreTransaction>(), BranchId,
                    It.Is<IReadOnlyDictionary<Guid, Guid>>(versions => versions.Keys.Order().SequenceEqual(new[] { ElementXId, newElement.Id }.Order())
                                                                       && versions.Values.Order().SequenceEqual(commit.Value.Change.Order())),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.CreateHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()), Times.Never);

                this.commitGraphRepository.Verify(repository => repository.ReadLastLiveVersionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);

                this.commitGraphRepository.Verify(repository => repository.ReadVersionedDataAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()), Times.Never);

                Assert.That(this.headStateReads, Has.Count.EqualTo(1));
                Assert.That(this.headStateReads[0], Is.SupersetOf([ElementXId, newElement.Id]));
            }

            this.branch.Head = HeadCommitId;

            this.headRepository.Setup(repository => repository.BeginChangeAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("branch.notFound"));

            var unlocked = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            this.SetUpHead();

            this.headRepository.Setup(repository => repository.PutAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId, It.IsAny<IReadOnlyList<HeadElement>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.put"));

            var unput = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            this.SetUpHead();

            this.headRepository.Setup(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ElementYId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.delete"));

            var undeleted = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = ElementYId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            this.SetUpHead();

            this.headRepository.Setup(repository => repository.ReadChangesAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.changes"));

            var uncaptured = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            this.SetUpHead();

            this.headRepository.Setup(repository => repository.SetVersionsAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<IReadOnlyDictionary<Guid, Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.versions"));

            var unpointed = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            this.SetUpHead();

            this.commitGraphRepository.Setup(repository => repository.ReadHeadVersionsByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("state.read"));

            this.serviceMocks.Reset();
            this.headRepository.Invocations.Clear();

            var unread = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unread.FirstError.Code, Is.EqualTo("state.read"));
                this.serviceMocks.VerifyRolledBack();

                this.headRepository.Verify(repository => repository.PutAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyList<HeadElement>>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            this.commitGraphRepository.Setup(repository => repository.ReadHeadVersionsByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid branchId, IReadOnlyCollection<Guid> identityIds, CancellationToken _) =>
                    this.HeadStateOf(branchId, identityIds));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unlocked.FirstError.Code, Is.EqualTo("branch.notFound"));
                Assert.That(unput.FirstError.Code, Is.EqualTo("head.put"));
                Assert.That(undeleted.FirstError.Code, Is.EqualTo("head.delete"));
                Assert.That(uncaptured.FirstError.Code, Is.EqualTo("head.changes"));
                Assert.That(unpointed.FirstError.Code, Is.EqualTo("head.versions"));
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
                this.commitGraphRepository.Verify(repository => repository.MoveHeadAsync(It.IsAny<IDataStoreTransaction>(), BranchId, HeadCommitId, It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()), Times.Once);
            }

            this.branch.Head = HeadCommitId;
            this.serviceMocks.Reset();
            this.commitRepository.Invocations.Clear();

            this.changeValidator.Setup(validator => validator.ValidateAsync(It.IsAny<IChangeContext>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Validation("element.invalid"));

            var invalid = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invalid.FirstError.Code, Is.EqualTo("element.invalid"));
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
                this.serviceMocks.VerifyRolledBack();
            }

            this.logger.VerifyLogged(LogLevel.Warning, "CreateCommitAsync failed with element.invalid", Times.Once());

            this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()), Times.Never);

            this.changeValidator.Setup(validator => validator.ValidateAsync(It.IsAny<IChangeContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success);
            this.serviceMocks.Reset();

            this.commitGraphRepository.Setup(repository => repository.MoveHeadAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<Guid?>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Conflict("branch.head.moved"));

            var concurrent = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(concurrent.FirstError.Code, Is.EqualTo("branch.head.moved"));
                this.serviceMocks.VerifyRolledBack();
            }

            this.commitGraphRepository.Setup(repository => repository.MoveHeadAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<Guid?>(), It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid _, Guid? expectedHeadId, Guid newHeadId, CancellationToken _) => this.MoveHead(expectedHeadId, newHeadId));

            this.dataVersionRepository.Setup(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                It.IsAny<IReadOnlyList<DataVersion>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Validation("dataVersion.identity.project"));

            var unwritten = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = ElementZId }, Payload = new PartUsage { Id = ElementZId } }],
                BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unwritten.IsError, Is.True);
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
                this.serviceMocks.VerifyRolledBack();
            }

            this.dataVersionRepository.Setup(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                It.IsAny<IReadOnlyList<DataVersion>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            var unknownDeletion = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = ElementZId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            Assert.That(unknownDeletion.FirstError.Code, Is.EqualTo("change.identity.unknown"));

            this.commitGraphRepository.Setup(repository => repository.ReadLastLiveVersionsAsync(It.IsAny<IDataStoreTransaction>(), HeadCommitId,
                    It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(new[] { ElementZId })), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>([Version(ElementZId)]));

            this.headRepository.Setup(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ElementZId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            this.dataVersionRepository.Invocations.Clear();

            var heldEarlier = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = ElementZId } }, Version(ElementYId)], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(heldEarlier.Value.Change, Has.Count.EqualTo(1));

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(written => written.Count == 1 && written[0].Identity.Id == ElementYId), It.IsAny<CancellationToken>()), Times.Once);

            }

            this.SetUpHead();
            this.branch.Head = HeadCommitId;

            var duplicate = await this.service.CreateCommitAsync([new DataVersion { Payload = updatedElement },
                new DataVersion { Identity = new DataIdentity { Id = ElementXId } }],
                BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            Assert.That(duplicate.FirstError.Code, Is.EqualTo("change.identity.duplicate"));

            var mismatch = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = ElementYId }, Payload = updatedElement }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            Assert.That(mismatch.FirstError.Code, Is.EqualTo("change.identity.mismatch"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.service.CreateCommitAsync([Version(ElementZId)], OtherBranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None))
                    .FirstError.Code, Is.EqualTo("branch.invalid"));
                Assert.That((await this.service.CreateCommitAsync([Version(ElementZId)], Guid.NewGuid(), new Commit { OwningProject = ProjectId }, CancellationToken.None))
                    .FirstError.Type, Is.EqualTo(ErrorType.NotFound));
                Assert.That((await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId, PreviousCommits = [ForeignCommitId] },
                    CancellationToken.None)).FirstError.Code, Is.EqualTo("commit.invalid"));
            }

            this.serviceMocks.ProjectScope.Setup(scope => scope.ProjectId).Returns(UnknownProjectId);

            Assert.That((await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = UnknownProjectId }, CancellationToken.None))
                .FirstError.Code, Is.EqualTo("project.notFound"));
        }

        [Test]
        public async Task CreateCommitAsync_WhenTheActorMayNotCommit_IsForbiddenBeforeAnyWrite()
        {
            this.serviceMocks.PermissionService.Setup(service => service.AuthorizeAsync(ProjectId, ProjectOperation.Commit, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Forbidden("project.readOnly"));

            var denied = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(denied.FirstError.Type, Is.EqualTo(ErrorType.Forbidden));
                this.serviceMocks.VerifyRolledBack();
                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()),
                    Times.Never);
                this.headRepository.Verify(repository => repository.BeginChangeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
                    Times.Never);
            }
        }

        [Test]
        public async Task CreateCommitAsync_OnTheBranchOfAProjectWithoutCommit_CommitsWithoutPreviousCommit()
        {
            this.branch.Head = null;

            var unknownDeletion = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = ElementXId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unknownDeletion.FirstError.Code, Is.EqualTo("change.identity.unknown"));
                Assert.That(this.branch.Head, Is.Null);
            }

            var first = await this.service.CreateCommitAsync([Version(ElementZId)], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first.Value.PreviousCommits, Is.Empty);
                Assert.That(first.Value.Change, Has.Count.EqualTo(1));
                Assert.That(this.branch.Head, Is.EqualTo(first.Value.Id));

                this.commitGraphRepository.Verify(repository => repository.MoveHeadAsync(It.IsAny<IDataStoreTransaction>(), BranchId, null, first.Value.Id,
                    It.IsAny<CancellationToken>()), Times.Once);

                this.commitGraphRepository.Verify(repository => repository.ReadLastLiveVersionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
            }
        }

        [Test]
        public async Task CreateCommitAsync_DeletingData_CommitsWhatTheHeadCascades()
        {
            var relationship = new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = RelationshipId }, Payload = new Dependency { Id = RelationshipId } };
            var usage = new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = UsageId }, Payload = new ProjectUsage { Id = UsageId } };
            var strippedX = new PartUsage { Id = ElementXId, DeclaredName = "without its references to deleted data" };
            this.states[HeadCommitId] = [.. this.states[BaseCommitId], relationship, usage];
            this.cascades[ElementYId] = [new HeadChange(RelationshipId, true), new HeadChange(ElementXId, false)];

            this.referenceCatalog.Setup(catalog => catalog.WithoutReferencesTo(It.Is<IData>(data => data.Id == ElementXId),
                    It.Is<ISet<Guid>>(deletedIds => deletedIds.Contains(ElementYId) && deletedIds.Contains(RelationshipId))))
                .Returns(strippedX);

            this.headRepository.Setup(repository => repository.CleanUpCascadeAsync(It.IsAny<IDataStoreTransaction>(), BranchId,
                    It.Is<IReadOnlyCollection<Guid>>(requestedIds => requestedIds.SequenceEqual(new[] { ElementYId })),
                    It.Is<CascadeCleanupKinds>(kinds => kinds.Connectors.Contains(ClassKind.Connector) && kinds.Associations.Contains(ClassKind.Association)
                                                        && kinds.Specializations.Contains(ClassKind.Specialization) && kinds.Specializations.Contains(ClassKind.Conjugation)),
                    It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.CleanUpCascadeAsync)))
                .ReturnsAsync(new CascadeCleanup(0, 1, 0));

            var deletion = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = ElementYId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deletion.Value.Change, Has.Count.EqualTo(3));
                Assert.That(this.calls.IndexOf(nameof(IHeadRepository.CleanUpCascadeAsync)), Is.GreaterThan(this.calls.IndexOf(nameof(IHeadRepository.DeleteAsync)))
                    .And.LessThan(this.calls.IndexOf(nameof(IHeadRepository.ReadChangesAsync))));

                this.logger.VerifyLogged(LogLevel.Debug, "1 relationships whose end lost what defined it", Times.Once());

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Count == 3
                                                                && change.Any(version => version.Identity.Id == ElementYId && version.Payload == null)
                                                                && change.Any(version => version.Identity.Id == RelationshipId && version.Payload == null)
                                                                && change.Any(version => version.Identity.Id == ElementXId && version.Payload == strippedX)),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.SetVersionsAsync(It.IsAny<IDataStoreTransaction>(), BranchId,
                    It.Is<IReadOnlyDictionary<Guid, Guid>>(versions => versions.Count == 1 && versions.ContainsKey(ElementXId)), It.IsAny<CancellationToken>()), Times.Once);

                this.logger.VerifyLogged(LogLevel.Information, "cascading 1 deletions and 1 updates", Times.Once());
            }

            this.branch.Head = HeadCommitId;
            this.dataVersionRepository.Invocations.Clear();

            var alreadyCascaded = await this.service.CreateCommitAsync(
                [new DataVersion { Identity = new DataIdentity { Id = ElementYId } }, new DataVersion { Identity = new DataIdentity { Id = RelationshipId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(alreadyCascaded.Value.Change, Has.Count.EqualTo(3));

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Count(version => version.Identity.Id == RelationshipId) == 1), It.IsAny<CancellationToken>()),
                    Times.Once);
            }

            this.branch.Head = HeadCommitId;

            var dependentUpdated = await this.service.CreateCommitAsync(
                [new DataVersion { Identity = new DataIdentity { Id = ElementYId } }, new DataVersion { Payload = new Dependency { Id = RelationshipId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(dependentUpdated.FirstError.Code, Is.EqualTo(DependentUpdatedError.Code));
                Assert.That(dependentUpdated.FirstError.Description, Does.Contain(RelationshipId.ToString()).And.Contain(ElementYId.ToString()));
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
            }

            var usageDeletion = await this.service.CreateCommitAsync([new DataVersion { Identity = new DataIdentity { Id = UsageId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            Assert.That(usageDeletion.Value.Change, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task CreateCommitAsync_DependingOnDataTheHeadLacks_RestoresIt()
        {
            var owner = new PartUsage { Id = ElementXId };
            var membership = new OwningMembership { Id = RelationshipId, OwningRelatedElement = ElementXId, OwnedRelatedElement = [ElementZId] };
            var lastLive = new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = RelationshipId }, Payload = membership };
            var created = new PartUsage { Id = ElementZId, OwningRelationship = RelationshipId };
            UnsettledDependency[] ownerMissing = [new UnsettledDependency(ElementZId, RelationshipId, UnsettledKind.Owner)];
            this.states[HeadCommitId] = [new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = ElementXId }, Payload = owner }, this.states[BaseCommitId][1]];

            this.headRepository.SetupSequence(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId,
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<UnsettledDependency>>(ownerMissing))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<UnsettledDependency>>(Array.Empty<UnsettledDependency>()));

            this.commitGraphRepository.Setup(repository => repository.ReadLastLiveVersionsAsync(It.IsAny<IDataStoreTransaction>(), HeadCommitId,
                    It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(new[] { RelationshipId })), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>([lastLive]));

            var restored = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(restored.Value.Change, Has.Count.EqualTo(3));
                Assert.That(owner.OwnedRelationship, Is.Empty);

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Payload == created)
                                                                && change.Any(version => version.Payload == membership && version.Id != lastLive.Id)
                                                                && change.Any(version => version.Payload != owner && version.Payload is PartUsage
                                                                                         && version.Payload.Id == ElementXId
                                                                                         && ((PartUsage)version.Payload).OwnedRelationship.SequenceEqual(
                                                                                             new[] { RelationshipId }))),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.PutAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId,
                    It.Is<IReadOnlyList<HeadElement>>(elements => elements.Count == 1 && elements[0].IdentityId == RelationshipId), It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId,
                    It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(new[] { RelationshipId })), It.IsAny<CancellationToken>()), Times.Once);
            }

            this.branch.Head = HeadCommitId;

            this.headRepository.Setup(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid _, Guid _, IReadOnlyCollection<Guid> writtenIds, CancellationToken _) =>
                    ErrorOrFactory.From<IReadOnlyList<UnsettledDependency>>([new UnsettledDependency(writtenIds.First(), Guid.NewGuid(), UnsettledKind.Owner)]));

            this.commitGraphRepository.Setup(repository => repository.ReadLastLiveVersionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid _, IReadOnlyCollection<Guid> identityIds, CancellationToken _) =>
                    ErrorOrFactory.From<IReadOnlyList<DataVersion>>([.. identityIds.Select(Version)]));

            Assert.That(() => this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("did not settle"));

            this.commitGraphRepository.Setup(repository => repository.ReadLastLiveVersionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>(Array.Empty<DataVersion>()));

            this.headRepository.Setup(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<UnsettledDependency>>(ownerMissing));

            var neverHeld = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(neverHeld.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(neverHeld.FirstError.Code, Is.EqualTo("change.dependency.missing"));
                Assert.That(neverHeld.FirstError.Description, Does.Contain(RelationshipId.ToString()));
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
            }

            this.headRepository.Setup(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<UnsettledDependency>>([new UnsettledDependency(ElementZId, RelationshipId, UnsettledKind.ForeignOwner)]));

            var foreignOwner = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(foreignOwner.FirstError.Code, Is.EqualTo(OwnershipError.ForeignCode));
                Assert.That(foreignOwner.FirstError.Description, Does.Contain(ElementZId.ToString()).And.Contain(RelationshipId.ToString()));
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
            }

            this.headRepository.Setup(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<UnsettledDependency>>([new UnsettledDependency(ElementZId, ElementYId, UnsettledKind.End)]));

            var deletedByTheChange = await this.service.CreateCommitAsync(
                [new DataVersion { Identity = new DataIdentity { Id = ElementYId } }, new DataVersion { Payload = new PartUsage { Id = ElementZId } }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            Assert.That(deletedByTheChange.FirstError.Code, Is.EqualTo(DependentUpdatedError.Code));

            this.headRepository.Setup(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ProjectId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.unsettled"));

            this.serviceMocks.Reset();

            var unreadable = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unreadable.FirstError.Code, Is.EqualTo("head.unsettled"));
                this.serviceMocks.VerifyRolledBack();
            }
        }

        [Test]
        public async Task CreateCommitAsync_MakingOwnershipCircular_IsRefused()
        {
            var created = new PartUsage { Id = ElementZId, OwningRelationship = RelationshipId };
            var renamed = new PartUsage { Id = ElementXId, DeclaredName = "renamed" };
            OwnershipCycle[] cycles = [new OwnershipCycle(ElementZId, [RelationshipId, ElementZId])];

            this.headRepository.Setup(repository => repository.ReadOwnershipCyclesAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<OwnershipCycle>>(cycles));

            var circular = await this.service.CreateCommitAsync([new DataVersion { Payload = created }, new DataVersion { Payload = renamed }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(circular.FirstError.Code, Is.EqualTo(OwnershipError.CycleCode));
                Assert.That(circular.FirstError.Description, Does.Contain(ElementZId.ToString()).And.Contain(RelationshipId.ToString()));
                Assert.That(this.calls, Does.Not.Contain(nameof(IChangeValidator.ValidateAsync)));
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));

                this.headRepository.Verify(repository => repository.ReadOwnershipCyclesAsync(It.IsAny<IDataStoreTransaction>(), BranchId,
                    It.Is<IReadOnlyCollection<Guid>>(identityIds => identityIds.SequenceEqual(new[] { ElementZId })), It.IsAny<CancellationToken>()), Times.Once);
            }

            this.headRepository.Invocations.Clear();

            var unmoved = await this.service.CreateCommitAsync([new DataVersion { Payload = renamed }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unmoved.IsError, Is.False, () => unmoved.FirstError.Description);

                this.headRepository.Verify(repository => repository.ReadOwnershipCyclesAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            this.headRepository.Setup(repository => repository.ReadOwnershipCyclesAsync(It.IsAny<IDataStoreTransaction>(), BranchId, It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("head.cycles"));

            this.branch.Head = HeadCommitId;

            var unreadable = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            Assert.That(unreadable.FirstError.Code, Is.EqualTo("head.cycles"));
        }

        [Test]
        public async Task CreateCommitAsync_WithEffects_CommitsWhatTheyEntail()
        {
            var created = new PartUsage { Id = Guid.NewGuid() };
            var entailed = new PartUsage { Id = Guid.NewGuid() };
            var deletionOfY = new DataVersion { Identity = new DataIdentity { Id = ElementYId } };

            this.SetUpEffects(EffectPhase.Deletion, versions => versions.Any(version => version.Payload == created), deletionOfY);
            this.SetUpEffects(EffectPhase.Write, versions => versions.Any(version => version.Payload == created), new DataVersion { Payload = entailed });

            var commit = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(commit.Value.Change, Has.Count.EqualTo(3));

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Identity.Id == ElementYId && version.Payload == null)),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.headRepository.Verify(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ElementYId, It.IsAny<CancellationToken>()),
                    Times.Once);

                this.changeExpander.Verify(expander => expander.ComputeEffectsAsync(It.IsAny<IChangeContext>(),
                    It.Is<IReadOnlyList<DataVersion>>(versions => versions.Count == 1 && versions[0].Identity.Id == ElementYId), EffectPhase.Deletion,
                    It.IsAny<CancellationToken>()), Times.Once);

                this.changeExpander.Verify(expander => expander.ComputeEffectsAsync(It.IsAny<IChangeContext>(),
                    It.Is<IReadOnlyList<DataVersion>>(versions => versions.Count == 2 && versions.Any(version => version.Identity.Id == ElementYId)), EffectPhase.Write,
                    It.IsAny<CancellationToken>()), Times.Once);

                this.changeExpander.Verify(expander => expander.ComputeEffectsAsync(It.IsAny<IChangeContext>(),
                    It.Is<IReadOnlyList<DataVersion>>(versions => versions.Count == 1 && versions[0].Payload == entailed), EffectPhase.Write,
                    It.IsAny<CancellationToken>()), Times.Once);

                this.changeValidator.Verify(validator => validator.ValidateAsync(It.Is<IChangeContext>(context => context.Change.Count == 3), It.IsAny<CancellationToken>()),
                    Times.Once);
            }

            this.branch.Head = HeadCommitId;

            var rewritten = new PartUsage { Id = entailed.Id, DeclaredName = "rewritten" };
            this.SetUpEffects(EffectPhase.Write, versions => versions.Any(version => version.Payload == created), new DataVersion { Payload = rewritten });

            var updatedByEffect = await this.service.CreateCommitAsync([new DataVersion { Payload = created }, new DataVersion { Payload = entailed }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None);

            Assert.That(updatedByEffect.IsError, Is.False, () => updatedByEffect.FirstError.Description);

            Assert.That(updatedByEffect.Value.Change, Has.Count.EqualTo(3));

            this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Payload == rewritten) && change.All(version => version.Payload != entailed)),
                It.IsAny<CancellationToken>()), Times.Once);

            this.branch.Head = HeadCommitId;
            this.SetUpEffects(EffectPhase.Write, _ => true, new DataVersion { Payload = rewritten });

            Assert.That(() => this.service.CreateCommitAsync([new DataVersion { Payload = created }, new DataVersion { Payload = entailed }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None), Throws.TypeOf<InvalidOperationException>().With.Message.Contains("did not settle"));

            this.branch.Head = HeadCommitId;
            this.SetUpEffects(EffectPhase.Write, _ => true, new DataVersion { Payload = new PartUsage { Id = ElementYId } });

            Assert.That(() => this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("updates data the change deletes"));

            this.branch.Head = HeadCommitId;
            this.SetUpEffects(EffectPhase.Write, _ => true);
            this.SetUpEffects(EffectPhase.Deletion, versions => versions.Any(version => version.Payload == created), new DataVersion { Identity = new DataIdentity { Id = entailed.Id } });

            Assert.That(() => this.service.CreateCommitAsync([new DataVersion { Payload = created }, new DataVersion { Payload = entailed }], BranchId,
                new Commit { OwningProject = ProjectId }, CancellationToken.None), Throws.TypeOf<InvalidOperationException>().With.Message.Contains("already versions"));

            this.serviceMocks.Reset();

            this.changeExpander.Setup(expander => expander.ComputeEffectsAsync(It.IsAny<IChangeContext>(), It.IsAny<IReadOnlyList<DataVersion>>(), It.IsAny<EffectPhase>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Validation("element.effect"));

            var failed = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(failed.FirstError.Code, Is.EqualTo("element.effect"));
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
                this.serviceMocks.VerifyRolledBack();
            }

            this.logger.VerifyLogged(LogLevel.Warning, "CreateCommitAsync failed with element.effect", Times.Once());
            this.logger.VerifyLogged(LogLevel.Information, "Created commit", Times.Exactly(2));

            this.SetUpEffects(EffectPhase.Request, _ => true);
            this.SetUpEffects(EffectPhase.Deletion, _ => true);
            this.SetUpEffects(EffectPhase.Write, _ => true, deletionOfY);

            Assert.That(() => this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("deletes data"));

            this.SetUpEffects(EffectPhase.Write, _ => true);
            this.SetUpEffects(EffectPhase.Deletion, versions => versions.Any(version => version.Payload == created), new DataVersion { Payload = entailed });

            Assert.That(() => this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("creates or updates data"));

            this.SetUpEffects(EffectPhase.Deletion, versions => versions.Any(version => version.Payload == created), deletionOfY, deletionOfY);

            var deletedOnce = await this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            Assert.That(deletedOnce.Value.Change, Has.Count.EqualTo(2));

            this.branch.Head = HeadCommitId;
            this.SetUpEffects(EffectPhase.Deletion, _ => true);
            this.SetUpEffects(EffectPhase.Request, _ => true, new DataVersion { Payload = entailed });

            var claimer = new PartUsage { Id = Guid.NewGuid() };
            var withRequestEffect = await this.service.CreateCommitAsync([new DataVersion { Payload = claimer }], BranchId, new Commit { OwningProject = ProjectId },
                CancellationToken.None);

            Assert.That(withRequestEffect.IsError, Is.False, () => withRequestEffect.FirstError.Description);

            Assert.That(withRequestEffect.Value.Change, Has.Count.EqualTo(2));

            this.changeExpander.Verify(expander => expander.ComputeEffectsAsync(It.Is<IChangeContext>(context => context.Change.Count == 1),
                It.Is<IReadOnlyList<DataVersion>>(versions => versions.Count == 1 && versions[0].Payload == claimer), EffectPhase.Request,
                It.IsAny<CancellationToken>()), Times.Once);

            this.changeExpander.Verify(expander => expander.ComputeEffectsAsync(It.IsAny<IChangeContext>(),
                It.Is<IReadOnlyList<DataVersion>>(versions => versions.Count == 2 && versions[0].Payload == claimer), EffectPhase.Write,
                It.IsAny<CancellationToken>()), Times.Once);

            this.branch.Head = HeadCommitId;
            this.SetUpEffects(EffectPhase.Request, _ => true, deletionOfY);

            Assert.That(() => this.service.CreateCommitAsync([new DataVersion { Payload = created }], BranchId, new Commit { OwningProject = ProjectId }, CancellationToken.None),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("Request phase deletes data"));
        }

        [Test]
        public async Task CreateCommitAsync_WithOtherPreviousCommits_SettlesWhatTheyDisagreeOn()
        {
            this.states[HeadCommitId] = [Version(ElementXId), this.states[BaseCommitId][1]];
            this.states[TheirCommitId] = [this.states[BaseCommitId][0], Version(ElementYId)];

            var merged = await this.service.CreateCommitAsync([new DataVersion { Payload = new PartUsage { Id = Guid.NewGuid(), DeclaredName = "new part" } }], BranchId,
                new Commit { OwningProject = ProjectId, PreviousCommits = [TheirCommitId] }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(merged.Value.PreviousCommits, Is.EqualTo([HeadCommitId, TheirCommitId]));
                Assert.That(merged.Value.Change, Has.Count.EqualTo(3));

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Identity.Id == ElementYId
                                                                                      && version.Payload == this.states[TheirCommitId][1].Payload)),
                    It.IsAny<CancellationToken>()),
                    Times.Once);
            }

            this.branch.Head = HeadCommitId;

            var ancestorParent = await this.service.CreateCommitAsync([new DataVersion { Payload = new PartUsage { Id = Guid.NewGuid(), DeclaredName = "other part" } }],
                BranchId,
                new Commit { OwningProject = ProjectId, PreviousCommits = [BaseCommitId] }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ancestorParent.Value.PreviousCommits, Is.EqualTo([HeadCommitId, BaseCommitId]));
                Assert.That(ancestorParent.Value.Change, Has.Count.EqualTo(2));
            }

            this.branch.Head = HeadCommitId;
            this.states[TheirCommitId] = [Version(ElementXId), this.states[BaseCommitId][1]];

            var unresolved = await this.service.CreateCommitAsync([new DataVersion { Payload = new PartUsage { Id = Guid.NewGuid() } }], BranchId,
                new Commit { OwningProject = ProjectId, PreviousCommits = [TheirCommitId] }, CancellationToken.None);

            Assert.That(unresolved.FirstError.Code, Is.EqualTo("commit.conflict.unresolved"));

            var resolved = await this.service.CreateCommitAsync([new DataVersion { Payload = new PartUsage { Id = ElementXId, DeclaredName = "resolved" } }], BranchId,
                new Commit { OwningProject = ProjectId, PreviousCommits = [TheirCommitId] }, CancellationToken.None);

            Assert.That(resolved.Value.Change, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task VerifyMergeIntoBranchAsync()
        {
            Assert.That(() => this.service.MergeIntoBranchAsync(BranchId, null, [], null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
            Assert.That((await this.service.MergeIntoBranchAsync(BranchId, [], [], null, CancellationToken.None)).FirstError.Code, Is.EqualTo("commitsToMerge.missing"));

            this.states[HeadCommitId] = [Version(ElementXId), this.states[BaseCommitId][1]];

            var oursOnly = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId], [], null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(oursOnly.Value.MergeCommit, Is.EqualTo(this.branch.Head));

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Identity.Id == ElementXId
                                                                                      && version.Payload == this.states[HeadCommitId][0].Payload)),
                    It.IsAny<CancellationToken>()),
                    Times.Once);

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Identity.Id == ElementYId)),
                    It.IsAny<CancellationToken>()), Times.Never);
            }

            this.branch.Head = HeadCommitId;
            this.states[TheirCommitId] = [this.states[BaseCommitId][0], Version(ElementYId), Version(ElementZId)];
            this.commitRepository.Invocations.Clear();

            var merged = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId], [], "the merge", CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(merged.Value.Conflict, Has.Count.EqualTo(0));

                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<Commit>(commit => commit.PreviousCommits.SequenceEqual(new[] { HeadCommitId, TheirCommitId }) && commit.Change.Count == 3
                                            && commit.Description == "the merge"), It.IsAny<CancellationToken>()), Times.Once);
            }

            this.branch.Head = HeadCommitId;
            this.states[TheirCommitId] = [Version(ElementXId), this.states[BaseCommitId][1]];
            this.commitRepository.Invocations.Clear();

            var conflicting = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId], [], null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(conflicting.Value.Conflict, Is.EqualTo([ElementXId]));
                Assert.That(conflicting.Value.MergeCommit, Is.Null);
                this.logger.VerifyLogged(LogLevel.Warning, "left 1 conflicts unresolved", Times.Once());
                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            var resolved = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId], [new PartUsage { Id = ElementXId, DeclaredName = "resolved" }], null,
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(resolved.Value.MergeCommit, Is.Not.Null);

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Identity.Id == ElementXId
                                                                                      && ((PartUsage)version.Payload).DeclaredName == "resolved")),
                    It.IsAny<CancellationToken>()),
                    Times.Once);
            }

            this.branch.Head = HeadCommitId;
            this.commitRepository.Invocations.Clear();

            var alreadyMerged = await this.service.MergeIntoBranchAsync(BranchId, [BaseCommitId], [], null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(alreadyMerged.Value.MergeCommit, Is.EqualTo(HeadCommitId));
                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.service.MergeIntoBranchAsync(BranchId, [ForeignCommitId], [], null, CancellationToken.None)).FirstError.Code,
                    Is.EqualTo("commit.invalid"));
                Assert.That((await this.service.MergeIntoBranchAsync(BranchId, [Guid.NewGuid()], [], null, CancellationToken.None)).FirstError.Type,
                    Is.EqualTo(ErrorType.NotFound));
                Assert.That((await this.service.MergeIntoBranchAsync(OtherBranchId, [TheirCommitId], [], null, CancellationToken.None)).FirstError.Code,
                    Is.EqualTo("branch.invalid"));
                Assert.That((await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId], [new PartUsage()], null, CancellationToken.None)).FirstError.Code,
                    Is.EqualTo("resolution.invalid"));
            }
        }

        [Test]
        public async Task MergeIntoBranchAsync_WithACommitAndItsAncestor_MergesTheNewest()
        {
            this.states[TheirCommitId] = [Version(ElementXId), this.states[BaseCommitId][1]];
            this.states[DescendantCommitId] = [Version(ElementXId), this.states[BaseCommitId][1]];

            var merged = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId, DescendantCommitId], [], null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(merged.Value.Conflict, Has.Count.EqualTo(0));

                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<Commit>(commit => commit.PreviousCommits.SequenceEqual(new[] { HeadCommitId, DescendantCommitId }) && commit.Change.Count == 1),
                    It.IsAny<CancellationToken>()), Times.Once);

                this.dataVersionRepository.Verify(repository => repository.CreateChangeAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<IReadOnlyList<DataVersion>>(change => change.Any(version => version.Identity.Id == ElementXId
                                                                                      && version.Payload == this.states[DescendantCommitId][0].Payload)),
                    It.IsAny<CancellationToken>()), Times.Once);
            }

            this.branch.Head = HeadCommitId;

            var created = await this.service.CreateCommitAsync([new DataVersion { Payload = new PartUsage { Id = Guid.NewGuid() } }], BranchId,
                new Commit { OwningProject = ProjectId, PreviousCommits = [TheirCommitId, DescendantCommitId] }, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.Value.PreviousCommits, Is.EqualTo([HeadCommitId, TheirCommitId, DescendantCommitId]));
                Assert.That(created.Value.Change, Has.Count.EqualTo(2));
            }
        }

        [Test]
        public async Task MergeIntoBranchAsync_WithSeveralCommits_MergesThemTogether()
        {
            this.states[TheirCommitId] = [this.states[BaseCommitId][0], Version(ElementYId)];
            this.states[SecondTheirCommitId] = [.. this.states[BaseCommitId], Version(ElementZId)];

            var merged = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId, SecondTheirCommitId], [], null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(merged.Value.Conflict, Has.Count.EqualTo(0));

                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(),
                    It.Is<Commit>(commit => commit.PreviousCommits.Count == 3 && commit.Change.Count == 2), It.IsAny<CancellationToken>()), Times.Once);
            }

            this.branch.Head = HeadCommitId;
            this.states[SecondTheirCommitId] = [this.states[BaseCommitId][0], Version(ElementYId)];

            var conflicting = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId, SecondTheirCommitId], [], null, CancellationToken.None);

            Assert.That(conflicting.Value.Conflict, Is.EqualTo([ElementYId]));
        }

        [Test]
        public async Task MergeIntoBranchAsync_DeletionAgainstDependentData_ReportsAConflict()
        {
            var baseRelationship = new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = RelationshipId }, Payload = new Dependency { Id = RelationshipId } };
            var editedRelationship = new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = RelationshipId }, Payload = new Dependency { Id = RelationshipId } };
            this.states[BaseCommitId] = [.. this.states[BaseCommitId], baseRelationship];
            this.states[HeadCommitId] = [.. this.states[BaseCommitId]];
            this.states[TheirCommitId] = [this.states[BaseCommitId][1], baseRelationship];
            this.states[SecondTheirCommitId] = [this.states[BaseCommitId][0], this.states[BaseCommitId][1], editedRelationship];
            this.cascades[ElementXId] = [new HeadChange(RelationshipId, true)];

            var conflicting = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId, SecondTheirCommitId], [], null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(conflicting.Value.Conflict, Is.EquivalentTo([RelationshipId, ElementXId]));
                Assert.That(conflicting.Value.MergeCommit, Is.Null);
                Assert.That(this.branch.Head, Is.EqualTo(HeadCommitId));
                this.serviceMocks.VerifyRolledBack();
                this.logger.VerifyLogged(LogLevel.Warning, "MergeIntoBranchAsync failed with change.dependent.updated", Times.Once());
                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            this.headRepository.Invocations.Clear();

            var restored = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId, SecondTheirCommitId], [new PartUsage { Id = ElementXId }], null,
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(restored.Value.MergeCommit, Is.Not.Null);
                this.headRepository.Verify(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), BranchId, ElementXId, It.IsAny<CancellationToken>()),
                    Times.Never);
            }
        }

        [Test]
        public async Task MergeIntoBranchAsync_BringingNoChange_AnswersTheHead()
        {
            this.states[HeadCommitId] = [this.states[BaseCommitId][1]];
            this.states[TheirCommitId] = [this.states[BaseCommitId][1]];

            var merged = await this.service.MergeIntoBranchAsync(BranchId, [TheirCommitId], [], null, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(merged.Value.MergeCommit, Is.EqualTo(HeadCommitId));
                Assert.That(merged.Value.Conflict, Has.Count.EqualTo(0));
                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()), Times.Never);
            }
        }

        [Test]
        public async Task VerifyDiffCommitsAsync()
        {
            var page = new PagedResult<DataDifference> { Records = [new DataDifference { CompareData = Guid.NewGuid() }] };

            this.commitGraphRepository.Setup(repository => repository.ReadDifferencesAsync(It.IsAny<IDataStoreTransaction>(), HeadCommitId, TheirCommitId, It.IsAny<IReadOnlyList<ChangeType>>(),
                It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>())).ReturnsAsync(page);

            var differences = await this.service.DiffCommitsAsync(HeadCommitId, TheirCommitId, [ChangeType.CREATED, ChangeType.CREATED], new QueryParameters(),
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(differences.Value, Is.SameAs(page));

                this.commitGraphRepository.Verify(repository => repository.ReadDifferencesAsync(It.IsAny<IDataStoreTransaction>(), HeadCommitId, TheirCommitId,
                    It.Is<IReadOnlyList<ChangeType>>(changeTypes => changeTypes.Count == 1 && changeTypes[0] == ChangeType.CREATED), It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()), Times.Once);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.service.DiffCommitsAsync(BaseCommitId, ForeignCommitId, [], new QueryParameters(), CancellationToken.None)).FirstError.Type,
                    Is.EqualTo(ErrorType.Validation));
                Assert.That((await this.service.DiffCommitsAsync(Guid.NewGuid(), BaseCommitId, [], new QueryParameters(), CancellationToken.None)).FirstError.Type,
                    Is.EqualTo(ErrorType.NotFound));
            }

            this.commitGraphRepository.Verify(repository => repository.ReadDifferencesAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<IReadOnlyList<ChangeType>>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task VerifyGetCommitChangeAsync()
        {
            var page = new PagedResult<DataVersion> { Records = [Version(ElementXId)] };

            this.commitGraphRepository.Setup(repository => repository.ReadChangeAsync(It.IsAny<IDataStoreTransaction>(), TheirCommitId, It.IsAny<IReadOnlyList<ChangeType>>(),
                It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>())).ReturnsAsync(page);

            var change = await this.service.GetCommitChangeAsync(ProjectId, TheirCommitId, null, new QueryParameters(), CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(change.Value, Is.SameAs(page));

                this.commitGraphRepository.Verify(repository => repository.ReadChangeAsync(It.IsAny<IDataStoreTransaction>(), TheirCommitId,
                    It.Is<IReadOnlyList<ChangeType>>(changeTypes => changeTypes.Count == 0), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()), Times.Once);
            }

            Assert.That((await this.service.GetCommitChangeAsync(ProjectId, ForeignCommitId, [], new QueryParameters(), CancellationToken.None)).FirstError.Type,
                Is.EqualTo(ErrorType.Validation));

            this.commitGraphRepository.Verify(repository => repository.ReadChangeAsync(It.IsAny<IDataStoreTransaction>(), ForeignCommitId, It.IsAny<IReadOnlyList<ChangeType>>(),
                It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task VerifyGetCommitChangeByIdAsync()
        {
            var change = new DataVersion { Id = Guid.NewGuid(), Commit = TheirCommitId };
            var otherChange = new DataVersion { Id = Guid.NewGuid(), Commit = HeadCommitId };

            this.dataVersionRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), change.Id, It.IsAny<CancellationToken>())).ReturnsAsync(change);
            this.dataVersionRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), otherChange.Id, It.IsAny<CancellationToken>())).ReturnsAsync(otherChange);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.service.GetCommitChangeByIdAsync(ProjectId, TheirCommitId, change.Id, CancellationToken.None)).Value, Is.SameAs(change));
                Assert.That((await this.service.GetCommitChangeByIdAsync(ProjectId, TheirCommitId, otherChange.Id, CancellationToken.None)).FirstError.Code,
                    Is.EqualTo("dataVersion.notFound"));
            }
        }

        private static DataVersion Version(Guid identityId)
        {
            return new DataVersion { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = identityId }, Payload = new PartUsage { Id = identityId } };
        }

        private void Called(string operation)
        {
            if (operation == nameof(IHeadRepository.BeginChangeAsync))
            {
                this.captured.Clear();
                this.goneFromHead.Clear();
                this.headStateReads.Clear();
            }

            this.calls.Add(operation);
        }

        private ErrorOr<IReadOnlyList<DataVersion>> StateOf(Guid commitId, IReadOnlyCollection<Guid> identityIds)
        {
            return ErrorOrFactory.From<IReadOnlyList<DataVersion>>([.. this.states[commitId].Where(version => identityIds.Contains(version.Identity.Id))]);
        }

        private bool DeleteFromHead(Guid identityId)
        {
            if (!this.goneFromHead.Add(identityId))
            {
                return false;
            }

            HeadChange[] cascade = [new HeadChange(identityId, true), .. this.cascades.GetValueOrDefault(identityId, [])];
            this.captured.AddRange(cascade);
            this.goneFromHead.UnionWith(cascade.Where(change => change.IsDeleted).Select(change => change.IdentityId));

            return true;
        }

        private Guid? HeadOf(Guid branchId) => branchId == BranchId ? this.branch.Head : TheirCommitId;

        private List<DataVersion> HeadState(Guid branchId) => this.HeadOf(branchId) is { } headId ? this.states[headId] : [];

        private ErrorOr<IReadOnlyList<DataVersion>> HeadStateOf(Guid branchId, IReadOnlyCollection<Guid> identityIds)
        {
            return ErrorOrFactory.From<IReadOnlyList<DataVersion>>([.. this.HeadState(branchId).Where(version => identityIds.Contains(version.Identity.Id))]);
        }

        private ErrorOr<Branch> MoveHead(Guid? expectedHeadId, Guid newHeadId)
        {
            if (this.branch.Head != expectedHeadId)
            {
                return Error.Conflict("branch.head.moved");
            }

            this.branch.Head = newHeadId;

            return this.branch;
        }

        private void SetUpEffects(EffectPhase phase, Func<IReadOnlyList<DataVersion>, bool> applies, params DataVersion[] effects)
        {
            this.changeExpander.Setup(expander => expander.ComputeEffectsAsync(It.IsAny<IChangeContext>(), It.Is<IReadOnlyList<DataVersion>>(versions => applies(versions)),
                    phase, It.IsAny<CancellationToken>()))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<DataVersion>>(effects));
        }

        private void SetUpHead()
        {
            this.headRepository.Setup(repository => repository.BeginChangeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.BeginChangeAsync)))
                .ReturnsAsync((IDataStoreTransaction _, Guid branchId, CancellationToken _) => this.HeadOf(branchId));

            this.headRepository.Setup(repository => repository.StageHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataStoreTransaction _, Guid _, Guid? fromBranchId, CancellationToken _) =>
                    fromBranchId is { } sourceId ? this.HeadOf(sourceId) : (Guid?)null);

            this.headRepository.Setup(repository => repository.RewindStagedHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), ProjectId,
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyList<HeadElement>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.headRepository.Setup(repository => repository.AttachHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.headRepository.Setup(repository => repository.PutAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), ProjectId, It.IsAny<IReadOnlyList<HeadElement>>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.PutAsync)))
                .ReturnsAsync(Result.Success);

            this.headRepository.Setup(repository => repository.DeleteAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.DeleteAsync)))
                .ReturnsAsync((IDataStoreTransaction _, Guid _, Guid identityId, CancellationToken _) => this.DeleteFromHead(identityId));

            this.headRepository.Setup(repository => repository.ReadUnsettledAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.ReadUnsettledAsync)))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<UnsettledDependency>>(Array.Empty<UnsettledDependency>()));

            this.headRepository.Setup(repository => repository.ReadOwnershipCyclesAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(),
                    It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.ReadOwnershipCyclesAsync)))
                .ReturnsAsync(ErrorOrFactory.From<IReadOnlyList<OwnershipCycle>>(Array.Empty<OwnershipCycle>()));

            this.headRepository.Setup(repository => repository.ReadChangesAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.ReadChangesAsync)))
                .ReturnsAsync(() => ErrorOrFactory.From<IReadOnlyList<HeadChange>>([.. this.captured]));

            this.headRepository.Setup(repository => repository.CleanUpCascadeAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<Guid>>(),
                    It.IsAny<CascadeCleanupKinds>(), It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.CleanUpCascadeAsync)))
                .ReturnsAsync(new CascadeCleanup(0, 0, 0));

            this.headRepository.Setup(repository => repository.SetVersionsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyDictionary<Guid, Guid>>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => this.Called(nameof(IHeadRepository.SetVersionsAsync)))
                .ReturnsAsync(Result.Success);

            this.headRepository.Setup(repository => repository.CreateHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<Guid?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.headRepository.Setup(repository => repository.LoadHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), ProjectId, It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(2L);

            this.headRepository.Setup(repository => repository.ResetStagedHeadAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);
        }

        [Test]
        public async Task VerifyProvisionStandardLibraryReleaseAsync()
        {
            const string release = "2026-10";

            var library = new StandardLibraryCatalog().GetProject(StandardLibraryNames.KernelLibraries);
            var releaseCommitId = library.QueryCommitId(release);
            List<DataVersion> change = [Version(ElementXId)];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.service.ProvisionStandardLibraryReleaseAsync(null, release, change, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.service.ProvisionStandardLibraryReleaseAsync(library, " ", change, CancellationToken.None), Throws.TypeOf<ArgumentException>());
                Assert.That(() => this.service.ProvisionStandardLibraryReleaseAsync(library, release, null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
            }

            this.serviceMocks.PermissionService.Setup(service => service.AuthorizeAsync(library.Id, ProjectOperation.ManageTags, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Forbidden("project.readOnly"));

            var denied = await this.service.ProvisionStandardLibraryReleaseAsync(library, release, change, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(denied.FirstError.Code, Is.EqualTo("project.readOnly"));
                this.serviceMocks.PermissionService.Verify(service => service.AuthorizeAsync(library.Id, ProjectOperation.Commit, It.IsAny<CancellationToken>()), Times.Once);
            }

            this.serviceMocks.PermissionService.Setup(service => service.AuthorizeAsync(library.Id, ProjectOperation.ManageTags, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success);

            this.commits[releaseCommitId] = new Commit { Id = releaseCommitId, OwningProject = library.Id, Created = DateTime.UtcNow };

            this.tagRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), library.QueryTagId(release), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Tag { Id = library.QueryTagId(release), OwningProject = library.Id, TaggedCommit = releaseCommitId });

            var alreadyCommitted = await this.service.ProvisionStandardLibraryReleaseAsync(library, release, change, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(alreadyCommitted.Value.Id, Is.EqualTo(releaseCommitId));
                this.commitRepository.Verify(repository => repository.CreateAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Commit>(), It.IsAny<CancellationToken>()),
                    Times.Never);
            }

            this.tagRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), library.QueryTagId(release), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("tag.notFound"));

            this.tagRepository.Setup(repository => repository.ReadByFilterAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<SearchFilter>(), It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<Tag> { Records = [new Tag { Id = Guid.NewGuid(), Name = "2026-05", OwningProject = library.Id }] });

            var otherReleaseHeld = await this.service.ProvisionStandardLibraryReleaseAsync(library, release, change, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(otherReleaseHeld.FirstError.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(otherReleaseHeld.FirstError.Description, Does.Contain("2026-05"));
                this.branchRepository.Verify(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), library.DefaultBranchId, It.IsAny<CancellationToken>()),
                    Times.Never);
            }

            this.tagRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), library.QueryTagId(release), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("store.failed"));

            Assert.That((await this.service.ProvisionStandardLibraryReleaseAsync(library, release, change, CancellationToken.None)).FirstError.Code, Is.EqualTo("store.failed"));
        }

        [Test]
        public async Task VerifyDeleteTagAsync()
        {
            var tagId = Guid.NewGuid();
            var foreignTagId = Guid.NewGuid();

            this.tagRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("tag.notFound"));

            this.tagRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), tagId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Tag { Id = tagId, OwningProject = ProjectId });

            this.tagRepository.Setup(repository => repository.ReadByIdAsync(It.IsAny<IDataStoreTransaction>(), foreignTagId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Tag { Id = foreignTagId, OwningProject = OtherProjectId });

            var deletedOn = DateTime.UtcNow;

            this.tagRepository.Setup(repository => repository.MarkDeletedAsync(It.IsAny<IDataStoreTransaction>(), tagId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Tag { Id = tagId, OwningProject = ProjectId, Deleted = deletedOn });

            var deleted = await this.service.DeleteTagAsync(ProjectId, tagId, CancellationToken.None);
            var foreign = await this.service.DeleteTagAsync(ProjectId, foreignTagId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Value.Id, Is.EqualTo(tagId));
                Assert.That(deleted.Value.Deleted, Is.EqualTo(deletedOn));
                Assert.That(foreign.FirstError.Code, Is.EqualTo("tag.notFound"));
                this.tagRepository.Verify(repository => repository.MarkDeletedAsync(It.IsAny<IDataStoreTransaction>(), foreignTagId, It.IsAny<CancellationToken>()), Times.Never);
            }
        }
    }
}
