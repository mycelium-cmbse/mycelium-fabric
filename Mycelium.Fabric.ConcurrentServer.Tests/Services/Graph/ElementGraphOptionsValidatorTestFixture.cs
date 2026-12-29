// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphOptionsValidatorTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Graph
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Services.Graph;

    [TestFixture]
    public class ElementGraphOptionsValidatorTestFixture
    {
        [Test]
        public void VerifyValidate()
        {
            var validator = new ElementGraphOptionsValidator();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => validator.Validate(null, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(validator.Validate(null, new ElementGraphOptions()).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { CompactionPercentage = 1 }).Succeeded, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { Duration = TimeSpan.Zero }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { SizeLimit = 0 }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { CompactionPercentage = 0 }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { CompactionPercentage = 1.5 }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { CompactionInterval = TimeSpan.Zero }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { CompactionInterval = TimeSpan.FromDays(60) }).Failed, Is.True);
                Assert.That(validator.Validate(null, new ElementGraphOptions { Duration = TimeSpan.Zero, SizeLimit = 0 }).Failures, Has.Count.EqualTo(2));
            }
        }
    }
}
