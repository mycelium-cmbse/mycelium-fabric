// ------------------------------------------------------------------------------------------------
//  <copyright file="StandardLibraryContent.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Library
{
    using System.Collections.Generic;

    using Mycelium.SDK.Library;

    using SysML2.NET.Core.DTO.Root.Elements;

    /// <summary>
    /// The content of one standard library project in a release: its elements and the library projects they reference.
    /// </summary>
    /// <param name="Project">The <see cref="StandardLibraryProject"/> that holds the content.</param>
    /// <param name="Elements">The elements of the library, without derived properties.</param>
    /// <param name="UsedProjects">The other library projects that hold an element the library references.</param>
    public sealed record StandardLibraryContent(StandardLibraryProject Project, IReadOnlyList<IElement> Elements, IReadOnlyList<StandardLibraryProject> UsedProjects);
}
