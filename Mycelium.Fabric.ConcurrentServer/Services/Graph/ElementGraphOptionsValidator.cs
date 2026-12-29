// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementGraphOptionsValidator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Graph
{
    using System;
    using System.Collections.Generic;

    using Microsoft.Extensions.Options;

    /// <summary>
    /// Validates the <see cref="ElementGraphOptions"/> read from the configuration of the host.
    /// </summary>
    public sealed class ElementGraphOptionsValidator : IValidateOptions<ElementGraphOptions>
    {
        /// <summary>
        /// Validates that every duration, the size limit and the compaction percentage are within their allowed range.
        /// </summary>
        /// <param name="name">The name of the options instance.</param>
        /// <param name="options">The <see cref="ElementGraphOptions"/> to validate.</param>
        /// <returns>Success, or the failures naming each setting and its allowed range.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
        public ValidateOptionsResult Validate(string name, ElementGraphOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            List<string> failures = [];

            if (options.Duration <= TimeSpan.Zero)
            {
                failures.Add(Failure(nameof(ElementGraphOptions.Duration), "a positive duration"));
            }

            if (options.SizeLimit <= 0)
            {
                failures.Add(Failure(nameof(ElementGraphOptions.SizeLimit), "a positive number of POCOs"));
            }

            if (options.CompactionPercentage is <= 0 or > 1)
            {
                failures.Add(Failure(nameof(ElementGraphOptions.CompactionPercentage), "a share greater than 0 and at most 1"));
            }

            if (options.CompactionInterval < TimeSpan.FromMilliseconds(1) || options.CompactionInterval.TotalMilliseconds > uint.MaxValue - 1)
            {
                failures.Add(Failure(nameof(ElementGraphOptions.CompactionInterval), $"a duration from 1 millisecond to {TimeSpan.FromMilliseconds(uint.MaxValue - 1)}"));
            }

            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }

        /// <summary>
        /// Describes a setting outside its allowed range.
        /// </summary>
        /// <param name="setting">The name of the setting.</param>
        /// <param name="range">The allowed range.</param>
        /// <returns>The failure message.</returns>
        private static string Failure(string setting, string range) => $"The '{ElementGraphOptions.SectionName}:{setting}' setting must be {range}.";
    }
}
