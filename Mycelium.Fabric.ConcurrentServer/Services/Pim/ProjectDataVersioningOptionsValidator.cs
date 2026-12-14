// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectDataVersioningOptionsValidator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Pim
{
    using System;
    using System.Linq;

    using Microsoft.Extensions.Options;

    /// <summary>
    /// Validates the <see cref="ProjectDataVersioningOptions"/> read from the configuration of the host.
    /// </summary>
    public sealed class ProjectDataVersioningOptionsValidator : IValidateOptions<ProjectDataVersioningOptions>
    {
        /// <summary>
        /// Validates that every setting is a positive integer.
        /// </summary>
        /// <param name="name">The name of the options instance.</param>
        /// <param name="options">The <see cref="ProjectDataVersioningOptions"/> to validate.</param>
        /// <returns>Success, or a failure naming each setting that is not positive.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
        public ValidateOptionsResult Validate(string name, ProjectDataVersioningOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            (string Name, int Value)[] settings =
            [
                (nameof(ProjectDataVersioningOptions.MaxSettleRounds), options.MaxSettleRounds),
                (nameof(ProjectDataVersioningOptions.MaxEffectRounds), options.MaxEffectRounds),
                (nameof(ProjectDataVersioningOptions.HeadBuildBatchSize), options.HeadBuildBatchSize)
            ];

            var failures = settings.Where(setting => setting.Value < 1)
                .Select(setting => $"The '{ProjectDataVersioningOptions.SectionName}:{setting.Name}' setting must be an integer from 1 to {int.MaxValue}.")
                .ToList();

            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
