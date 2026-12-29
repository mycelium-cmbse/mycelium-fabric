// ------------------------------------------------------------------------------------------------
//  <copyright file="RootNamespaceRule.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Rules
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;

    /// <summary>
    /// Verifies that an element the change creates or moves without owner is a namespace.
    /// </summary>
    /// <remarks>
    /// KerML 1.0 §10.1: a project is a set of root namespaces with all the elements in their ownership trees. An element whose owner the change
    /// leaves as it was is not judged, so that data committed before the rule stays editable.
    /// </remarks>
    public class RootNamespaceRule : IElementRule<IElement>
    {
        /// <summary>
        /// Gets the <see cref="RulePhase"/> the rule runs in.
        /// </summary>
        public RulePhase Phase => RulePhase.Constraint;

        /// <summary>
        /// Validates that an element the change creates or moves has an owner, unless it is a namespace.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the change.</param>
        /// <param name="element">The element.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Success, <see cref="OwnershipError.RootCode"/> when the element is a root other than a namespace, or the errors of the read.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="element"/> is <c>null</c>.</exception>
        public async Task<ErrorOr<Success>> ValidateAsync(IChangeContext context, IElement element, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(element);

            if (element is INamespace || Ownership.All.Any(ownership => ownership.GetOwner(element) != null))
            {
                return Result.Success;
            }

            var read = await context.PreviousState.ReadAsync([element.Id], cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            return Ownership.ChangesOwner(context.PreviousState.Find(element.Id)?.Payload as IElement, element)
                ? Error.Validation(OwnershipError.RootCode,
                    $"The change leaves the {element.GetType().Name} {element.Id} without owner, while only a namespace can be a root (KerML §10.1).")
                : Result.Success;
        }
    }
}
