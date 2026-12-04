// ------------------------------------------------------------------------------------------------
//  <copyright file="PayloadBatchingTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Data
{
    using System;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;

    [TestFixture]
    public class PayloadBatchingTestFixture
    {
        [Test]
        public void VerifySplit()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => PayloadBatching.Split(null, 1, 1), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => PayloadBatching.Split([1], 0, 1), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(() => PayloadBatching.Split([1], 1, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
                Assert.That(PayloadBatching.Split([], 2, 100), Is.Empty);
                Assert.That(PayloadBatching.Split([1, 1, 1, 1, 1], 2, 100), Is.EqualTo([new Range(0, 2), new Range(2, 4), new Range(4, 5)]));
                Assert.That(PayloadBatching.Split([3, 3, 3], 10, 9), Is.EqualTo([new Range(0, 2), new Range(2, 3)]));
                Assert.That(PayloadBatching.Split([3, 3, 3], 10, 8), Is.EqualTo([new Range(0, 1), new Range(1, 2), new Range(2, 3)]));
                Assert.That(PayloadBatching.Split([20, 1], 10, 10), Is.EqualTo([new Range(0, 1), new Range(1, 2)]));
            }
        }
    }
}
