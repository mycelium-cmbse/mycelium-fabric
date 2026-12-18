// ------------------------------------------------------------------------------------------------
//  <copyright file="StandardLibraryReader.cs" company="Starion Group S.A.">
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
    using System.Linq;
    using System.Xml;

    using Microsoft.Extensions.Logging;

    using Mycelium.SDK.Library;

    using SysML2.NET.Dal;
    using SysML2.NET.Extensions.Core.DTO.References;
    using SysML2.NET.Serializer.Xmi;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;
    using PocoElement = SysML2.NET.Core.POCO.Root.Elements.IElement;
    using PocoRelationship = SysML2.NET.Core.POCO.Root.Elements.IRelationship;

    /// <summary>
    /// Reads a release of the standard model libraries with the SysML2.NET <see cref="IModelLibraryLoader"/>, and gives each element to the library project
    /// whose folder holds its file: a top folder of the release, or a folder under <c>Domain Libraries</c>, named as the catalog entry of the project.
    /// </summary>
    public sealed class StandardLibraryReader : IStandardLibraryReader
    {
        /// <summary>
        /// The folder of the release that holds one folder per domain library.
        /// </summary>
        private const string DomainLibrariesFolder = "Domain Libraries";

        /// <summary>
        /// The XMI attribute that holds the identifier of an element.
        /// </summary>
        private const string ElementIdAttribute = "elementId";

        /// <summary>
        /// The search patterns of the KerML and SysML XMI files.
        /// </summary>
        private static readonly string[] LibraryFilePatterns = ["*.kermlx", "*.sysmlx"];

        /// <summary>
         /// The characters that separate the folders of a path.
        /// </summary>
        private static readonly char[] PathSeparators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

        /// <summary>
        /// Initializes a new instance of the <see cref="StandardLibraryReader"/> class.
        /// </summary>
        /// <param name="libraryLoader">The <see cref="IModelLibraryLoader"/> that reads the XMI files and resolves the references between them.</param>
        /// <param name="catalog">The <see cref="IStandardLibraryCatalog"/> of the library projects.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that records what a release holds.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public StandardLibraryReader(IModelLibraryLoader libraryLoader, IStandardLibraryCatalog catalog, ILogger<StandardLibraryReader> logger)
        {
            this.LibraryLoader = libraryLoader ?? throw new ArgumentNullException(nameof(libraryLoader));
            this.Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the <see cref="IStandardLibraryCatalog"/> of the library projects.
        /// </summary>
        private IStandardLibraryCatalog Catalog { get; }

        /// <summary>
        /// Gets the <see cref="IModelLibraryLoader"/> that reads the XMI files.
        /// </summary>
        private IModelLibraryLoader LibraryLoader { get; }

        /// <summary>
        /// Gets the <see cref="ILogger{TCategoryName}"/> that records what a release holds.
        /// </summary>
        private ILogger<StandardLibraryReader> Logger { get; }

        /// <summary>
        /// Reads the XMI files of a release folder and splits their elements between the standard library projects.
        /// </summary>
        /// <param name="releaseDirectory">The folder of the release, laid out as the <c>sysml.library.xmi</c> folder of the OMG release.</param>
        /// <returns>The content of each library project of the release, every project after the projects it uses.</returns>
        /// <exception cref="ArgumentException"><paramref name="releaseDirectory"/> is <c>null</c>, empty or white space.</exception>
        /// <exception cref="DirectoryNotFoundException"><paramref name="releaseDirectory"/> does not exist.</exception>
        /// <exception cref="InvalidDataException">
        /// A file lies outside every library folder or cannot be read, or two library projects reference each other.
        /// </exception>
        public IReadOnlyList<StandardLibraryContent> Read(string releaseDirectory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(releaseDirectory);

            if (!Directory.Exists(releaseDirectory))
            {
                throw new DirectoryNotFoundException($"The standard library release folder '{releaseDirectory}' does not exist.");
            }

            var projectByRootId = LibraryFilePatterns
                .SelectMany(pattern => Directory.EnumerateFiles(releaseDirectory, pattern, SearchOption.AllDirectories))
                .ToDictionary(ReadRootElementId, libraryFile => this.ProjectOf(releaseDirectory, libraryFile));

            var roots = this.LibraryLoader.Load(releaseDirectory).Where(root => projectByRootId.ContainsKey(root.Id)).ToList();

            if (roots.Count != projectByRootId.Count)
            {
                throw new InvalidDataException($"Only {roots.Count} of the {projectByRootId.Count} library files of '{releaseDirectory}' could be read.");
            }

            var elementsByProject = roots
                .SelectMany(root => OwnedClosure(root).Select(element => (Project: projectByRootId[root.Id], Element: element.ToDto())))
                .GroupBy(entry => entry.Project, entry => entry.Element)
                .ToDictionary(group => group.Key, IReadOnlyList<DtoElement> (group) => [.. group]);

            var contents = this.InDependencyOrder(elementsByProject);

            if (this.Logger.IsEnabled(LogLevel.Debug))
            {
                this.Logger.LogDebug("Read {ElementCount} elements of {LibraryCount} standard libraries from release {Release}",
                    contents.Sum(content => content.Elements.Count), contents.Count, Path.GetFileName(releaseDirectory));
            }

            return contents;
        }

        /// <summary>
        /// Gives an element and every element it owns, directly or indirectly.
        /// </summary>
        /// <param name="root">The element at the top of the ownership tree.</param>
        /// <returns>The elements of the ownership tree of <paramref name="root"/>, <paramref name="root"/> included.</returns>
        private static IEnumerable<PocoElement> OwnedClosure(PocoElement root)
        {
            var pending = new Stack<PocoElement>([root]);

            while (pending.TryPop(out var element))
            {
                yield return element;

                IEnumerable<PocoElement> ownedRelatedElements = element is PocoRelationship relationship ? relationship.OwnedRelatedElement : [];

                foreach (var owned in element.OwnedRelationship.Concat(ownedRelatedElements))
                {
                    pending.Push(owned);
                }
            }
        }

        /// <summary>
        /// Reads the identifier of the root namespace of an XMI file.
        /// </summary>
        /// <param name="libraryFile">The path of the file.</param>
        /// <returns>The <c>elementId</c> of the root element of the file.</returns>
        /// <exception cref="InvalidDataException">The root element has no <c>elementId</c>.</exception>
        private static Guid ReadRootElementId(string libraryFile)
        {
            using var reader = XmlReader.Create(libraryFile);
            reader.MoveToContent();

            return Guid.Parse(reader.GetAttribute(ElementIdAttribute) ?? throw new InvalidDataException($"The root element of '{libraryFile}' has no {ElementIdAttribute}."));
        }

        /// <summary>
        /// Orders the library projects so that each comes after the projects holding the elements it references.
        /// </summary>
        /// <param name="elementsByProject">The elements of the release, by library project.</param>
        /// <returns>The content of each library project, in dependency order, ties kept in catalog order.</returns>
        /// <exception cref="InvalidDataException">Two library projects reference each other, directly or indirectly.</exception>
        private List<StandardLibraryContent> InDependencyOrder(Dictionary<StandardLibraryProject, IReadOnlyList<DtoElement>> elementsByProject)
        {
            var projectByElementId = elementsByProject
                .SelectMany(pair => pair.Value.Select(element => (ElementId: element.Id, Project: pair.Key)))
                .ToDictionary(entry => entry.ElementId, entry => entry.Project);

            var pending = this.Catalog.Projects.Where(elementsByProject.ContainsKey).ToList();

            var usedByProject = pending.ToDictionary(project => project, project => pending
                .Intersect(elementsByProject[project]
                    .SelectMany(element => element.GetStoredReferences())
                    .Select(reference => projectByElementId.GetValueOrDefault(reference.Target))
                    .Where(used => used != null && used != project))
                .ToList());

            List<StandardLibraryContent> ordered = [];
            HashSet<StandardLibraryProject> placed = [];

            while (pending.Count != 0)
            {
                var ready = pending.Where(project => usedByProject[project].TrueForAll(placed.Contains)).ToList();

                if (ready.Count == 0)
                {
                    throw new InvalidDataException($"The standard libraries {string.Join(", ", pending.Select(project => project.Name))} reference each other.");
                }

                ordered.AddRange(ready.Select(project => new StandardLibraryContent(project, elementsByProject[project], usedByProject[project])));
                placed.UnionWith(ready);
                pending.RemoveAll(placed.Contains);
            }

            return ordered;
        }

        /// <summary>
        /// Gives the library project whose folder holds an XMI file.
        /// </summary>
        /// <param name="releaseDirectory">The folder of the release.</param>
        /// <param name="libraryFile">The path of the file.</param>
        /// <returns>The <see cref="StandardLibraryProject"/> named as the library folder of the file.</returns>
        /// <exception cref="InvalidDataException">The file lies outside every library folder.</exception>
        private StandardLibraryProject ProjectOf(string releaseDirectory, string libraryFile)
        {
            var relativePath = Path.GetRelativePath(releaseDirectory, libraryFile);
            var folders = relativePath.Split(PathSeparators)[..^1];
            var libraryName = folders is [DomainLibrariesFolder, var domainLibrary, ..] ? domainLibrary : folders.FirstOrDefault();

            return this.Catalog.Projects.FirstOrDefault(project => project.Name == libraryName)
                   ?? throw new InvalidDataException($"The library file '{relativePath}' lies outside the folder of every standard library.");
        }
    }
}
