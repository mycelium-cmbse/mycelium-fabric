// ------------------------------------------------------------------------------------------------
//  <copyright file="IReferenceCatalog.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Persistence.Head;

    using SysML2.NET.Common;
    using SysML2.NET.Core;

    /// <summary>
    /// Reads the composite owner and the references of a payload from the metamodel, for the head graph of a branch.
    /// </summary>
    public interface IReferenceCatalog
    {
        /// <summary>
        /// Gives the concrete metaclasses that are the named metaclass or specialize it.
        /// </summary>
        /// <param name="metaclassName">The name of the metaclass, as the <c>@type</c> of an element carries it.</param>
        /// <returns>The <see cref="ClassKind"/>s of the concrete metaclasses.</returns>
        /// <exception cref="ArgumentException"><paramref name="metaclassName"/> names no metaclass the catalog knows.</exception>
        IReadOnlySet<ClassKind> ConcreteKindsOf(string metaclassName);

        /// <summary>
        /// Describes a payload as its row in the head graph: its metaclass, its owner, whether it is a relationship or an end feature and its stored
        /// non-composite references.
        /// </summary>
        /// <param name="data">The payload.</param>
        /// <param name="versionId">The identifier of the version that carries the payload.</param>
        /// <returns>The <see cref="HeadElement"/>, without owner nor references when the payload is not an element.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
        HeadElement Describe(IData data, Guid versionId);

        /// <summary>
        /// Copies a payload without any reference to deleted data, a single-valued one becoming empty and a multi-valued one losing the deleted entries.
        /// </summary>
        /// <param name="data">The payload, left unchanged.</param>
        /// <param name="deletedIds">The identifiers of the deleted data identities.</param>
        /// <returns>The copy of an element, or the payload itself when it is an API record, whose references are all relationship ends.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="deletedIds"/> is <c>null</c>.</exception>
        IData WithoutReferencesTo(IData data, ISet<Guid> deletedIds);
    }
}
