// ------------------------------------------------------------------------------------------------
//  <copyright file="PaginationOptionsValidatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Http
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Http;

    [TestFixture]
    public class PaginationOptionsValidatorTestFixture
    {
        [Test]
        public void VerifyValidate()
        {
            var validator = new PaginationOptionsValidator();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => validator.Validate(null, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(validator.Validate(null, new PaginationOptions()).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new PaginationOptions { DefaultPageSize = 1 }).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new PaginationOptions { DefaultPageSize = int.MaxValue - 1 }).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new PaginationOptions { DefaultPageSize = -1 }).Failed, Is.True);
                Assert.That(validator.Validate(null, new PaginationOptions { DefaultPageSize = int.MaxValue }).Failed, Is.True);
            }
        }
    }
}
