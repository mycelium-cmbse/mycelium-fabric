// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadPartitionReclaimerOptionsValidatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Hosting
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Hosting;

    [TestFixture]
    public class HeadPartitionReclaimerOptionsValidatorTestFixture
    {
        [Test]
        public void VerifyValidate()
        {
            var validator = new HeadPartitionReclaimerOptionsValidator();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => validator.Validate(null, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(validator.Validate(null, new HeadPartitionReclaimerOptions()).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new HeadPartitionReclaimerOptions { Interval = TimeSpan.FromSeconds(30) }).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new HeadPartitionReclaimerOptions { Interval = TimeSpan.Zero }).Failed, Is.True);
                Assert.That(validator.Validate(null, new HeadPartitionReclaimerOptions { Interval = TimeSpan.FromMinutes(-1) }).Failed, Is.True);
                Assert.That(validator.Validate(null, new HeadPartitionReclaimerOptions { Interval = TimeSpan.FromDays(60) }).Failed, Is.True);
            }
        }
    }
}
