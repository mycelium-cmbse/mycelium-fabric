// ------------------------------------------------------------------------------------------------
//  <copyright file="ChangeValidator.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;

    using SysML2.NET.Core.DTO.Root.Elements;

    /// <summary>
    /// Validates the elements of a change with the core-data service of the exact runtime type of each.
    /// </summary>
    public class ChangeValidator : IChangeValidator
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ChangeValidator"/> class.
        /// </summary>
        /// <param name="serviceProvider">The <see cref="ICoreDataServiceProvider"/> that resolves the core-data service of a data type.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that records the outcome of each validation.</param>
        /// <exception cref="ArgumentNullException"><paramref name="serviceProvider"/> or <paramref name="logger"/> is <c>null</c>.</exception>
        public ChangeValidator(ICoreDataServiceProvider serviceProvider, ILogger<ChangeValidator> logger)
        {
            this.ServiceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the <see cref="ILogger{TCategoryName}"/> that records the outcome of each validation.
        /// </summary>
        private ILogger<ChangeValidator> Logger { get; }

        /// <summary>
        /// Gets the <see cref="ICoreDataServiceProvider"/> that resolves the core-data service of a data type.
        /// </summary>
        private ICoreDataServiceProvider ServiceProvider { get; }

        /// <summary>
        /// Validates every element a change creates or updates, with the core-data service of its metaclass, one <see cref="RulePhase"/> after the other.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the change.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, or the errors of every element together in the first phase that found any.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is <c>null</c>.</exception>
        public async Task<ErrorOr<Success>> ValidateAsync(IChangeContext context, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);

            List<(ICoreDataService Service, IElement Element)> elements =
            [
                .. context.Change.Select(version => version.Payload).OfType<IElement>().Select(element => (this.ServiceProvider.Resolve(element.GetType()), element))
            ];

            List<Error> errors = [];
            var lastPhase = RulePhase.Reference;

            foreach (var phase in Enum.GetValues<RulePhase>().TakeWhile(_ => errors.Count == 0))
            {
                lastPhase = phase;

                foreach (var (service, element) in elements)
                {
                    var outcome = await service.ValidateAsync(context, element, phase, cancellationToken);

                    if (outcome.IsError)
                    {
                        errors.AddRange(outcome.Errors);
                    }
                }
            }

            if (this.Logger.IsEnabled(LogLevel.Debug))
            {
                this.Logger.LogDebug("Validated {ElementCount} elements of a change of {VersionCount} versions up to the {RulePhase} rules, with {ErrorCount} errors",
                    elements.Count, context.Change.Count, lastPhase, errors.Count);
            }

            return errors.Count == 0 ? Result.Success : errors;
        }
    }
}
