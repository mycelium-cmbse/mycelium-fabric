// ------------------------------------------------------------------------------------------------
//  <copyright file="HyphaInstructionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Agent.Tests.Hypha
{
    using System;

    using Mycelium.Fabric.Agent.Hypha;

    [TestFixture]
    public class HyphaInstructionsTestFixture
    {
        [Test]
        public void VerifyForApps()
        {
            var instructions = HyphaInstructions.ForApps(["check_requirements", "solve_trade_off"]);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => HyphaInstructions.ForApps(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(HyphaInstructions.ForApps([]), Is.Null);
                Assert.That(instructions, Does.StartWith("The client of the user shows views: check_requirements, solve_trade_off show their result to the user in a view."));
                Assert.That(instructions, Does.Contain("call such a tool once, as the last step"));
                Assert.That(HyphaInstructions.System, Does.Not.Contain("solve_trade_off"));
            }
        }
    }
}
