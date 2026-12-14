// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectDataVersioningOptionsValidatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Pim
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Services.Pim;

    [TestFixture]
    public class ProjectDataVersioningOptionsValidatorTestFixture
    {
        [Test]
        public void VerifyValidate()
        {
            var validator = new ProjectDataVersioningOptionsValidator();
            var allInvalid = validator.Validate(null, new ProjectDataVersioningOptions { MaxSettleRounds = 0, MaxEffectRounds = -1, HeadBuildBatchSize = 0 });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => validator.Validate(null, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(validator.Validate(null, new ProjectDataVersioningOptions()).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new ProjectDataVersioningOptions { MaxSettleRounds = 1, MaxEffectRounds = 1, HeadBuildBatchSize = 1 }).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new ProjectDataVersioningOptions { MaxSettleRounds = 0 }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ProjectDataVersioningOptions { MaxEffectRounds = 0 }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ProjectDataVersioningOptions { HeadBuildBatchSize = -1 }).Failed, Is.True);
                Assert.That(allInvalid.Failures, Has.Count.EqualTo(3));
            }
        }
    }
}
