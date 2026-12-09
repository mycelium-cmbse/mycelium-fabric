// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadPartitionReclaimerOptionsValidator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Hosting
{
    using System;

    using Microsoft.Extensions.Options;

    /// <summary>
    /// Validates the <see cref="HeadPartitionReclaimerOptions"/> read from the configuration of the host.
    /// </summary>
    public sealed class HeadPartitionReclaimerOptionsValidator : IValidateOptions<HeadPartitionReclaimerOptions>
    {
        /// <summary>
        /// Validates that the interval is positive and within what a <see cref="System.Threading.PeriodicTimer"/> accepts.
        /// </summary>
        /// <param name="name">The name of the options instance.</param>
        /// <param name="options">The <see cref="HeadPartitionReclaimerOptions"/> to validate.</param>
        /// <returns>Success, or the failure naming the setting and its allowed range.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
        public ValidateOptionsResult Validate(string name, HeadPartitionReclaimerOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            return options.Interval >= TimeSpan.FromMilliseconds(1) && options.Interval.TotalMilliseconds <= uint.MaxValue - 1
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(
                    $"The '{HeadPartitionReclaimerOptions.SectionName}:{nameof(HeadPartitionReclaimerOptions.Interval)}' setting must be a duration from 1 millisecond "
                    + $"to {TimeSpan.FromMilliseconds(uint.MaxValue - 1)}.");
        }
    }
}
