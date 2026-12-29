// ------------------------------------------------------------------------------------------------
//  <copyright file="ContainmentChainValidatorMockExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers
{
    using System;
    using System.Threading;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.SDK.DTO;

    public static class ContainmentChainValidatorMockExtensions
    {
        public static readonly Error ContainerNotFound = Error.NotFound(IContainmentChainValidator.ContainerNotFoundCode,
            "the data store holds no such object under that owner");

        extension(Mock<IContainmentChainValidator> containmentChainValidator)
        {
            public void SetUpValidation(ErrorOr<Success> validated)
            {
                containmentChainValidator.Setup(validator => validator.ValidateAsync(It.IsAny<IThing>(), It.IsAny<CancellationToken>(), It.IsAny<Guid[]>()))
                    .ReturnsAsync(validated);
            }

            public void VerifyValidated(IThing thing, CancellationToken cancellationToken, params Guid[] ownerIds)
            {
                containmentChainValidator.Verify(validator => validator.ValidateAsync(thing, cancellationToken, ownerIds), Times.Once);
                containmentChainValidator.VerifyNoOtherCalls();
            }
        }
    }
}
