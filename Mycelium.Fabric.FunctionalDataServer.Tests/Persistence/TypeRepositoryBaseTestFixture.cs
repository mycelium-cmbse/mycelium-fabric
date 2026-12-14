// ------------------------------------------------------------------------------------------------
//  <copyright file="TypeRepositoryBaseTestFixture.cs" company="Starion Group S.A.">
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
    using System.Threading.Tasks;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;

    using NUnit.Framework;

    [TestFixture]
    public class TypeRepositoryBaseTestFixture
    {
        private static readonly string[] MessageClassKinds = ["Comment", "Reply"];

        private Mock<IBaseDao> commentDao;
        private Mock<IBaseDao> replyDao;
        private Mock<IDataStoreTransaction> foreignTransaction;

        [SetUp]
        public void SetUp()
        {
            this.commentDao = new Mock<IBaseDao>(MockBehavior.Strict);
            this.commentDao.Setup(dao => dao.ClassKind).Returns("Comment");
            this.replyDao = new Mock<IBaseDao>(MockBehavior.Strict);
            this.replyDao.Setup(dao => dao.ClassKind).Returns("Reply");
            this.foreignTransaction = new Mock<IDataStoreTransaction>(MockBehavior.Strict);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new MessageReadingRepository(null), Throws.ArgumentNullException);
                Assert.That(() => new MessageReadingRepository(this.commentDao.Object, null), Throws.ArgumentNullException);

                Assert.That(() => new MessageReadingRepository(this.commentDao.Object, this.commentDao.Object),
                    Throws.ArgumentException.With.Message.Contains("'Comment'"));

                Assert.That(() => new MessageReadingRepository(this.commentDao.Object, this.replyDao.Object), Throws.Nothing);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(new MessageReadingRepository(this.commentDao.Object, this.replyDao.Object).ClassKinds, Is.EquivalentTo(MessageClassKinds));
                Assert.That(new MessageReadingRepository().ClassKinds, Is.Empty);
            }
        }

        [Test]
        public async Task VerifyReadThingsByIdsAsync()
        {
            var repository = new MessageReadingRepository(this.commentDao.Object, this.replyDao.Object);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => repository.ReadThingsByIdsAsync(null, [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));

                Assert.That(() => repository.ReadThingsByIdsAsync(this.foreignTransaction.Object, null, CancellationToken.None),
                    Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("ids"));

                Assert.That(await repository.ReadThingsByIdsAsync(this.foreignTransaction.Object, [], CancellationToken.None), Is.Empty);
                Assert.That(await new MessageReadingRepository().ReadThingsByIdsAsync(this.foreignTransaction.Object, [Guid.NewGuid()], CancellationToken.None), Is.Empty);

                Assert.That(() => repository.ReadThingsByIdsAsync(this.foreignTransaction.Object, [Guid.NewGuid()], CancellationToken.None),
                    Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("transaction"));
            }

            this.commentDao.Verify(dao => dao.ReadThingsByIdsAsync(It.IsAny<IDataStoreTransaction>(), It.IsAny<IReadOnlyList<Guid>>(),
                It.IsAny<CancellationToken>()), Times.Never);
        }

        private sealed class MessageReadingRepository(params IBaseDao[] daos) : TypeRepositoryBase(daos);
    }
}
