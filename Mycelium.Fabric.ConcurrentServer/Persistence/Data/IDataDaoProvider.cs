// ------------------------------------------------------------------------------------------------
//  <copyright file="IDataDaoProvider.cs" company="Starion Group S.A.">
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

    using SysML2.NET.Common;
    using SysML2.NET.Core;

    /// <summary>
    /// Provides the <see cref="IDataDao"/> of any kind of <see cref="IData"/>: an element metaclass or an API data record.
    /// </summary>
    public interface IDataDaoProvider
    {
        /// <summary>
        /// Gives the kinds of the data whose exact type is a given type.
        /// </summary>
        /// <param name="dataType">The type, such as <see cref="IData"/>, an element interface or an API data record.</param>
        /// <returns>The <see cref="SysML2.NET.Core.ClassKind"/>s, in ascending order, none when no stored kind is of the type.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="dataType"/> is <c>null</c>.</exception>
        IReadOnlyList<ClassKind> ClassKindsOf(Type dataType);

        /// <summary>
        /// Resolves the data access object of the data a <c>class_kind</c> stands for.
        /// </summary>
        /// <param name="classKind">The <see cref="SysML2.NET.Core.ClassKind"/> of the data.</param>
        /// <returns>The <see cref="IDataDao"/> of the kind.</returns>
        /// <exception cref="ArgumentException"><paramref name="classKind"/> is no stored kind.</exception>
        IDataDao Resolve(ClassKind classKind);

        /// <summary>
        /// Resolves the data access object of the data of an exact type.
        /// </summary>
        /// <param name="dataType">The exact runtime type of the data.</param>
        /// <returns>The <see cref="IDataDao"/> of the type.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="dataType"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="dataType"/> is no stored type.</exception>
        IDataDao Resolve(Type dataType);
    }
}
