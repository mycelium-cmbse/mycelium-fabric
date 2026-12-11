// ------------------------------------------------------------------------------------------------
//  <copyright file="PreviousStateMocks.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Services;

    using SysML2.NET.PIM.DTO;

    public static class PreviousStateMocks
    {
        public static Mock<IPreviousState> Of(IReadOnlyDictionary<Guid, DataVersion> versions)
        {
            var readIds = versions.Keys.ToHashSet();
            var previousState = new Mock<IPreviousState>();

            previousState.Setup(state => state.Find(It.IsAny<Guid>()))
                .Returns((Guid identityId) => readIds.Contains(identityId) ? versions.GetValueOrDefault(identityId) : throw Unread(identityId));

            previousState.Setup(state => state.Contains(It.IsAny<Guid>()))
                .Returns((Guid identityId) => readIds.Contains(identityId) ? versions.ContainsKey(identityId) : throw Unread(identityId));

            previousState.Setup(state => state.ProjectUsages).Returns([.. versions.Values.Where(version => version.Payload is ProjectUsage)]);

            previousState.Setup(state => state.ReadAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
                .Callback((IReadOnlyCollection<Guid> identityIds, CancellationToken _) => readIds.UnionWith(identityIds))
                .ReturnsAsync(Result.Success);

            return previousState;
        }

        private static InvalidOperationException Unread(Guid identityId) => new($"The previous state of the data {identityId} is used before it is read.");
    }
}
