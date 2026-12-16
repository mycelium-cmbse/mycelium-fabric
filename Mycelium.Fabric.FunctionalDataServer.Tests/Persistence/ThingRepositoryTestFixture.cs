// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingRepositoryTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence
{
    using System;
    using System.Collections.Generic;
    using System.Threading;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;

    using NUnit.Framework;

    [TestFixture]
    public class ThingRepositoryTestFixture
    {
        private static readonly string[] MessageClassKinds = ["Comment", "Reply"];

        private static readonly string[] UserConcreteClassKinds = ["User"];

        private Mock<IDaoProvider> daoProvider;
        private Mock<IRepositoryProvider> repositoryProvider;
        private Mock<ITypeRepository<IThing>> thingTypeRepository;
        private Mock<IDataStoreTransaction> foreignTransaction;
        private ThingRepository repository;

        [SetUp]
        public void SetUp()
        {
            this.daoProvider = new Mock<IDaoProvider>(MockBehavior.Strict);
            this.repositoryProvider = new Mock<IRepositoryProvider>(MockBehavior.Strict);
            this.thingTypeRepository = new Mock<ITypeRepository<IThing>>(MockBehavior.Strict);
            this.foreignTransaction = new Mock<IDataStoreTransaction>(MockBehavior.Strict);
            this.repository = new ThingRepository(this.daoProvider.Object, this.repositoryProvider.Object, this.thingTypeRepository.Object);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ThingRepository(null, this.repositoryProvider.Object, this.thingTypeRepository.Object),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("daoProvider"));

                Assert.That(() => new ThingRepository(this.daoProvider.Object, null, this.thingTypeRepository.Object),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("repositoryProvider"));

                Assert.That(() => new ThingRepository(this.daoProvider.Object, this.repositoryProvider.Object, null),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("thingTypeRepository"));

                Assert.That(() => new ThingRepository(this.daoProvider.Object, this.repositoryProvider.Object, this.thingTypeRepository.Object), Throws.Nothing);
            }
        }

        [Test]
        public void VerifyReadByIdAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.ReadByIdAsync(null, Guid.NewGuid(), CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));

                Assert.That(() => this.repository.ReadByIdAsync(this.foreignTransaction.Object, Guid.NewGuid(), CancellationToken.None),
                    Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));
            }
        }

        [Test]
        public void VerifyReadByIdsAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.ReadByIdsAsync(null, [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));

                Assert.That(() => this.repository.ReadByIdsAsync(this.foreignTransaction.Object, null, CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("ids"));

                Assert.That(() => this.repository.ReadByIdsAsync(this.foreignTransaction.Object, [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));
            }
        }

        [Test]
        public void VerifyReadClassKindsAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.ReadClassKindsAsync(null, [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));

                Assert.That(() => this.repository.ReadClassKindsAsync(this.foreignTransaction.Object, null, CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("ids"));

                Assert.That(() => this.repository.ReadClassKindsAsync(this.foreignTransaction.Object, [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));
            }
        }

        [Test]
        public void VerifyReadByTypeAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.repository.ReadByTypeAsync(null, "Message", [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));

                Assert.That(() => this.repository.ReadByTypeAsync(this.foreignTransaction.Object, null, [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("classKind"));

                Assert.That(() => this.repository.ReadByTypeAsync(this.foreignTransaction.Object, "Message", null, CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("ids"));

                Assert.That(() => this.repository.ReadByTypeAsync(this.foreignTransaction.Object, "Message", [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));
            }
        }

        [Test]
        public void VerifyQueryConcreteClassKinds()
        {
            IReadOnlyCollection<string> messageClassKinds = MessageClassKinds;
            IReadOnlyCollection<string> noClassKinds = null;
            this.repositoryProvider.Setup(provider => provider.TryQueryConcreteClassKinds("Message", out messageClassKinds)).Returns(true);
            this.repositoryProvider.Setup(provider => provider.TryQueryConcreteClassKinds("User", out noClassKinds)).Returns(false);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.repository.QueryConcreteClassKinds("Message"), Is.EquivalentTo(MessageClassKinds));
                Assert.That(this.repository.QueryConcreteClassKinds("User"), Is.EqualTo(UserConcreteClassKinds));
                Assert.That(() => this.repository.QueryConcreteClassKinds(null), Throws.ArgumentNullException);
            }

            this.repositoryProvider.Verify(provider => provider.TryQueryConcreteClassKinds(It.IsAny<string>(), out It.Ref<IReadOnlyCollection<string>>.IsAny),
                Times.Exactly(2));

            this.repositoryProvider.Verify(provider => provider.TryResolve(It.IsAny<string>(), out It.Ref<IBaseRepository>.IsAny), Times.Never);
            this.repositoryProvider.Verify(provider => provider.Resolve(It.IsAny<string>()), Times.Never);
        }
    }
}
