// ------------------------------------------------------------------------------------------------
//  <copyright file="CascadeCleanupKinds.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Head
{
    using System.Collections.Generic;

    using SysML2.NET.Core;

    /// <summary>
    /// The concrete metaclasses the clean-up of a cascade tells apart, each set holding every concrete kind of the metaclass it is named after.
    /// </summary>
    /// <param name="Connectors">The kinds of <c>Connector</c>, whose ends relate features through a <c>ReferenceSubsetting</c>.</param>
    /// <param name="Associations">The kinds of <c>Association</c>, whose ends relate types through a <c>FeatureTyping</c>.</param>
    /// <param name="ReferenceSubsettings">The kinds of <c>ReferenceSubsetting</c>.</param>
    /// <param name="Typings">The kinds of <c>FeatureTyping</c>.</param>
    /// <param name="Chainings">The kinds of <c>FeatureChaining</c>.</param>
    /// <param name="Specializations">The kinds of <c>Specialization</c> and of <c>Conjugation</c>, through which a type inherits its ends.</param>
    public sealed record CascadeCleanupKinds(IReadOnlySet<ClassKind> Connectors, IReadOnlySet<ClassKind> Associations, IReadOnlySet<ClassKind> ReferenceSubsettings,
        IReadOnlySet<ClassKind> Typings, IReadOnlySet<ClassKind> Chainings, IReadOnlySet<ClassKind> Specializations);
}
