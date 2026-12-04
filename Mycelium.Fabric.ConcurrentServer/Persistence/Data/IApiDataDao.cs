// ------------------------------------------------------------------------------------------------
//  <copyright file="IApiDataDao.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Data
{
    /// <summary>
    /// Defines the <see cref="IDataDao"/> of one of the API data records that realize <c>Data</c> besides <c>Element</c>.
    /// </summary>
    /// <remarks>
    /// Systems Modeling API and Services 1.0 §7.1.2 names <c>ExternalData</c>, <c>ExternalRelationship</c> and <c>ProjectUsage</c>; the
    /// schema stores them in the class kinds at or above 1000.
    /// </remarks>
    public interface IApiDataDao : IDataDao
    {
    }
}
