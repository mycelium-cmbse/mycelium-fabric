// ------------------------------------------------------------------------------------------------
//  <copyright file="InMemoryModelProviderTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Tests.Services
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using ModelContextProtocol;

    using Moq;

    using Mycelium.Fabric.Mcp.Changes;
    using Mycelium.Fabric.Mcp.Services;
    using Mycelium.Fabric.Mcp.Tests.TestHelpers;

    using SysML2.NET.Core.POCO.Core.Features;
    using SysML2.NET.Core.POCO.Root.Namespaces;
    using SysML2.NET.PSM.DTO;
    using SysML2.NET.Serializer.Json;

    using DtoAttributeUsage = SysML2.NET.Core.DTO.Systems.Attributes.AttributeUsage;
    using DtoDocumentation = SysML2.NET.Core.DTO.Root.Annotations.Documentation;
    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;
    using DtoFeatureMembership = SysML2.NET.Core.DTO.Core.Types.FeatureMembership;
    using DtoFeatureTyping = SysML2.NET.Core.DTO.Core.Features.FeatureTyping;
    using DtoNamespace = SysML2.NET.Core.DTO.Root.Namespaces.Namespace;
    using DtoOwningMembership = SysML2.NET.Core.DTO.Root.Namespaces.OwningMembership;
    using DtoPartUsage = SysML2.NET.Core.DTO.Systems.Parts.PartUsage;
    using DtoReferenceUsage = SysML2.NET.Core.DTO.Systems.DefinitionAndUsage.ReferenceUsage;
    using DtoRelationship = SysML2.NET.Core.DTO.Root.Elements.IRelationship;
    using DtoSubjectMembership = SysML2.NET.Core.DTO.Systems.Requirements.SubjectMembership;
    using Error = ErrorOr.Error;

    /// <summary>
    /// Suite of tests for the <see cref="InMemoryModelProvider"/> class.
    /// </summary>
    [TestFixture]
    public class InMemoryModelProviderTestFixture
    {
        private static readonly string[] SatelliteRequirementIds = ["REQ-SYS-001", "REQ-SYS-002", "REQ-SYS-003", "REQ-SYS-004", "REQ-SYS-005", "REQ-SYS-006"];

        private static readonly string[] MassValueQualifiedNames = ["ISQBase::MassValue"];

        /// <summary>
        /// The <c>Id</c> of the <c>payloadSubsystem</c> part in <c>Satellite.json</c>.
        /// </summary>
        private static readonly Guid PayloadSubsystemId = Guid.Parse("95a8c184-a12e-1125-c0ee-bbe7a025de5b");

        /// <summary>
        /// The <c>Id</c> of the <c>camera</c> part in <c>Satellite.json</c>.
        /// </summary>
        private static readonly Guid CameraId = Guid.Parse("558a0ae4-8585-66a3-9bc6-52322650941c");

        /// <summary>
        /// The <c>Id</c> of the <c>aocsSubsystem</c> part in <c>Satellite.json</c>.
        /// </summary>
        private static readonly Guid AocsSubsystemId = Guid.Parse("aed7ac47-7926-ea14-6637-ac50ef557797");

        private string dataDirectory;

        private Uri satelliteModelPath;

        private Uri emptyModelPath;

        private Mock<IModelChangeApplier> changeApplier;

        private InMemoryModelProvider modelProvider;

        [SetUp]
        public void SetUp()
        {
            this.dataDirectory = Path.Combine(TestContext.CurrentContext.TestDirectory, "Data");
            this.satelliteModelPath = new Uri(Path.Combine(this.dataDirectory, "Satellite.json"));
            this.emptyModelPath = new Uri(Path.Combine(this.dataDirectory, "Empty.json"));

            this.changeApplier = new Mock<IModelChangeApplier>();
            this.modelProvider = new InMemoryModelProvider(this.changeApplier.Object, new DeSerializer(), StandardLibraryHelper.Empty);
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new InMemoryModelProvider(null, new DeSerializer(), StandardLibraryHelper.Empty), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new InMemoryModelProvider(this.changeApplier.Object, null, StandardLibraryHelper.Empty), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new InMemoryModelProvider(this.changeApplier.Object, new DeSerializer(), null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new InMemoryModelProvider(this.changeApplier.Object, new DeSerializer(), StandardLibraryHelper.Empty, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(this.modelProvider.Elements, Has.Count.EqualTo(0));
                Assert.That(this.modelProvider.RootElements, Has.Count.EqualTo(0));
                Assert.That(this.modelProvider.ElementDtos, Has.Count.EqualTo(0));
                Assert.That(this.modelProvider.GetElementById(PayloadSubsystemId), Is.Null);
            }
        }

        [Test]
        public void VerifyLoadModel()
        {
            var missingModelPath = new Uri(Path.Combine(this.dataDirectory, "Missing.json"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.modelProvider.LoadModel(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.modelProvider.LoadModel(new Uri("Satellite.json", UriKind.Relative)), Throws.TypeOf<ArgumentException>());
                Assert.That(() => this.modelProvider.LoadModel(new Uri("https://example.com/Satellite.json")), Throws.TypeOf<ArgumentException>());
                Assert.That(() => this.modelProvider.LoadModel(missingModelPath), Throws.TypeOf<FileNotFoundException>());
                Assert.That(() => this.modelProvider.LoadModel(this.satelliteModelPath), Throws.Nothing);
            }
        }

        [Test]
        public async Task VerifyRefresh()
        {
            var firstCommitId = Guid.NewGuid();
            var secondCommitId = Guid.NewGuid();
            var secondDtos = ModelDtoHelper.ReadSatelliteDtos();
            var sparesPackage = ModelDtoHelper.AddPackage(secondDtos, "Spares");

            var serverProject = new Mock<IServerProject>();

            serverProject.SetupSequence(project => project.GetHeadCommitIdAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(firstCommitId)
                .ReturnsAsync(firstCommitId)
                .ReturnsAsync(secondCommitId)
                .ReturnsAsync(Guid.Empty);

            serverProject.Setup(project => project.GetElementsAsync(firstCommitId, It.IsAny<CancellationToken>())).ReturnsAsync(ModelDtoHelper.ReadSatelliteDtos());
            serverProject.Setup(project => project.GetElementsAsync(secondCommitId, It.IsAny<CancellationToken>())).ReturnsAsync(secondDtos);

            var modelProvider = new InMemoryModelProvider(this.changeApplier.Object, new DeSerializer(), StandardLibraryHelper.Empty, serverProject.Object);

            await modelProvider.RefreshAsync(CancellationToken.None);
            var firstModel = modelProvider.Elements;

            await modelProvider.RefreshAsync(CancellationToken.None);
            var modelOfSameHead = modelProvider.Elements;

            await modelProvider.RefreshAsync(CancellationToken.None);
            var secondModel = modelProvider.Elements;
            var readSparesPackage = modelProvider.GetElementById(sparesPackage.Id);

            await modelProvider.RefreshAsync(CancellationToken.None);

            // A model loaded from a file is not read again.
            await this.modelProvider.RefreshAsync(CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(firstModel, Has.Count.EqualTo(548));
                Assert.That(modelOfSameHead, Is.SameAs(firstModel));
                Assert.That(secondModel, Has.Count.EqualTo(secondDtos.Count));
                Assert.That(readSparesPackage, Is.Not.Null);
                Assert.That(modelProvider.Elements, Is.Empty);
                Assert.That(this.modelProvider.Elements, Is.Empty);
                serverProject.Verify(project => project.GetElementsAsync(firstCommitId, It.IsAny<CancellationToken>()), Times.Once);
                serverProject.Verify(project => project.GetElementsAsync(Guid.Empty, It.IsAny<CancellationToken>()), Times.Never);
            }
        }

        [Test]
        public async Task VerifyRefreshKeepsNewerModel()
        {
            var commitId = Guid.NewGuid();
            var pendingElements = new TaskCompletionSource<IReadOnlyList<DtoElement>>();
            var serverProject = new Mock<IServerProject>();

            serverProject.SetupSequence(project => project.GetHeadCommitIdAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(commitId)
                .ThrowsAsync(new McpException("The server cannot be reached."));

            serverProject.Setup(project => project.GetElementsAsync(commitId, It.IsAny<CancellationToken>())).Returns(pendingElements.Task);

            var modelProvider = new InMemoryModelProvider(this.changeApplier.Object, new DeSerializer(), StandardLibraryHelper.Empty, serverProject.Object);

            // The model is replaced while the elements of the head are read: the reading must not overwrite it.
            var refresh = modelProvider.RefreshAsync(CancellationToken.None);
            modelProvider.LoadModel(this.satelliteModelPath);
            var loadedModel = modelProvider.Elements;
            pendingElements.SetResult([]);
            await refresh;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(modelProvider.Elements, Is.SameAs(loadedModel));
                Assert.That(() => modelProvider.RefreshAsync(CancellationToken.None), Throws.TypeOf<McpException>());
                Assert.That(modelProvider.Elements, Is.SameAs(loadedModel));
            }
        }

        [Test]
        public void VerifyElements()
        {
            this.modelProvider.LoadModel(this.satelliteModelPath);

            Assert.That(this.modelProvider.Elements, Has.Count.EqualTo(548));

            this.modelProvider.LoadModel(this.emptyModelPath);

            Assert.That(this.modelProvider.Elements, Has.Count.EqualTo(0));

            // An attribute of the model typed by a quantity of the standard library: the type is resolved, but the elements
            // of the library are not elements of the model.
            var (libraryTypedModel, attributeId) = CreateLibraryTypedModel();
            var attribute = (IFeature)libraryTypedModel.GetElementById(attributeId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(libraryTypedModel.Elements, Has.Count.EqualTo(libraryTypedModel.ElementDtos.Count));
                Assert.That(libraryTypedModel.Elements.Select(element => element.Id), Does.Not.Contain(StandardLibraryHelper.RefinementId));
                Assert.That(libraryTypedModel.RootElements, Has.Count.EqualTo(1));
                Assert.That(attribute.type.Select(type => type.qualifiedName), Is.EqualTo(MassValueQualifiedNames));
            }
        }

        [Test]
        public void VerifyGetRequirementIds()
        {
            Assert.That(this.modelProvider.GetRequirementIds(), Is.Empty);

            this.modelProvider.LoadModel(this.satelliteModelPath);

            var identifiers = this.modelProvider.GetRequirementIds();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(identifiers, Is.EquivalentTo(SatelliteRequirementIds));
                Assert.That(identifiers, Does.Not.Contain("req-sys-001"));
            }

            this.modelProvider.LoadModel(this.emptyModelPath);

            Assert.That(this.modelProvider.GetRequirementIds(), Is.Empty);
        }

        [Test]
        public void VerifyElementDtos()
        {
            this.modelProvider.LoadModel(this.satelliteModelPath);

            var loadedDtos = this.modelProvider.ElementDtos;
            this.modelProvider.CreateCommit(CreateCommitRequest(CreateDataVersion(CameraId, ReadRenamedCamera())));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(loadedDtos, Has.Count.EqualTo(548));
                Assert.That(loadedDtos.Single(dto => dto.Id == CameraId).DeclaredName, Is.EqualTo("camera"));
                Assert.That(this.modelProvider.ElementDtos, Has.Count.EqualTo(548));
                Assert.That(this.modelProvider.ElementDtos.Single(dto => dto.Id == CameraId).DeclaredName, Is.EqualTo("mainCamera"));
            }

            this.modelProvider.LoadModel(this.emptyModelPath);

            Assert.That(this.modelProvider.ElementDtos, Has.Count.EqualTo(0));
        }

        [Test]
        public void VerifyRootElements()
        {
            this.modelProvider.LoadModel(this.emptyModelPath);

            Assert.That(this.modelProvider.RootElements, Has.Count.EqualTo(0));

            this.modelProvider.LoadModel(this.satelliteModelPath);
            var rootElements = this.modelProvider.RootElements;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rootElements, Has.Count.EqualTo(1));
                Assert.That(rootElements[0], Is.InstanceOf<INamespace>());
                Assert.That(rootElements[0].OwningRelationship, Is.Null);
            }
        }

        [Test]
        public void VerifyGetElementById()
        {
            this.modelProvider.LoadModel(this.satelliteModelPath);

            var payloadSubsystem = this.modelProvider.GetElementById(PayloadSubsystemId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.modelProvider.GetElementById(Guid.NewGuid()), Is.Null);
                Assert.That(payloadSubsystem, Is.Not.Null);
                Assert.That(payloadSubsystem.Id, Is.EqualTo(PayloadSubsystemId));
                Assert.That(payloadSubsystem.DeclaredName, Is.EqualTo("payloadSubsystem"));
            }

            this.modelProvider.LoadModel(this.emptyModelPath);

            Assert.That(this.modelProvider.GetElementById(PayloadSubsystemId), Is.Null);

            // The tools that work on the model alone do not find an element of the standard library.
            var (libraryTypedModel, _) = CreateLibraryTypedModel();

            Assert.That(libraryTypedModel.GetElementById(StandardLibraryHelper.RefinementId), Is.Null);
        }

        [Test]
        public void VerifyGetRequiredElementById()
        {
            this.modelProvider.LoadModel(this.satelliteModelPath);

            var unknownId = Guid.NewGuid();
            var (libraryTypedModel, _) = CreateLibraryTypedModel();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.modelProvider.GetRequiredElementById(unknownId), Throws.TypeOf<McpException>().With.Message.Contains(unknownId.ToString()));
                Assert.That(this.modelProvider.GetRequiredElementById(PayloadSubsystemId).DeclaredName, Is.EqualTo("payloadSubsystem"));
                Assert.That(() => libraryTypedModel.GetRequiredElementById(StandardLibraryHelper.MassValueId), Throws.TypeOf<McpException>());
            }
        }

        [Test]
        public void VerifyGetRequiredModelOrLibraryElementById()
        {
            this.modelProvider.LoadModel(this.satelliteModelPath);

            var unknownId = Guid.NewGuid();
            var (libraryTypedModel, _) = CreateLibraryTypedModel();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => libraryTypedModel.GetRequiredModelOrLibraryElementById(unknownId), Throws.TypeOf<McpException>().With.Message.Contains(unknownId.ToString()));
                Assert.That(this.modelProvider.GetRequiredModelOrLibraryElementById(PayloadSubsystemId).DeclaredName, Is.EqualTo("payloadSubsystem"));

                // An element of the standard library is found when the model has none with its identifier.
                Assert.That(libraryTypedModel.GetRequiredModelOrLibraryElementById(StandardLibraryHelper.RefinementId).qualifiedName, Is.EqualTo("ModelingMetadata::Refinement"));
                Assert.That(() => this.modelProvider.GetRequiredModelOrLibraryElementById(StandardLibraryHelper.RefinementId), Throws.TypeOf<McpException>());
            }
        }

        [Test]
        public void VerifyApplyChanges()
        {
            Assert.That(() => this.modelProvider.ApplyChanges(null), Throws.TypeOf<ArgumentNullException>());

            this.modelProvider.LoadModel(this.satelliteModelPath);

            var elements = this.modelProvider.Elements;
            var camera = this.modelProvider.GetElementById(CameraId);
            IReadOnlyList<ModelChange> changes = [new ModelChange { Identity = CameraId.ToString(), Payload = new ElementPayload { Name = "mainCamera" } }];

            ErrorOr<CommitRequest> problem = Error.Validation(description: "Change 1 (update): a problem.");
            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), changes, It.IsAny<Dictionary<string, Guid>>())).Returns(problem);

            var refusal = this.modelProvider.ApplyChanges(changes);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(refusal.Applied, Is.False);
                Assert.That(refusal.CreatedElements, Has.Count.EqualTo(0));
                Assert.That(refusal.Problems, Is.EqualTo(["Change 1 (update): a problem."]));
                Assert.That(this.modelProvider.Elements, Is.SameAs(elements));
            }

            // The commit renames the camera and gives it a lens, with what the server builds around: memberships, a
            // documentation, and a subject that is not created by a change.
            var renamedCameraDto = ReadRenamedCamera();
            var commitRequest = CreateCommitRequest(CreateDataVersion(CameraId, renamedCameraDto));
            var lens = AddOwnedElement(commitRequest, renamedCameraDto, new DtoFeatureMembership(), new DtoPartUsage { DeclaredName = "lens" });
            var lensMass = AddOwnedElement(commitRequest, lens, new DtoFeatureMembership(), new DtoAttributeUsage { DeclaredName = "mass" });
            AddOwnedElement(commitRequest, lens, new DtoOwningMembership(), new DtoDocumentation { Body = "Main lens." });
            var subject = AddOwnedElement(commitRequest, lens, new DtoSubjectMembership(), new DtoReferenceUsage { DeclaredName = "subj" });
            AddOwnedElement(commitRequest, subject, new DtoFeatureMembership(), new DtoAttributeUsage { DeclaredName = "mass" });

            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), changes, It.IsAny<Dictionary<string, Guid>>())).Returns(commitRequest);

            var result = this.modelProvider.ApplyChanges(changes);
            var renamedCamera = this.modelProvider.GetElementById(CameraId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Applied, Is.True);
                Assert.That(result.Problems, Has.Count.EqualTo(0));

                Assert.That(result.CreatedElements, Is.EqualTo(
                [
                    new CreatedElement(lens.Id, "EOSat1::Architecture::eosat1::payloadSubsystem::mainCamera::lens", "PartUsage"),
                    new CreatedElement(lensMass.Id, "EOSat1::Architecture::eosat1::payloadSubsystem::mainCamera::lens::mass", "AttributeUsage")
                ]));

                Assert.That(this.modelProvider.Elements, Has.Count.EqualTo(558));
                Assert.That(renamedCamera.qualifiedName, Is.EqualTo("EOSat1::Architecture::eosat1::payloadSubsystem::mainCamera"));
                Assert.That(renamedCamera, Is.Not.SameAs(camera));
                Assert.That(camera.DeclaredName, Is.EqualTo("camera"));
            }

            this.changeApplier.Verify(applier => applier.Apply(It.Is<IReadOnlyCollection<DtoElement>>(model => model.Count == 548), changes, It.IsAny<Dictionary<string, Guid>>()), Times.Exactly(2));

            // The ports and connectors are created elements, but not the conjugate of a port definition, nor the ends of a
            // connector; the ends of an interface definition are.
            this.modelProvider.LoadModel(this.satelliteModelPath);
            var connectionChanges = ConnectionChangesHelper.CreateChanges();
            var connectionCommitRequest = new ModelChangeApplier(new Serializer(), new DeSerializer(), StandardLibraryHelper.Empty).Apply(this.modelProvider.ElementDtos, connectionChanges, new Dictionary<string, Guid>()).Value;
            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), connectionChanges, It.IsAny<Dictionary<string, Guid>>())).Returns(connectionCommitRequest);

            var connectionResult = this.modelProvider.ApplyChanges(connectionChanges);
            var createdElements = connectionResult.CreatedElements.ToDictionary(createdElement => createdElement.QualifiedName ?? createdElement.Type);

            string[] expectedTypes =
            [
                "PortDefinition", "AttributeUsage", "InterfaceDefinition", "PortUsage", "PortUsage", "PortUsage", "PortUsage", "PortUsage", "InterfaceUsage", "ConnectionUsage",
                "BindingConnectorAsUsage"
            ];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(connectionResult.Applied, Is.True);
                Assert.That(connectionResult.CreatedElements.Select(createdElement => createdElement.Type), Is.EqualTo(expectedTypes));
                Assert.That(createdElements.Keys, Is.SupersetOf(["EOSat1::DataInterface::target", "EOSat1::Components::OpticalCamera::dataOut", "EOSat1::Architecture::eosat1::imageLink"]));
            }

            // The states, transitions, actions of the states and flows are created elements, but not the triggers, guards and
            // effects of the transitions, nor the ends of the flows and their features.
            var behaviourChanges = BehaviourChangesHelper.CreateChanges();
            var behaviourCommitRequest = new ModelChangeApplier(new Serializer(), new DeSerializer(), StandardLibraryHelper.Empty).Apply(this.modelProvider.ElementDtos, behaviourChanges, new Dictionary<string, Guid>()).Value;
            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), behaviourChanges, It.IsAny<Dictionary<string, Guid>>())).Returns(behaviourCommitRequest);

            var behaviourResult = this.modelProvider.ApplyChanges(behaviourChanges);

            string[] expectedBehaviourTypes =
            [
                "ItemDefinition", "ItemDefinition", "AttributeDefinition", "ActionDefinition", "ReferenceUsage", "ActionDefinition", "ItemUsage", "ActionUsage", "ActionUsage", "ActionUsage",
                "FlowUsage", "FlowUsage", "AttributeUsage", "AttributeUsage", "ActionUsage", "StateDefinition", "StateUsage", "StateUsage", "StateUsage", "StateUsage", "PerformActionUsage",
                "PerformActionUsage", "PerformActionUsage", "TransitionUsage", "TransitionUsage", "TransitionUsage"
            ];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(behaviourResult.Applied, Is.True);
                Assert.That(behaviourResult.CreatedElements.Select(createdElement => createdElement.Type), Is.EqualTo(expectedBehaviourTypes));
                Assert.That(behaviourResult.CreatedElements.Select(createdElement => createdElement.QualifiedName), Does.Contain("EOSat1::Architecture::eosat1::modes::safe::pointToSun"));
            }
        }

        [Test]
        public async Task VerifyApplyChangesOnServerProject()
        {
            var firstCommitId = Guid.NewGuid();
            var secondCommitId = Guid.NewGuid();
            var thirdCommitId = Guid.NewGuid();
            var serverProject = new Mock<IServerProject>();

            serverProject.SetupSequence(project => project.GetHeadCommitIdAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(firstCommitId)
                .ReturnsAsync(secondCommitId)
                .ReturnsAsync(thirdCommitId);

            serverProject.Setup(project => project.GetElementsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(ModelDtoHelper.ReadSatelliteDtos);

            serverProject.SetupSequence(project => project.CommitAsync(It.IsAny<CommitRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new McpException("The server has refused the request on the project: 409 Conflict"))
                .ReturnsAsync(new Commit { Id = secondCommitId, PreviousCommit = [firstCommitId] })
                .ReturnsAsync(new Commit { Id = thirdCommitId, PreviousCommit = [Guid.NewGuid()] });

            var modelProvider = new InMemoryModelProvider(this.changeApplier.Object, new DeSerializer(), StandardLibraryHelper.Empty, serverProject.Object);
            await modelProvider.RefreshAsync(CancellationToken.None);

            var model = modelProvider.Elements;
            var modelVersion = modelProvider.ModelVersion;

            IReadOnlyList<ModelChange> changes = [new ModelChange { Identity = CameraId.ToString(), Payload = new ElementPayload { Name = "mainCamera" } }];
            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), changes, It.IsAny<Dictionary<string, Guid>>())).Returns(() => CreateCommitRequest(CreateDataVersion(CameraId, ReadRenamedCamera())));

            // The server refuses the first commit: nothing changes.
            var refusal = modelProvider.ApplyChanges(changes);
            var modelAfterRefusal = modelProvider.Elements;
            var versionAfterRefusal = modelProvider.ModelVersion;

            // The server accepts the second one, made on the head read: the next call does not read the model again.
            var result = modelProvider.ApplyChanges(changes);
            var renamedCamera = modelProvider.GetElementById(CameraId);
            var committedModel = modelProvider.Elements;
            await modelProvider.RefreshAsync(CancellationToken.None);
            var modelAfterOwnCommit = modelProvider.Elements;

            // The third one follows a commit made elsewhere, which is not in memory: the next call reads the model again.
            modelProvider.ApplyChanges(changes);
            await modelProvider.RefreshAsync(CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(refusal.Applied, Is.False);
                Assert.That(refusal.Problems, Is.EqualTo(["The server has refused the request on the project: 409 Conflict"]));
                Assert.That(modelAfterRefusal, Is.SameAs(model));
                Assert.That(versionAfterRefusal, Is.EqualTo(modelVersion));

                Assert.That(result.Applied, Is.True);
                Assert.That(renamedCamera.DeclaredName, Is.EqualTo("mainCamera"));
                Assert.That(modelAfterOwnCommit, Is.SameAs(committedModel));
                Assert.That(modelProvider.ModelVersion, Is.GreaterThan(modelVersion));

                serverProject.Verify(project => project.CommitAsync(It.Is<CommitRequest>(request => !string.IsNullOrEmpty(request.Description)), It.IsAny<CancellationToken>()), Times.Exactly(3));
                serverProject.Verify(project => project.GetElementsAsync(secondCommitId, It.IsAny<CancellationToken>()), Times.Never);
                serverProject.Verify(project => project.GetElementsAsync(thirdCommitId, It.IsAny<CancellationToken>()), Times.Once);
            }

            // A commit created directly is sent to the server too, and a refusal is not hidden.
            serverProject.Setup(project => project.CommitAsync(It.IsAny<CommitRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(new McpException("The server cannot be reached."));

            Assert.That(() => modelProvider.CreateCommit(CreateCommitRequest(CreateDataVersion(CameraId, ReadRenamedCamera()))), Throws.TypeOf<McpException>());
        }

        [Test]
        public void ApplyChanges_WithTemporaryNames_GivesTheNamesOfTheAppliedBatchesToTheNextOnes()
        {
            this.modelProvider.LoadModel(this.satelliteModelPath);

            var packageId = Guid.NewGuid();
            var seenNames = new List<string[]>();
            var commitRequest = CreateCommitRequest(CreateDataVersion(CameraId, ReadRenamedCamera()));

            IReadOnlyList<ModelChange> applied = [new ModelChange { Identity = "pkg", Payload = new ElementPayload { Type = "Package", Name = "Pkg" } }];
            IReadOnlyList<ModelChange> refused = [new ModelChange { Payload = new ElementPayload { Type = "PartUsage", Owner = "pkg", Name = "x" } }];
            IReadOnlyList<ModelChange> next = [new ModelChange { Payload = new ElementPayload { Type = "PartUsage", Owner = "pkg", Name = "y" } }];
            IReadOnlyList<ModelChange> afterLoad = [new ModelChange { Payload = new ElementPayload { Type = "PartUsage", Owner = "pkg", Name = "z" } }];

            ErrorOr<CommitRequest> problem = Error.Validation(description: "Change 1 (create): a problem.");

            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), applied, It.IsAny<Dictionary<string, Guid>>()))
                .Callback<IReadOnlyCollection<DtoElement>, IReadOnlyList<ModelChange>, Dictionary<string, Guid>>((_, _, names) =>
                {
                    seenNames.Add([.. names.Keys]);
                    names["pkg"] = packageId;
                })
                .Returns(commitRequest);

            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), refused, It.IsAny<Dictionary<string, Guid>>()))
                .Callback<IReadOnlyCollection<DtoElement>, IReadOnlyList<ModelChange>, Dictionary<string, Guid>>((_, _, names) =>
                {
                    seenNames.Add([.. names.Keys]);
                    names["refused"] = Guid.NewGuid();
                })
                .Returns(problem);

            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), next, It.IsAny<Dictionary<string, Guid>>()))
                .Callback<IReadOnlyCollection<DtoElement>, IReadOnlyList<ModelChange>, Dictionary<string, Guid>>((_, _, names) => seenNames.Add([.. names.Keys]))
                .Returns(commitRequest);

            this.changeApplier.Setup(applier => applier.Apply(It.IsAny<IReadOnlyCollection<DtoElement>>(), afterLoad, It.IsAny<Dictionary<string, Guid>>()))
                .Callback<IReadOnlyCollection<DtoElement>, IReadOnlyList<ModelChange>, Dictionary<string, Guid>>((_, _, names) => seenNames.Add([.. names.Keys]))
                .Returns(commitRequest);

            this.modelProvider.ApplyChanges(applied);
            this.modelProvider.ApplyChanges(refused);
            this.modelProvider.ApplyChanges(next);
            this.modelProvider.LoadModel(this.satelliteModelPath);
            this.modelProvider.ApplyChanges(afterLoad);

            Assert.That(seenNames, Is.EqualTo(new[] { Array.Empty<string>(), ["pkg"], ["pkg"], Array.Empty<string>() }));

            // A batch applied to a model that references the standard library: the reference stays resolved, and the library
            // stays out of the model.
            var (libraryTypedModel, attributeId) = CreateLibraryTypedModel();
            var elementCount = libraryTypedModel.Elements.Count;
            var libraryResult = libraryTypedModel.ApplyChanges([new ModelChange { Identity = CameraId.ToString(), Payload = new ElementPayload { Name = "mainCamera" } }]);
            var attribute = (IFeature)libraryTypedModel.GetElementById(attributeId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(libraryResult.Applied, Is.True);
                Assert.That(libraryTypedModel.Elements, Has.Count.EqualTo(elementCount));
                Assert.That(attribute.qualifiedName, Is.EqualTo("EOSat1::Architecture::eosat1::payloadSubsystem::mainCamera::nominalMass"));
                Assert.That(attribute.type.Select(type => type.qualifiedName), Is.EqualTo(MassValueQualifiedNames));
            }
        }

        [Test]
        public void VerifyPreviewChanges()
        {
            var provider = new InMemoryModelProvider(new ModelChangeApplier(new Serializer(), new DeSerializer(), StandardLibraryHelper.Empty), new DeSerializer(), StandardLibraryHelper.Empty);
            Assert.That(() => provider.PreviewChanges(null), Throws.TypeOf<ArgumentNullException>());

            provider.LoadModel(this.satelliteModelPath);
            var spare = provider.ApplyChanges([new ModelChange { Identity = "spare", Payload = new ElementPayload { Type = "Package", Name = "Spare" } }]).CreatedElements.Single();
            var elements = provider.Elements;
            var modelVersion = provider.ModelVersion;

            var preview = provider.PreviewChanges(
            [
                new ModelChange { Identity = "starTracker", Payload = new ElementPayload { Type = "PartUsage", Owner = AocsSubsystemId.ToString(), Name = "starTracker" } },
                new ModelChange { Identity = CameraId.ToString(), Payload = new ElementPayload { Name = "mainCamera" } },
                new ModelChange { Identity = CameraId.ToString(), Payload = new ElementPayload { Name = "camera2" } },
                new ModelChange { Identity = "spare" }
            ]);

            var invalidPreview = provider.PreviewChanges([new ModelChange { Payload = new ElementPayload { Type = "PartUsage", Owner = "unknownOwner", Name = "lens" } }]);

            // The preview gives its temporary names to no later batch.
            var afterPreview = provider.ApplyChanges([new ModelChange { Payload = new ElementPayload { Type = "PartUsage", Owner = "starTracker", Name = "lens" } }]);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(preview.Problems, Is.Empty);
                Assert.That(preview.ModelVersion, Is.EqualTo(modelVersion));
                Assert.That(modelVersion, Is.EqualTo(2));
                Assert.That(provider.ModelVersion, Is.EqualTo(modelVersion));
                Assert.That(preview.CreatedElements.Select(created => created.QualifiedName), Is.EqualTo(["EOSat1::Architecture::eosat1::aocsSubsystem::starTracker"]));
                Assert.That(preview.ModifiedElements, Is.EqualTo(new[] { new ChangedElement(CameraId, "EOSat1::Architecture::eosat1::payloadSubsystem::camera2", "PartUsage") }));
                Assert.That(preview.DeletedElements, Is.EqualTo(new[] { new ChangedElement(spare.Id, "Spare", "Package") }));
                Assert.That(preview.Elements.Any(element => element.Id == spare.Id), Is.False);
                Assert.That(invalidPreview.IsValid, Is.False);
                Assert.That(invalidPreview.Problems.Single(), Does.StartWith("Change 1 (create)"));
                Assert.That(invalidPreview.Elements, Is.Empty);
                Assert.That(provider.Elements, Is.SameAs(elements));
                Assert.That(provider.GetElementById(CameraId).DeclaredName, Is.EqualTo("camera"));
                Assert.That(provider.GetElementById(spare.Id), Is.Not.Null);
                Assert.That(afterPreview.Applied, Is.False);
            }
        }

        [Test]
        public void VerifyCreateCommit()
        {
            Assert.That(() => this.modelProvider.CreateCommit(null), Throws.TypeOf<ArgumentNullException>());

            this.modelProvider.LoadModel(this.satelliteModelPath);

            var renamedCamera = ReadRenamedCamera();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.modelProvider.CreateCommit(new CommitRequest { Change = null }), Throws.TypeOf<ArgumentException>());
                Assert.That(() => this.modelProvider.CreateCommit(CreateCommitRequest((DataVersionRequest)null)), Throws.TypeOf<ArgumentException>());
                Assert.That(() => this.modelProvider.CreateCommit(CreateCommitRequest(new DataVersionRequest { Payload = renamedCamera })), Throws.TypeOf<ArgumentException>());
                Assert.That(() => this.modelProvider.CreateCommit(CreateCommitRequest(CreateDataVersion(Guid.NewGuid(), renamedCamera))), Throws.TypeOf<ArgumentException>());

                Assert.That(() => this.modelProvider.CreateCommit(CreateCommitRequest(CreateDataVersion(CameraId, renamedCamera), new DataVersionRequest { Identity = new DataIdentityRequest(), Payload = new ExternalDataRequest() })),
                    Throws.TypeOf<ArgumentException>());

                Assert.That(this.modelProvider.GetElementById(CameraId).DeclaredName, Is.EqualTo("camera"));
            }

            var firstRequest = CreateCommitRequest(CreateDataVersion(CameraId, renamedCamera));
            firstRequest.Name = "Rename the camera";

            var firstCommit = this.modelProvider.CreateCommit(firstRequest);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(firstCommit.Id, Is.Not.EqualTo(Guid.Empty));
                Assert.That(firstCommit.Name, Is.EqualTo("Rename the camera"));
                Assert.That(firstCommit.PreviousCommit, Has.Count.EqualTo(0));
                Assert.That(this.modelProvider.GetElementById(CameraId).DeclaredName, Is.EqualTo("mainCamera"));
                Assert.That(this.modelProvider.Elements, Has.Count.EqualTo(548));
            }

            var newNamespace = new DtoNamespace { Id = Guid.NewGuid() };
            var secondCommit = this.modelProvider.CreateCommit(CreateCommitRequest(CreateDataVersion(newNamespace.Id, newNamespace)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(secondCommit.PreviousCommit, Is.EqualTo([firstCommit.Id]));
                Assert.That(this.modelProvider.Elements, Has.Count.EqualTo(549));
                Assert.That(this.modelProvider.RootElements, Has.Count.EqualTo(2));
            }

            var thirdCommit = this.modelProvider.CreateCommit(CreateCommitRequest(CreateDataVersion(newNamespace.Id, null)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(thirdCommit.PreviousCommit, Is.EqualTo([secondCommit.Id]));
                Assert.That(this.modelProvider.GetElementById(newNamespace.Id), Is.Null);
                Assert.That(this.modelProvider.Elements, Has.Count.EqualTo(548));
            }

            this.modelProvider.LoadModel(this.emptyModelPath);

            Assert.That(this.modelProvider.CreateCommit(new CommitRequest()).PreviousCommit, Has.Count.EqualTo(0));
        }

        /// <summary>
        /// Creates a <see cref="CommitRequest"/> with the given change.
        /// </summary>
        /// <param name="change">The <see cref="DataVersionRequest"/> records of the commit.</param>
        /// <returns>The <see cref="CommitRequest"/>.</returns>
        private static CommitRequest CreateCommitRequest(params DataVersionRequest[] change)
        {
            return new CommitRequest { Change = [.. change] };
        }

        /// <summary>
        /// Adds to a <see cref="CommitRequest"/> a new element owned by another element of the commit through a new
        /// membership, with both sides of each link set.
        /// </summary>
        /// <typeparam name="T">The type of the new element.</typeparam>
        /// <param name="commitRequest">The <see cref="CommitRequest"/> to complete.</param>
        /// <param name="owner">The DTO of the owner, which is a payload of the commit.</param>
        /// <param name="membership">The new membership, which owns the element.</param>
        /// <param name="element">The new element.</param>
        /// <returns>The new element, with its <c>Id</c>.</returns>
        private static T AddOwnedElement<T>(CommitRequest commitRequest, DtoElement owner, DtoRelationship membership, T element) where T : DtoElement
        {
            membership.Id = Guid.NewGuid();
            element.Id = Guid.NewGuid();

            owner.OwnedRelationship.Add(membership.Id);
            membership.OwningRelatedElement = owner.Id;
            membership.OwnedRelatedElement.Add(element.Id);
            element.OwningRelationship = membership.Id;

            commitRequest.Change.Add(CreateDataVersion(membership.Id, membership));
            commitRequest.Change.Add(CreateDataVersion(element.Id, element));

            return element;
        }

        /// <summary>
        /// Creates a <see cref="DataVersionRequest"/> of an element.
        /// </summary>
        /// <param name="elementId">The <c>Id</c> of the element.</param>
        /// <param name="payload">The DTO of the element, or <c>null</c> to delete it.</param>
        /// <returns>The <see cref="DataVersionRequest"/>.</returns>
        private static DataVersionRequest CreateDataVersion(Guid elementId, DtoElement payload)
        {
            return new DataVersionRequest { Identity = new DataIdentityRequest { Id = elementId }, Payload = payload };
        }

        /// <summary>
        /// Reads the DTO of the <c>camera</c> part of <c>Satellite.json</c>, renamed <c>mainCamera</c>.
        /// </summary>
        /// <returns>The renamed DTO.</returns>
        private static DtoElement ReadRenamedCamera()
        {
            using var stream = File.OpenRead(Path.Combine(TestContext.CurrentContext.TestDirectory, "Data", "Satellite.json"));

            var camera = new DeSerializer()
                .DeSerialize(stream, SerializationModeKind.JSON, SerializationTargetKind.PSM, false)
                .OfType<DtoElement>()
                .Single(element => element.Id == CameraId);

            camera.DeclaredName = "mainCamera";

            return camera;
        }

        /// <summary>
        /// Loads, with the real standard library, EOSat-1 where the camera has an attribute <c>nominalMass</c> typed by the
        /// <c>MassValue</c> quantity of the library.
        /// </summary>
        /// <returns>The <see cref="InMemoryModelProvider"/> that holds the model, and the <c>Id</c> of the attribute.</returns>
        private static (InMemoryModelProvider ModelProvider, Guid AttributeId) CreateLibraryTypedModel()
        {
            var dtos = ModelDtoHelper.ReadSatelliteDtos();
            var attribute = new ConstraintDtoBuilder(dtos).Attribute(CameraId, "nominalMass");
            var typing = new DtoFeatureTyping { Id = Guid.NewGuid(), TypedFeature = attribute.Id, Type = StandardLibraryHelper.MassValueId, OwningRelatedElement = attribute.Id };
            attribute.OwnedRelationship.Add(typing.Id);
            dtos.Add(typing);

            var path = Path.Combine(Path.GetTempPath(), $"library-typed-{Guid.NewGuid()}.json");

            try
            {
                using (var stream = File.Create(path))
                {
                    new Serializer().Serialize(dtos, SerializationModeKind.JSON, false, stream, new JsonWriterOptions());
                }

                var modelProvider = new InMemoryModelProvider(new ModelChangeApplier(new Serializer(), new DeSerializer(), StandardLibraryHelper.Loaded), new DeSerializer(), StandardLibraryHelper.Loaded);
                modelProvider.LoadModel(new Uri(path));

                return (modelProvider, attribute.Id);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
