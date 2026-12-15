// ------------------------------------------------------------------------------------------------
//  <copyright file="OwnershipCoherenceEffect.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Effects
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Extensions.Core.DTO;
    using SysML2.NET.PIM;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Keeps both ends of each ownership of a requested element in agreement: data an owner lists moves under it, and an owner and owned data the request
    /// both versions must name each other.
    /// </summary>
    /// <remarks>
    /// KerML §8.3.2.1 makes each ownership one association, whose two ends the request may set from either side. The server cannot tell a move from a list
    /// the client has not refreshed, so a stale list moves back data moved elsewhere since, as a stale version of the owned data does.
    /// </remarks>
    public class OwnershipCoherenceEffect : IElementEffect<IElement>
    {
        /// <summary>
        /// The code of the error of a request whose owners and owned data disagree.
        /// </summary>
        public const string DisagreementCode = "change.ownership.disagreement";

        /// <summary>
        /// Gets the <see cref="EffectPhase"/> the effect runs in.
        /// </summary>
        public EffectPhase Phase => EffectPhase.Request;

        /// <summary>
        /// Computes the versions that move under a requested element the data it lists and that names another owner.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the request.</param>
        /// <param name="element">The element.</param>
        /// <param name="changeType">The <see cref="ChangeType"/> of the element in the change.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The versions of the moved data, none for a deletion, or a <see cref="ErrorType.Validation"/> error per disagreement of the request.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="element"/> is <c>null</c>.</exception>
        public async Task<ErrorOr<IReadOnlyList<DataVersion>>> ComputeAsync(IChangeContext context, IElement element, ChangeType changeType,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(element);

            if (changeType == ChangeType.DELETED)
            {
                return await ErrorOrFactory.FromAsync<IReadOnlyList<DataVersion>>(Array.Empty<DataVersion>());
            }

            List<(Guid OwnedId, Ownership Ownership)> listed =
            [
                .. Ownership.All.SelectMany(ownership => (ownership.GetOwned(element) ?? []).Distinct().Select(ownedId => (ownedId, ownership)))
            ];

            var read = await context.PreviousState.ReadAsync([.. listed.Select(claim => claim.OwnedId).Where(ownedId => context.FindChanged(ownedId) == null).Distinct()],
                cancellationToken);

            if (read.IsError)
            {
                return read.Errors;
            }

            List<(Guid OwnedId, Ownership Ownership, IElement Owned)> unversioned =
            [
                .. listed.Where(claim => context.FindChanged(claim.OwnedId) == null)
                    .Select(claim => (claim.OwnedId, claim.Ownership, Owned: context.PreviousState.Find(claim.OwnedId)?.Payload as IElement))
                    .Where(claim => claim.Owned != null)
            ];

            var moves = unversioned.Where(claim => claim.Ownership.CanBeOwned(claim.Owned) && claim.Ownership.GetOwner(claim.Owned) != element.Id)
                .GroupBy(claim => claim.OwnedId)
                .ToList();

            List<Error> errors =
            [
                .. Unlisted(context, element),
                .. Contradicted(context, element, listed),
                .. unversioned.Where(claim => !claim.Ownership.CanBeOwned(claim.Owned)).Select(claim => Error.Validation(DisagreementCode,
                    $"{element.Id} lists {claim.OwnedId} in its {claim.Ownership.OwnedName}, but a {claim.Owned.GetType().Name} has no {claim.Ownership.OwnerName}.")),
                .. moves.Where(move => ClaimCount(context, move.Key) > 1).Select(move => Error.Validation(DisagreementCode,
                    $"{element.Id} lists {move.Key} as owned data, which another element of the change lists as well without the change versioning {move.Key}."))
            ];

            if (errors.Count > 0)
            {
                return errors;
            }

            return await ErrorOrFactory.FromAsync<IReadOnlyList<DataVersion>>(
                [.. moves.Select(move => Moved(move.First().Owned, element.Id, move.Select(claim => claim.Ownership)))]);
        }

        /// <summary>
        /// Counts the lists of the elements of a change that hold data.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the request.</param>
        /// <param name="ownedId">The identifier of the data.</param>
        /// <returns>The number of <c>ownedRelationship</c> and <c>ownedRelatedElement</c> lists of the change that hold the data.</returns>
        private static int ClaimCount(IChangeContext context, Guid ownedId)
        {
            return context.Change.Select(version => version.Payload)
                .OfType<IElement>()
                .Sum(owner => Ownership.All.Count(ownership => ownership.GetOwned(owner)?.Contains(ownedId) == true));
        }

        /// <summary>
        /// Gives an error for each data an element lists that the change versions with another owner.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the request.</param>
        /// <param name="element">The element.</param>
        /// <param name="listed">The data the element lists, with the ownership that lists it.</param>
        /// <returns>The errors, none when every versioned data the element lists names it as its owner.</returns>
        private static IEnumerable<Error> Contradicted(IChangeContext context, IElement element, IEnumerable<(Guid OwnedId, Ownership Ownership)> listed)
        {
            return listed.Select(claim => (claim.OwnedId, claim.Ownership, Owned: context.FindChanged(claim.OwnedId)?.Payload as IElement))
                .Where(claim => claim.Owned != null && claim.Ownership.GetOwner(claim.Owned) != element.Id)
                .Select(claim => Error.Validation(DisagreementCode,
                    $"{element.Id} lists {claim.OwnedId} in its {claim.Ownership.OwnedName}, whose {claim.Ownership.OwnerName} in the change is "
                    + $"{claim.Ownership.GetOwner(claim.Owned)?.ToString() ?? "empty"}."));
        }

        /// <summary>
        /// Copies data with an element as its owner in the given ownerships.
        /// </summary>
        /// <param name="owned">The data at the previous commits, left unchanged.</param>
        /// <param name="ownerId">The identifier of the element.</param>
        /// <param name="ownerships">The ownerships the element lists the data in.</param>
        /// <returns>The <see cref="DataVersion"/> of the moved data.</returns>
        private static DataVersion Moved(IElement owned, Guid ownerId, IEnumerable<Ownership> ownerships)
        {
            var moved = owned.Clone();

            foreach (var ownership in ownerships)
            {
                ownership.SetOwner(moved, ownerId);
            }

            return new DataVersion { Payload = moved };
        }

        /// <summary>
        /// Gives an error for each owner of an element that the change versions without listing the element.
        /// </summary>
        /// <param name="context">The <see cref="IChangeContext"/> of the request.</param>
        /// <param name="element">The element.</param>
        /// <returns>The errors, none when every versioned owner of the element lists it.</returns>
        private static IEnumerable<Error> Unlisted(IChangeContext context, IElement element)
        {
            return Ownership.All.Select(ownership => (Ownership: ownership, OwnerId: ownership.GetOwner(element)))
                .Where(named => named.OwnerId.HasValue
                                && context.FindChanged(named.OwnerId.Value)?.Payload is IElement owner
                                && named.Ownership.GetOwned(owner) is { } owned
                                && !owned.Contains(element.Id))
                .Select(named => Error.Validation(DisagreementCode,
                    $"{element.Id} names {named.OwnerId} as its {named.Ownership.OwnerName}, whose {named.Ownership.OwnedName} in the change does not list it."));
        }
    }
}
