// ------------------------------------------------------------------------------------------------
//  <copyright file="PaginationOptionsValidator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Http
{
    using System;

    using Microsoft.Extensions.Options;

    /// <summary>
    /// Validates the <see cref="PaginationOptions"/> read from the configuration of the host.
    /// </summary>
    public sealed class PaginationOptionsValidator : IValidateOptions<PaginationOptions>
    {
        /// <summary>
        /// Validates that the default page size is from 0, which reads every record, to <c>int.MaxValue</c> − 1.
        /// </summary>
        /// <param name="name">The name of the options instance.</param>
        /// <param name="options">The <see cref="PaginationOptions"/> to validate.</param>
        /// <returns>Success, or the failure naming the setting and its allowed range.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
        public ValidateOptionsResult Validate(string name, PaginationOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            return options.DefaultPageSize is >= 0 and < int.MaxValue
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(
                    $"The '{PaginationOptions.SectionName}:{nameof(PaginationOptions.DefaultPageSize)}' setting must be an integer from 0 to {int.MaxValue - 1}.");
        }
    }
}
