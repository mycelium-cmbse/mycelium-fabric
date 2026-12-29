// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphProviderTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Graph
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Caching.Memory;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.SDK.Library;

    using SysML2.NET.Core.DTO.Core.Classifiers;
    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    using ZiggyCreatures.Caching.Fusion;

    using PocoFeatureTyping = SysML2.NET.Core.POCO.Core.Features.IFeatureTyping;
    using PocoType = SysML2.NET.Core.POCO.Core.Types.IType;

    [TestFixture]
    public class ElementGraphProviderTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-000000000000");

        private static readonly StandardLibraryProject LibraryProject = new("Test Library", false);

        private static readonly Guid CommitId = Guid.Parse("44444444-4444-4444-4444-111111111111");

        private static readonly Guid OtherCommitId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private static readonly Guid RedefiningCommitId = Guid.Parse("44444444-4444-4444-4444-555555555555");

        private static readonly Guid LibraryCommitId = Guid.Parse("44444444-4444-4444-4444-222222222222");

        private static readonly Guid BaseLibraryCommitId = Guid.Parse("44444444-4444-4444-4444-333333333333");

        private static readonly Guid FailingCommitId = Guid.Parse("44444444-4444-4444-4444-999999999999");

        private static readonly Guid UsedProjectCommitId = Guid.Parse("44444444-4444-4444-4444-666666666666");

        private static readonly Guid ShadowingCommitId = Guid.Parse("44444444-4444-4444-4444-777777777777");

        private Mock<IDataRepository> dataRepository;

        private Mock<IDataStoreTransaction> transaction;

        private FakeLogger<ElementGraphProvider> logger;

        private MemoryCache memoryCache;

        private FusionCache cache;

        private FusionCache libraryCache;

        private LibraryGraphRegistry registry;

        private Mock<IStandardLibraryCatalog> catalog;

        private ElementGraphProvider provider;

        [SetUp]
        public void SetUp()
        {
            this.dataRepository = new Mock<IDataRepository>(MockBehavior.Strict);
            this.transaction = new Mock<IDataStoreTransaction>(MockBehavior.Strict);
            this.logger = new FakeLogger<ElementGraphProvider>();
            this.memoryCache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 1_000, TrackStatistics = true });

            var options = new FusionCacheOptions { DefaultEntryOptions = new FusionCacheEntryOptions(TimeSpan.FromMinutes(10)) { Size = 1 } };
            options.TagsDefaultEntryOptions.Size = 1;
            this.cache = new FusionCache(options, this.memoryCache);

            this.libraryCache = new FusionCache(new FusionCacheOptions());
            this.registry = new LibraryGraphRegistry(this.libraryCache);
            this.catalog = new Mock<IStandardLibraryCatalog>(MockBehavior.Strict);
            this.catalog.Setup(catalog => catalog.Projects).Returns([LibraryProject]);
            this.provider = new ElementGraphProvider(this.dataRepository.Object, this.cache, this.registry, this.catalog.Object, this.logger);
        }

        [TearDown]
        public void TearDown()
        {
            this.cache.Dispose();
            this.memoryCache.Dispose();
            this.libraryCache.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            var repository = this.dataRepository.Object;
            var libraries = this.catalog.Object;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ElementGraphProvider(null, this.cache, this.registry, libraries, this.logger), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ElementGraphProvider(repository, null, this.registry, libraries, this.logger), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ElementGraphProvider(repository, this.cache, null, libraries, this.logger), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ElementGraphProvider(repository, this.cache, this.registry, null, this.logger), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ElementGraphProvider(repository, this.cache, this.registry, libraries, null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task VerifyGetAsync()
        {
            var real = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Real" };
            var anything = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Anything" };
            var (mass, typing) = CreateTypedFeature(real.Id);
            var (length, lengthTyping) = CreateTypedFeature(real.Id);

            this.SetUpCommit(CommitId, [mass, typing], [LibraryCommitId]);
            this.SetUpCommit(OtherCommitId, [length, lengthTyping], [LibraryCommitId]);
            this.SetUpCommit(LibraryCommitId, [real], [BaseLibraryCommitId]);
            this.SetUpCommit(BaseLibraryCommitId, [anything], [LibraryCommitId]);

            var graph = await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(graph.Value.CommitId, Is.EqualTo(CommitId));
                Assert.That(graph.Value.CommitElements.Select(element => element.Id), Is.EquivalentTo([mass.Id, typing.Id]));
                Assert.That(TypeOf(graph.Value, typing.Id).DeclaredName, Is.EqualTo("Real"));
                Assert.That(this.logger.LatestRecord.Level, Is.EqualTo(LogLevel.Debug));
            }

            var cached = await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None);
            var other = await this.provider.GetAsync(this.transaction.Object, ProjectId, OtherCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(cached.Value, Is.SameAs(graph.Value));
                Assert.That(TypeOf(other.Value, lengthTyping.Id), Is.SameAs(TypeOf(graph.Value, typing.Id)));
                this.VerifyElementsRead(CommitId, Times.Once());
                this.VerifyElementsRead(LibraryCommitId, Times.Once());
            }

            var redefinedReal = new Classifier { Id = real.Id, DeclaredName = "Real redefined" };
            var (width, widthTyping) = CreateTypedFeature(real.Id);
            this.SetUpCommit(RedefiningCommitId, [redefinedReal, width, widthTyping], [LibraryCommitId]);

            var redefining = await this.provider.GetAsync(this.transaction.Object, ProjectId, RedefiningCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(TypeOf(redefining.Value, widthTyping.Id).DeclaredName, Is.EqualTo("Real redefined"));
                Assert.That(TypeOf(graph.Value, typing.Id).DeclaredName, Is.EqualTo("Real"));
                this.VerifyElementsRead(LibraryCommitId, Times.Exactly(2));
            }

            this.SetUpCommit(FailingCommitId, [length, lengthTyping], []);

            this.dataRepository.Setup(repository => repository.ReadAsync<ProjectUsage>(It.IsAny<IDataStoreTransaction>(), FailingCommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(Error.Unexpected("usage.unreadable"));

            var unreadable = await this.provider.GetAsync(this.transaction.Object, ProjectId, FailingCommitId, CancellationToken.None);

            Assert.That(unreadable.FirstError.Code, Is.EqualTo("usage.unreadable"));

            this.SetUpCommit(FailingCommitId, [length, lengthTyping], []);

            var unresolved = await this.provider.GetAsync(this.transaction.Object, ProjectId, FailingCommitId, CancellationToken.None);

            this.SetUpCommit(FailingCommitId, [length, lengthTyping], [LibraryCommitId]);

            var retried = await this.provider.GetAsync(this.transaction.Object, ProjectId, FailingCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unresolved.FirstError.Code, Is.EqualTo("elementGraph.referenceUnresolved"));
                Assert.That(retried.Value.CommitElementCount, Is.EqualTo(2));
            }

            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), BaseLibraryCommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(Error.NotFound("commit.notFound"));
            this.SetUpCommit(FailingCommitId, [length, lengthTyping], [BaseLibraryCommitId, LibraryCommitId]);
            this.cache.Remove($"commit:{FailingCommitId}");

            var unreadableLibrary = await this.provider.GetAsync(this.transaction.Object, ProjectId, FailingCommitId, CancellationToken.None);

            Assert.That(unreadableLibrary.FirstError.Code, Is.EqualTo("commit.notFound"));
        }

        [Test]
        public async Task VerifyWarmUpAsync()
        {
            var anything = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Anything" };
            var real = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Real" };
            var (unit, unitTyping) = CreateTypedFeature(anything.Id);

            this.SetUpCommit(BaseLibraryCommitId, [anything], []);
            this.SetUpCommit(LibraryCommitId, [real, unit, unitTyping], [BaseLibraryCommitId], LibraryProject.Id);

            var warmed = await this.provider.WarmUpAsync(this.transaction.Object, LibraryCommitId, CancellationToken.None);
            var rewarmed = await this.provider.WarmUpAsync(this.transaction.Object, LibraryCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(warmed.Value.CommitIds, Is.EqualTo([LibraryCommitId, BaseLibraryCommitId]));
                Assert.That(warmed.Value.Size, Is.EqualTo(3));
                Assert.That(warmed.Value.ElementCount, Is.EqualTo(4));
                Assert.That(rewarmed.Value, Is.SameAs(warmed.Value));
                Assert.That(this.registry.TryGet(BaseLibraryCommitId, out var baseLibrary), Is.True);
                Assert.That(baseLibrary.Size, Is.EqualTo(1));
                this.VerifyElementsRead(LibraryCommitId, Times.Once());
            }

            var (mass, typing) = CreateTypedFeature(real.Id);
            var (width, widthTyping) = CreateTypedFeature(anything.Id);
            var (length, lengthTyping) = CreateTypedFeature(real.Id);
            this.SetUpCommit(CommitId, [mass, typing], [LibraryCommitId], LibraryProject.Id);
            this.SetUpCommit(UsedProjectCommitId, [width, widthTyping], [LibraryCommitId], LibraryProject.Id);
            this.SetUpCommit(OtherCommitId, [length, lengthTyping], [UsedProjectCommitId]);

            var graph = await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None);
            var throughUsedProject = await this.provider.GetAsync(this.transaction.Object, ProjectId, OtherCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(graph.Value.UsedCommitIds, Is.EqualTo([LibraryCommitId, BaseLibraryCommitId]));
                Assert.That(TypeOf(graph.Value, typing.Id).DeclaredName, Is.EqualTo("Real"));
                Assert.That(TypeOf(throughUsedProject.Value, lengthTyping.Id), Is.SameAs(TypeOf(graph.Value, typing.Id)));
                Assert.That(throughUsedProject.Value.Holds(width.Id), Is.True);
                this.VerifyElementsRead(LibraryCommitId, Times.Once());
                this.VerifyElementsRead(BaseLibraryCommitId, Times.Once());
            }

            var (shadowed, shadowedTyping) = CreateTypedFeature(real.Id);
            this.SetUpCommit(ShadowingCommitId, [new Classifier { Id = real.Id, DeclaredName = "Real redefined" }], [LibraryCommitId], LibraryProject.Id);
            this.SetUpCommit(FailingCommitId, [shadowed, shadowedTyping], [ShadowingCommitId]);

            var shadowing = await this.provider.GetAsync(this.transaction.Object, ProjectId, FailingCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(TypeOf(shadowing.Value, shadowedTyping.Id).DeclaredName, Is.EqualTo("Real redefined"));
                Assert.That(TypeOf(graph.Value, typing.Id).DeclaredName, Is.EqualTo("Real"));
                this.VerifyElementsRead(LibraryCommitId, Times.Exactly(2));
            }

            var cyclingCommitId = Guid.NewGuid();
            this.SetUpCommit(cyclingCommitId, [], [RedefiningCommitId]);
            this.SetUpCommit(RedefiningCommitId, [], [cyclingCommitId]);

            var cycle = await this.provider.WarmUpAsync(this.transaction.Object, cyclingCommitId, CancellationToken.None);

            this.SetUpCommit(cyclingCommitId, [], []);
            this.SetUpCommit(RedefiningCommitId, [], [cyclingCommitId]);
            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), RedefiningCommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(Error.NotFound("commit.notFound"));

            var unreadable = await this.provider.WarmUpAsync(this.transaction.Object, RedefiningCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(cycle.FirstError.Code, Is.EqualTo("elementGraph.usageCycle"));
                Assert.That(unreadable.FirstError.Code, Is.EqualTo("commit.notFound"));
                Assert.That(this.registry.TryGet(RedefiningCommitId, out _), Is.False);
                Assert.That(this.registry.TryGet(cyclingCommitId, out _), Is.True);
            }
        }

        [Test]
        public async Task GetAsync_AfterTheCacheIsCompactedAndCleared_DoesNotReadALibraryAgain()
        {
            var real = new Classifier { Id = Guid.NewGuid(), DeclaredName = "Real" };
            var (mass, typing) = CreateTypedFeature(real.Id);
            this.SetUpCommit(LibraryCommitId, [real], []);
            this.SetUpCommit(CommitId, [mass, typing], [LibraryCommitId], LibraryProject.Id);

            var first = await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None);

            this.memoryCache.Compact(1.0);
            this.cache.Clear(false);

            var second = await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None);
            var browsed = await this.provider.GetAsync(this.transaction.Object, LibraryProject.Id, LibraryCommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(second.Value, Is.Not.SameAs(first.Value));
                Assert.That(TypeOf(second.Value, typing.Id), Is.SameAs(TypeOf(first.Value, typing.Id)));
                Assert.That(browsed.Value.CommitId, Is.EqualTo(LibraryCommitId));
                Assert.That(browsed.Value.CommitElements.Single(), Is.SameAs(TypeOf(first.Value, typing.Id)));
                Assert.That(browsed.Value.UsedCommitIds, Is.Empty);
                this.VerifyElementsRead(CommitId, Times.Exactly(2));
                this.VerifyElementsRead(LibraryCommitId, Times.Once());
            }
        }

        [Test]
        public async Task WarmUpAsync_ConcurrentlyForALibrary_AssemblesItOnce()
        {
            var elements = new TaskCompletionSource<ErrorOr<PagedResult<IElement>>>(TaskCreationOptions.RunContinuationsAsynchronously);

            this.SetUpCommit(LibraryCommitId, [], []);

            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), LibraryCommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).Returns(elements.Task);

            var warmUps = Enumerable.Range(0, 8).Select(_ => Task.Run(() => this.provider.WarmUpAsync(this.transaction.Object, LibraryCommitId, CancellationToken.None))).ToList();

            elements.SetResult(new PagedResult<IElement> { Records = [new Classifier { Id = Guid.NewGuid() }] });
            var graphs = await Task.WhenAll(warmUps);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(graphs.Select(graph => graph.Value).Distinct().ToList(), Has.Count.EqualTo(1));
                this.VerifyElementsRead(LibraryCommitId, Times.Once());
            }
        }

        [Test]
        public async Task WarmUpAsync_WhileAnotherLibraryIsAssembled_DoesNotWaitForIt()
        {
            var elements = new TaskCompletionSource<ErrorOr<PagedResult<IElement>>>(TaskCreationOptions.RunContinuationsAsynchronously);

            this.SetUpCommit(LibraryCommitId, [], []);
            this.SetUpCommit(BaseLibraryCommitId, [new Classifier { Id = Guid.NewGuid() }], []);

            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), LibraryCommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).Returns(elements.Task);

            var slow = this.provider.WarmUpAsync(this.transaction.Object, LibraryCommitId, CancellationToken.None);
            var other = await this.provider.WarmUpAsync(this.transaction.Object, BaseLibraryCommitId, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(other.Value.ElementCount, Is.EqualTo(1));
                Assert.That(slow.IsCompleted, Is.False);
            }

            elements.SetResult(new PagedResult<IElement> { Records = [] });

            Assert.That((await slow).IsError, Is.False);
        }

        [Test]
        public async Task GetAsync_WithLibrariesThatDoNotCoverEachOther_CountsTheirCombinedGraphOnce()
        {
            var real = new Classifier { Id = Guid.NewGuid() };
            var (mass, typing) = CreateTypedFeature(real.Id);
            var (length, lengthTyping) = CreateTypedFeature(real.Id);
            this.SetUpCommit(LibraryCommitId, [real], []);
            this.SetUpCommit(BaseLibraryCommitId, [.. Enumerable.Range(0, 20).Select(_ => new Classifier { Id = Guid.NewGuid() })], []);
            this.SetUpCommit(CommitId, [mass, typing], [LibraryCommitId, BaseLibraryCommitId], LibraryProject.Id);
            this.SetUpCommit(OtherCommitId, [length, lengthTyping], [LibraryCommitId, BaseLibraryCommitId], LibraryProject.Id);

            var graph = await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None);
            await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None);
            var firstSize = this.memoryCache.GetCurrentStatistics().CurrentEstimatedSize;
            var otherGraph = await this.provider.GetAsync(this.transaction.Object, ProjectId, OtherCommitId, CancellationToken.None);
            var secondSize = this.memoryCache.GetCurrentStatistics().CurrentEstimatedSize;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(graph.Value.UsedCommitIds, Is.EqualTo([LibraryCommitId, BaseLibraryCommitId]));
                Assert.That(firstSize, Is.GreaterThanOrEqualTo(graph.Value.Size + 21));
                Assert.That(secondSize - firstSize, Is.EqualTo(otherGraph.Value.Size));
            }
        }

        [Test]
        public async Task GetAsync_ConcurrentlyForAnUncachedCommit_AssemblesOnce()
        {
            var feature = new Feature { Id = Guid.NewGuid() };
            var elements = new TaskCompletionSource<ErrorOr<PagedResult<IElement>>>(TaskCreationOptions.RunContinuationsAsynchronously);

            this.SetUpCommit(CommitId, [], []);

            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).Returns(elements.Task);

            var reads = Enumerable.Range(0, 8).Select(_ => Task.Run(() => this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, CancellationToken.None))).ToList();

            elements.SetResult(new PagedResult<IElement> { Records = [feature] });
            var graphs = await Task.WhenAll(reads);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(graphs.Select(graph => graph.Value).Distinct().ToList(), Has.Count.EqualTo(1));
                this.VerifyElementsRead(CommitId, Times.Once());
            }
        }

        [Test]
        public async Task GetAsync_WithACancellableRequest_PassesItsTokenToEveryRead()
        {
            using var cancellation = new CancellationTokenSource();
            this.SetUpCommit(LibraryCommitId, [], []);
            this.SetUpCommit(UsedProjectCommitId, [], []);
            this.dataRepository.Setup(repository => repository.ReadAsync<ProjectUsage>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(new PagedResult<ProjectUsage>
            {
                Records =
                [
                    new ProjectUsage { UsedProject = LibraryProject.Id, UsedProjectCommit = LibraryCommitId }, new ProjectUsage { UsedProjectCommit = UsedProjectCommitId }
                ]
            });
            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), CommitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(new PagedResult<IElement> { Records = [] });

            await this.provider.GetAsync(this.transaction.Object, ProjectId, CommitId, cancellation.Token);
            await cancellation.CancelAsync();

            var tokens = this.dataRepository.Invocations.Select(invocation => invocation.Arguments.OfType<CancellationToken>().Single()).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(tokens, Has.Count.EqualTo(7));
                Assert.That(tokens.Select(token => token.IsCancellationRequested), Is.All.True);
            }
        }

        private static (Feature Feature, FeatureTyping Typing) CreateTypedFeature(Guid typeId)
        {
            var feature = new Feature { Id = Guid.NewGuid() };
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = feature.Id, TypedFeature = feature.Id, Type = typeId };
            feature.OwnedRelationship = [typing.Id];

            return (feature, typing);
        }

        private static PocoType TypeOf(ElementGraph graph, Guid typingId) =>
            graph.CommitElements.OfType<PocoFeatureTyping>().Single(typing => typing.Id == typingId).Type;

        private void SetUpCommit(Guid commitId, IElement[] elements, Guid[] usedCommitIds, Guid usedProjectId = default)
        {
            this.dataRepository.Setup(repository => repository.ReadAsync<IElement>(It.IsAny<IDataStoreTransaction>(), commitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>())).ReturnsAsync(new PagedResult<IElement> { Records = elements });

            this.dataRepository.Setup(repository => repository.ReadAsync<ProjectUsage>(It.IsAny<IDataStoreTransaction>(), commitId, It.IsAny<QueryParameters>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<ProjectUsage>
                {
                    Records = [.. usedCommitIds.Select(usedCommitId => new ProjectUsage { UsedProject = usedProjectId, UsedProjectCommit = usedCommitId })]
                });
        }

        private void VerifyElementsRead(Guid commitId, Times times)
        {
            this.dataRepository.Verify(repository => repository.ReadAsync<IElement>(this.transaction.Object, commitId, It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>()), times);
        }
    }
}
