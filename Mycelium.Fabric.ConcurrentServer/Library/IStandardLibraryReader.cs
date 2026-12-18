// ------------------------------------------------------------------------------------------------
//  <copyright file="IStandardLibraryReader.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Library
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Reads a release of the SysML v2 and KerML standard model libraries, in XMI, as the content of each standard library project.
    /// </summary>
    public interface IStandardLibraryReader
    {
        /// <summary>
        /// Reads the XMI files of a release folder and splits their elements between the standard library projects.
        /// </summary>
        /// <param name="releaseDirectory">The folder of the release, laid out as the <c>sysml.library.xmi</c> folder of the OMG release.</param>
        /// <returns>The content of each library project of the release, every project after the projects it uses.</returns>
        /// <exception cref="ArgumentException"><paramref name="releaseDirectory"/> is <c>null</c>, empty or white space.</exception>
        /// <exception cref="DirectoryNotFoundException"><paramref name="releaseDirectory"/> does not exist.</exception>
        /// <exception cref="InvalidDataException">A file lies outside every library folder, or two library projects reference each other.</exception>
        IReadOnlyList<StandardLibraryContent> Read(string releaseDirectory);
    }
}
