// ------------------------------------------------------------------------------------------------
//  <copyright file="ContainmentChainValidatorTestFixture.cs" company="Starion Group S.A.">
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

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    using NUnit.Framework;

    [TestFixture]
    public class ContainmentChainValidatorTestFixture
    {
        private const string ClassKind = "Reply";

        private readonly Reply reply = new() { Id = Guid.NewGuid() };
        private readonly Guid[] ownerIds = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        private CancellationTokenSource cancellation;
        private Mock<IDataStoreTransaction> transaction;
        private Mock<IThingChangeProcessor> thingChangeProcessor;
        private Mock<IThingServiceProvider> thingServiceProvider;
        private Mock<IThingService> thingService;
        private ErrorOr<IReadOnlyList<IThing>> read;
        private ContainmentChainValidator validator;

        [SetUp]
        public void SetUp()
        {
            this.cancellation = new CancellationTokenSource();
            this.transaction = new Mock<IDataStoreTransaction>();
            this.thingChangeProcessor = new Mock<IThingChangeProcessor>(MockBehavior.Strict);

            this.thingChangeProcessor.Setup(processor => processor.ReadAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<QueryParameter>(),
                    It.IsAny<Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>>>(), It.IsAny<CancellationToken>()))
                .Returns(async (string _, string _, QueryParameter _, Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>> readThings, CancellationToken _) =>
                    this.read = await readThings(this.transaction.Object));

            this.thingService = new Mock<IThingService>(MockBehavior.Strict);
            this.thingService.Setup(service => service.ClassKind).Returns(ClassKind);
            this.thingServiceProvider = new Mock<IThingServiceProvider>(MockBehavior.Strict);
            this.thingServiceProvider.Setup(provider => provider.Resolve(this.reply)).Returns(this.thingService.Object);

            this.validator = new ContainmentChainValidator(this.thingChangeProcessor.Object, this.thingServiceProvider.Object);
        }

        [TearDown]
        public void TearDown()
        {
            this.cancellation.Dispose();
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ContainmentChainValidator(null, this.thingServiceProvider.Object), Throws.ArgumentNullException);
                Assert.That(() => new ContainmentChainValidator(this.thingChangeProcessor.Object, null), Throws.ArgumentNullException);
            }
        }

        [Test]
        public async Task VerifyValidateAsync()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.validator.ValidateAsync(null, this.cancellation.Token, this.ownerIds), Throws.ArgumentNullException);
                Assert.That(() => this.validator.ValidateAsync(this.reply, this.cancellation.Token, null), Throws.ArgumentNullException);
                Assert.That(() => this.validator.ValidateAsync(this.reply, this.cancellation.Token), Throws.ArgumentException);
            }

            this.thingChangeProcessor.VerifyNoOtherCalls();

            this.SetUpOwners(Result.Success);

            var validated = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.ownerIds);

            // The read returns no object, so that the processor includes and checks none.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(validated.IsError, Is.False);
                Assert.That(this.read.Value, Has.Count.EqualTo(0));
            }

            this.VerifyRead();

            // The errors of the step are returned unchanged, whether the chain does not hold or an owner cannot be read.
            this.SetUpOwners(ContainmentChainValidatorMockExtensions.ContainerNotFound);

            var otherOwner = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.ownerIds);

            Assert.That(otherOwner.Errors, Is.EqualTo([ContainmentChainValidatorMockExtensions.ContainerNotFound]));
            this.VerifyRead();

            List<Error> readErrors = [Error.Forbidden("read.refused", "the hook refuses the owner"), Error.Failure("read.failed", "the hook fails")];
            this.SetUpOwners(readErrors);

            var refusedRead = await this.validator.ValidateAsync(this.reply, this.cancellation.Token, this.ownerIds);

            Assert.That(refusedRead.Errors, Is.EqualTo(readErrors));
            this.VerifyRead();
        }

        private void SetUpOwners(ErrorOr<Success> validated)
        {
            this.thingService.Setup(service => service.ValidateOwnersAsync(this.reply, It.Is<ReadOnlyMemory<Guid>>(chain => chain.ToArray().SequenceEqual(this.ownerIds)),
                    this.thingServiceProvider.Object, this.transaction.Object, this.cancellation.Token))
                .ReturnsAsync(validated);
        }

        private void VerifyRead()
        {
            this.thingChangeProcessor.Verify(processor => processor.ReadAsync(ClassKind, "ValidateOwners",
                It.Is<QueryParameter>(query => !query.IncludeReferenced && !query.IncludeComposed),
                It.IsAny<Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>>>(), this.cancellation.Token), Times.Once);

            this.thingChangeProcessor.VerifyNoOtherCalls();

            this.thingService.Verify(service => service.ValidateOwnersAsync(this.reply, It.IsAny<ReadOnlyMemory<Guid>>(), this.thingServiceProvider.Object,
                this.transaction.Object, this.cancellation.Token), Times.Once);

            this.thingChangeProcessor.Invocations.Clear();
            this.thingService.Invocations.Clear();
        }
    }
}
