// ------------------------------------------------------------------------------------------------
//  <copyright file="StandardLibraryReaderTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Library
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Xml.Linq;

    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Library;
    using Mycelium.SDK.Library;

    using SysML2.NET.Core.DTO.Core.Classifiers;
    using SysML2.NET.Core.POCO.Root.Namespaces;
    using SysML2.NET.Serializer.Xmi;

    [TestFixture]
    public class StandardLibraryReaderTestFixture
    {
        private const string Release = "2099-01";

        private static readonly Guid AnythingId = Guid.Parse("00000000-0000-4000-8000-000000000105");

        private static readonly string ReleasesDirectory = Path.Combine(AppContext.BaseDirectory, "Library", "Xmi");

        private StandardLibraryCatalog catalog;

        private FakeLogger<StandardLibraryReader> logger;

        private string scratchDirectory;

        [SetUp]
        public void SetUp()
        {
            this.catalog = new StandardLibraryCatalog();
            this.logger = new FakeLogger<StandardLibraryReader>();
            this.logger.ControlLevel(LogLevel.Debug, true);
            this.scratchDirectory = Directory.CreateTempSubdirectory().FullName;
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(this.scratchDirectory, true);
        }

        [Test]
        public void VerifyRead()
        {
            var releaseDirectory = Path.Combine(ReleasesDirectory, Release);
            var loader = new Mock<IModelLibraryLoader>();
            var mockedReader = new StandardLibraryReader(loader.Object, this.catalog, this.logger);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => mockedReader.Read(" "), Throws.TypeOf<ArgumentException>());
                Assert.That(() => mockedReader.Read(Path.Combine(this.scratchDirectory, "absent")), Throws.TypeOf<DirectoryNotFoundException>());
            }

            var kernelFile = Directory.EnumerateFiles(Path.Combine(releaseDirectory, StandardLibraryNames.KernelLibraries), "Base.kermlx", SearchOption.AllDirectories).Single();

            var misplacedDirectory = Directory.CreateDirectory(Path.Combine(this.scratchDirectory, "misplaced")).FullName;
            File.Copy(kernelFile, Path.Combine(misplacedDirectory, "Base.kermlx"));

            Assert.That(() => mockedReader.Read(misplacedDirectory), Throws.TypeOf<InvalidDataException>().With.Message.Contains("outside the folder of every standard library"));

            var unreadableDirectory = Directory.CreateDirectory(Path.Combine(this.scratchDirectory, "unreadable", StandardLibraryNames.KernelLibraries)).Parent!.FullName;
            File.Copy(kernelFile, Path.Combine(unreadableDirectory, StandardLibraryNames.KernelLibraries, "Base.kermlx"));
            loader.Setup(libraryLoader => libraryLoader.Load(unreadableDirectory)).Returns(Array.Empty<INamespace>());

            Assert.That(() => mockedReader.Read(unreadableDirectory), Throws.TypeOf<InvalidDataException>().With.Message.Contains("Only 0 of the 1 library files"));

            using var loaderLogProvider = new FakeLoggerProvider();
            using var loaderLoggerFactory = LoggerFactory.Create(builder => builder.AddProvider(loaderLogProvider));
            var reader = new StandardLibraryReader(new ModelLibraryLoader(loaderLoggerFactory), this.catalog, this.logger);

            Assert.That(() => reader.Read(Path.Combine(ReleasesDirectory, "cyclic")),
                Throws.TypeOf<InvalidDataException>().With.Message.Contains($"{StandardLibraryNames.Geometry}, {StandardLibraryNames.Metadata} reference each other"));

            var contents = reader.Read(releaseDirectory);

            var expectedElementCount = Directory.EnumerateFiles(releaseDirectory, "*.*mlx", SearchOption.AllDirectories)
                .Sum(libraryFile => XDocument.Load(libraryFile).Descendants().Count(element => element.Attribute("elementId") != null));

            var kernelLibraries = this.catalog.GetProject(StandardLibraryNames.KernelLibraries);
            var systemsLibrary = this.catalog.GetProject(StandardLibraryNames.SystemsLibrary);
            var geometry = this.catalog.GetProject(StandardLibraryNames.Geometry);
            var elementIds = contents.SelectMany(content => content.Elements).Select(element => element.Id).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(contents.Select(content => content.Project), Is.EqualTo([kernelLibraries, systemsLibrary, geometry]));
                Assert.That(contents.Select(content => content.UsedProjects), Is.EqualTo([Array.Empty<StandardLibraryProject>(), [kernelLibraries], [systemsLibrary]]));
                Assert.That(elementIds, Has.Count.EqualTo(expectedElementCount));
                Assert.That(elementIds, Is.Unique);
                Assert.That(contents[0].Elements.OfType<Classifier>().Single(classifier => classifier.Id == AnythingId).DeclaredName, Is.EqualTo("Anything"));
                Assert.That(loaderLogProvider.Collector.GetSnapshot().Where(record => record.Level >= LogLevel.Warning).Select(record => record.Message), Is.Empty);
            }

            Assert.That(this.logger.LatestRecord.Message, Does.Contain($"Read {expectedElementCount} elements of 3 standard libraries from release {Release}"));
        }
    }
}
