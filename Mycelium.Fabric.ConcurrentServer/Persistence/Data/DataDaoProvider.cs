// ------------------------------------------------------------------------------------------------
//  <copyright file="DataDaoProvider.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Data
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Core;

    using SysML2.NET.Core;

    /// <summary>
    /// Implements the <see cref="IDataDaoProvider"/> over the <see cref="IElementDaoProvider"/> and the <see cref="IApiDataDao"/>s.
    /// </summary>
    public sealed class DataDaoProvider : IDataDaoProvider
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DataDaoProvider"/> class.
        /// </summary>
        /// <param name="elementDaoProvider">The <see cref="IElementDaoProvider"/> of the element metaclasses.</param>
        /// <param name="apiDataDaos">The <see cref="IApiDataDao"/> of each API data record.</param>
        /// <exception cref="ArgumentNullException"><paramref name="elementDaoProvider"/> or <paramref name="apiDataDaos"/> is <c>null</c>.</exception>
        public DataDaoProvider(IElementDaoProvider elementDaoProvider, IEnumerable<IApiDataDao> apiDataDaos)
        {
            ArgumentNullException.ThrowIfNull(apiDataDaos);

            this.ElementDaoProvider = elementDaoProvider ?? throw new ArgumentNullException(nameof(elementDaoProvider));
            this.ApiDataDaos = apiDataDaos.ToDictionary(dao => dao.ClassKind);
        }

        /// <summary>
        /// Gets the <see cref="IApiDataDao"/> of each API data record, by its kind.
        /// </summary>
        private Dictionary<ClassKind, IApiDataDao> ApiDataDaos { get; }

        /// <summary>
        /// Gets the <see cref="IElementDaoProvider"/> of the element metaclasses.
        /// </summary>
        private IElementDaoProvider ElementDaoProvider { get; }

        /// <summary>
        /// Gives the kinds of the data whose exact type is a given type.
        /// </summary>
        /// <param name="dataType">The type, such as <see cref="SysML2.NET.Common.IData"/>, an element interface or an API data record.</param>
        /// <returns>The <see cref="SysML2.NET.Core.ClassKind"/>s, in ascending order, none when no stored kind is of the type.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="dataType"/> is <c>null</c>.</exception>
        public IReadOnlyList<ClassKind> ClassKindsOf(Type dataType)
        {
            ArgumentNullException.ThrowIfNull(dataType);

            return
            [
                .. this.ElementDaoProvider.ClassKindsOf(dataType),
                .. this.ApiDataDaos.Values.Where(dao => dataType.IsAssignableFrom(dao.DataType)).Select(dao => dao.ClassKind).Order()
            ];
        }

        /// <summary>
        /// Resolves the data access object of the data a <c>class_kind</c> stands for.
        /// </summary>
        /// <param name="classKind">The <see cref="SysML2.NET.Core.ClassKind"/> of the data.</param>
        /// <returns>The <see cref="IDataDao"/> of the kind.</returns>
        /// <exception cref="ArgumentException"><paramref name="classKind"/> is no stored kind.</exception>
        public IDataDao Resolve(ClassKind classKind) =>
            this.ApiDataDaos.TryGetValue(classKind, out var dao) ? dao : this.ElementDaoProvider.Resolve(classKind);

        /// <summary>
        /// Resolves the data access object of the data of an exact type.
        /// </summary>
        /// <param name="dataType">The exact runtime type of the data.</param>
        /// <returns>The <see cref="IDataDao"/> of the type.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="dataType"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="dataType"/> is no stored type.</exception>
        public IDataDao Resolve(Type dataType)
        {
            ArgumentNullException.ThrowIfNull(dataType);

            IDataDao apiDataDao = this.ApiDataDaos.Values.FirstOrDefault(dao => dao.DataType == dataType);

            return apiDataDao ?? this.ElementDaoProvider.Resolve(dataType);
        }
    }
}
