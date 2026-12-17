// ------------------------------------------------------------------------------------------------
//  <copyright file="InMemoryModelProvider.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Services
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ModelContextProtocol;

    using Mycelium.Fabric.Mcp.Changes;
    using Mycelium.Fabric.Mcp.Expressions;
    using Mycelium.Fabric.Mcp.Extensions;

    using SysML2.NET.Core.POCO.Core.Features;
    using SysML2.NET.Core.POCO.Core.Types;
    using SysML2.NET.Core.POCO.Kernel.Connectors;
    using SysML2.NET.Core.POCO.Kernel.Interactions;
    using SysML2.NET.Core.POCO.Kernel.Packages;
    using SysML2.NET.Core.POCO.Root.Elements;
    using SysML2.NET.Core.POCO.Root.Namespaces;
    using SysML2.NET.Core.POCO.Systems.Connections;
    using SysML2.NET.Core.POCO.Systems.DefinitionAndUsage;
    using SysML2.NET.Core.POCO.Systems.Ports;
    using SysML2.NET.Core.POCO.Systems.Requirements;
    using SysML2.NET.Core.POCO.Systems.States;
    using SysML2.NET.Dal;
    using SysML2.NET.PSM.DTO;
    using SysML2.NET.Serializer.Json;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;

    /// <summary>
    /// An <see cref="IModelProvider"/> that keeps a SysML v2 model in memory: loaded from a JSON file of the Systems Modeling
    /// API by <see cref="LoadModel"/>, or read from the project of a server by <see cref="RefreshAsync"/> when it is given an
    /// <see cref="IServerProject"/>. It holds no element until then.
    /// </summary>
    /// <remarks>
    /// The model is kept twice: as DTOs, which hold identifiers, are the payloads of the <see cref="DataVersionRequest"/>
    /// records of a <see cref="CommitRequest"/> and are exported, and as the POCOs that SysML2.NET builds from them, which the
    /// tools navigate. A commit replaces the DTOs it changes, then new POCOs replace the current ones. Only the identifier of the
    /// last commit is kept: the history of the commits is left to the persistence of the Fabric server.
    /// </remarks>
    public class InMemoryModelProvider : IModelProvider
    {
        /// <summary>
        /// The kinds of membership through which a change owns the element it creates: an <c>OwningMembership</c>, a
        /// <c>FeatureMembership</c> for a feature of a type, an <c>EndFeatureMembership</c> for an end of a connection
        /// definition, or a <c>StateSubactionMembership</c> for the entry, do or exit action of a state. The server owns the
        /// elements it builds around them, such as the subject of a requirement or the trigger of a transition, through other
        /// kinds of membership.
        /// </summary>
        private static readonly System.Type[] MemberMembershipTypes = [typeof(OwningMembership), typeof(FeatureMembership), typeof(EndFeatureMembership), typeof(StateSubactionMembership)];

        /// <summary>
        /// The <see cref="IModelChangeApplier"/> that turns a batch of changes into the change of a commit.
        /// </summary>
        private readonly IModelChangeApplier changeApplier;

        /// <summary>
        /// The <see cref="IDeSerializer"/> that reads the DTOs of a model file.
        /// </summary>
        private readonly IDeSerializer deSerializer;

        /// <summary>
        /// The <see cref="IStandardLibrary"/> whose elements the model can reference.
        /// </summary>
        private readonly IStandardLibrary standardLibrary;

        /// <summary>
        /// The <see cref="IServerProject"/> from which the model is read, or <c>null</c> when it is loaded from a file.
        /// </summary>
        private readonly IServerProject serverProject;

        /// <summary>
        /// The lock that prevents two commits, or a commit and a load, from modifying the model at the same time.
        /// </summary>
        private readonly Lock modelLock = new();

        /// <summary>
        /// The number of times that the model has been replaced, by a load, a reading from the server or a commit: 0 while no
        /// model has been loaded. Guarded by <see cref="modelLock"/>.
        /// </summary>
        private long modelVersion;

        /// <summary>
        /// The <c>Id</c> of the elements created by the applied batches, indexed by their temporary name, so that a batch can
        /// refer to an element of an earlier batch by the name that it was given. Guarded by <see cref="modelLock"/>.
        /// </summary>
        private Dictionary<string, Guid> temporaryNames = [];

        /// <summary>
        /// The elements of the loaded model, indexed by their <c>Id</c>.
        /// </summary>
        private Dictionary<Guid, IElement> elementsById = [];

        /// <summary>
        /// The <c>Id</c> of the last commit, or <see cref="Guid.Empty"/> when no commit has been created since the model
        /// was loaded.
        /// </summary>
        private Guid headCommitId = Guid.Empty;

        /// <summary>
        /// The units of the loaded model, read the first time that they are used.
        /// </summary>
        private Lazy<LibraryUnits> units;

        /// <summary>
        /// Initializes a new instance of the <see cref="InMemoryModelProvider"/> class.
        /// </summary>
        /// <param name="changeApplier">The <see cref="IModelChangeApplier"/> that turns a batch of changes into a commit.</param>
        /// <param name="deSerializer">The <see cref="IDeSerializer"/> that reads the DTOs of a model file.</param>
        /// <param name="standardLibrary">The <see cref="IStandardLibrary"/> whose elements the model can reference.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="changeApplier"/>, <paramref name="deSerializer"/> or <paramref name="standardLibrary"/>
        /// is <c>null</c>.
        /// </exception>
        public InMemoryModelProvider(IModelChangeApplier changeApplier, IDeSerializer deSerializer, IStandardLibrary standardLibrary)
        {
            ArgumentNullException.ThrowIfNull(changeApplier);
            ArgumentNullException.ThrowIfNull(deSerializer);
            ArgumentNullException.ThrowIfNull(standardLibrary);

            this.changeApplier = changeApplier;
            this.deSerializer = deSerializer;
            this.standardLibrary = standardLibrary;
            this.units = new Lazy<LibraryUnits>(() => this.standardLibrary.Units);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="InMemoryModelProvider"/> class that reads the model from the project of
        /// a server.
        /// </summary>
        /// <param name="changeApplier">The <see cref="IModelChangeApplier"/> that turns a batch of changes into a commit.</param>
        /// <param name="deSerializer">The <see cref="IDeSerializer"/> that reads the DTOs of a model file.</param>
        /// <param name="standardLibrary">The <see cref="IStandardLibrary"/> whose elements the model can reference.</param>
        /// <param name="serverProject">The <see cref="IServerProject"/> from which the model is read.</param>
        /// <exception cref="ArgumentNullException">Thrown when one of the arguments is <c>null</c>.</exception>
        public InMemoryModelProvider(IModelChangeApplier changeApplier, IDeSerializer deSerializer, IStandardLibrary standardLibrary, IServerProject serverProject)
            : this(changeApplier, deSerializer, standardLibrary)
        {
            ArgumentNullException.ThrowIfNull(serverProject);

            this.serverProject = serverProject;
        }

        /// <summary>
        /// Gets all the elements of the loaded model.
        /// </summary>
        public IReadOnlyList<IElement> Elements { get; private set; } = [];

        /// <summary>
        /// Gets the root elements of the loaded model, that is the elements that have no owner.
        /// </summary>
        public IReadOnlyList<IElement> RootElements { get; private set; } = [];

        /// <summary>
        /// Gets the DTOs of all the elements of the loaded model, from which its elements are built. A commit replaces the
        /// list rather than modifying it, so that a reader keeps a consistent model.
        /// </summary>
        public IReadOnlyList<DtoElement> ElementDtos { get; private set; } = [];

        /// <summary>
        /// Gets the units of the loaded model: the units that its libraries declare, and the units of the standard library. A
        /// name that a library of the model gives hides the standard library. Read once per version of the model, the first
        /// time that they are used, which waits for the end of the loading of the standard library.
        /// </summary>
        public LibraryUnits Units => this.units.Value;

        /// <summary>
        /// Gets the version of the loaded model: a number that changes each time the model is replaced, by a load, a reading from
        /// the server or a commit, and that is 0 while no model has been loaded.
        /// </summary>
        public long ModelVersion
        {
            get
            {
                lock (this.modelLock)
                {
                    return this.modelVersion;
                }
            }
        }

        /// <summary>
        /// Loads the model stored at the given location, replacing the model loaded before.
        /// </summary>
        /// <param name="modelPath">The <see cref="Uri"/> of the JSON file that contains the model.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="modelPath"/> is <c>null</c>.
        /// </exception>
        /// <exception cref="ArgumentException">
        /// Thrown when <paramref name="modelPath"/> is not an absolute file <see cref="Uri"/>.
        /// </exception>
        public void LoadModel(Uri modelPath)
        {
            ArgumentNullException.ThrowIfNull(modelPath);

            if (!modelPath.IsAbsoluteUri || !modelPath.IsFile)
            {
                throw new ArgumentException("The model path must be an absolute file URI.", nameof(modelPath));
            }

            using var stream = File.OpenRead(modelPath.LocalPath);

            var dtos = this.ReadElementDtos(stream);

            lock (this.modelLock)
            {
                this.SetModel(dtos);
                this.headCommitId = Guid.Empty;
                this.temporaryNames = [];
            }
        }

        /// <summary>
        /// Reads the model again from the project of the server when the head of its default branch is not the commit of the
        /// model in memory, so that the tools answer on the commits made elsewhere; the first call reads it. The temporary
        /// names of the applied batches are kept, since their elements keep their identifiers. Does nothing for a model loaded
        /// from a file.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the reading.</param>
        /// <returns>A <see cref="Task"/> that completes once the model is the one of the head.</returns>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or does not give the project; the model in memory is then kept.
        /// </exception>
        public async Task RefreshAsync(CancellationToken cancellationToken)
        {
            if (this.serverProject == null)
            {
                return;
            }

            long knownModelVersion;
            Guid knownHeadCommitId;

            lock (this.modelLock)
            {
                knownModelVersion = this.modelVersion;
                knownHeadCommitId = this.headCommitId;
            }

            var serverHeadCommitId = await this.serverProject.GetHeadCommitIdAsync(cancellationToken);

            if (knownModelVersion > 0 && serverHeadCommitId == knownHeadCommitId)
            {
                return;
            }

            IReadOnlyList<DtoElement> dtos = serverHeadCommitId == Guid.Empty ? [] : await this.serverProject.GetElementsAsync(serverHeadCommitId, cancellationToken);

            lock (this.modelLock)
            {
                // A commit or another reading made in the meantime has a model at least as new: the next call compares again.
                if (this.modelVersion != knownModelVersion)
                {
                    return;
                }

                this.SetModel([.. dtos]);
                this.headCommitId = serverHeadCommitId;
            }
        }

        /// <summary>
        /// Applies a batch of changes to the loaded model, all or nothing: the batch is turned into a
        /// <see cref="CommitRequest"/> by the <see cref="IModelChangeApplier"/>, then committed, and the created elements
        /// are read from the committed request. When one change is invalid, or when the server of the project cannot be reached
        /// or refuses the commit, the model is left unchanged and the problems are returned. The temporary names that an applied
        /// batch gives to its elements stay valid in the next batches.
        /// </summary>
        /// <param name="changes">The changes to apply, in order.</param>
        /// <returns>The <see cref="ApplyChangesResult"/> that tells whether the batch has been applied.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="changes"/> is <c>null</c>.
        /// </exception>
        public ApplyChangesResult ApplyChanges(IReadOnlyList<ModelChange> changes)
        {
            ArgumentNullException.ThrowIfNull(changes);

            lock (this.modelLock)
            {
                var batchTemporaryNames = new Dictionary<string, Guid>(this.temporaryNames);
                var commitRequest = this.changeApplier.Apply(this.ElementDtos, changes, batchTemporaryNames);

                if (commitRequest.IsError)
                {
                    return new ApplyChangesResult([], [.. commitRequest.Errors.Select(error => error.Description)]);
                }

                var previousElementIds = this.elementsById.Keys.ToHashSet();
                commitRequest.Value.Description ??= $"Batch of {changes.Count} change(s) applied by the Fabric MCP server.";

                try
                {
                    this.ApplyCommit(commitRequest.Value);
                }
                catch (McpException exception) when (this.serverProject != null)
                {
                    // The server has refused the commit or cannot be reached: nothing has been applied.
                    return new ApplyChangesResult([], [exception.Message]);
                }

                this.temporaryNames = batchTemporaryNames;

                return new ApplyChangesResult(GetCreatedElements(commitRequest.Value, previousElementIds, this.elementsById), [])
                {
                    Notes = BatchNotes.Describe(commitRequest.Value, previousElementIds, this.elementsById)
                };
            }
        }

        /// <summary>
        /// Computes what a batch of changes would do to the loaded model, on a copy: the batch is turned into a
        /// <see cref="CommitRequest"/> as <see cref="ApplyChanges"/> does, then the elements of the model it would give are
        /// built from a copy of the DTOs. The loaded model and the temporary names of the previous batches are left unchanged.
        /// </summary>
        /// <param name="changes">The changes to preview, in order.</param>
        /// <returns>The <see cref="ModelPreview"/> that describes the model the batch would give, or its problems.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="changes"/> is <c>null</c>.
        /// </exception>
        public ModelPreview PreviewChanges(IReadOnlyList<ModelChange> changes)
        {
            ArgumentNullException.ThrowIfNull(changes);

            lock (this.modelLock)
            {
                var batchTemporaryNames = new Dictionary<string, Guid>(this.temporaryNames);
                var commitRequest = this.changeApplier.Apply(this.ElementDtos, changes, batchTemporaryNames);

                if (commitRequest.IsError)
                {
                    return new ModelPreview([.. commitRequest.Errors.Select(error => error.Description)]);
                }

                var previousElementIds = this.elementsById.Keys.ToHashSet();
                var candidateElements = BuildElements(this.MergeCommit(commitRequest.Value));
                var candidateElementsById = candidateElements.ToDictionary(element => element.Id);

                var modifiedElements = new List<ChangedElement>();
                var deletedElements = new List<ChangedElement>();

                // A change without type designates an existing element, or one that an earlier change of the batch creates.
                foreach (var change in changes.Where(change => string.IsNullOrWhiteSpace(change.Payload?.Type)))
                {
                    if (!TryResolveIdentity(change.Identity, batchTemporaryNames, out var elementId) || !previousElementIds.Contains(elementId))
                    {
                        continue;
                    }

                    var element = change.Payload == null ? this.elementsById[elementId] : candidateElementsById[elementId];
                    var changedElements = change.Payload == null ? deletedElements : modifiedElements;
                    changedElements.Add(new ChangedElement(elementId, element.qualifiedName, element.GetType().Name));
                }

                // An element that several changes of the batch modify is listed once.
                return new ModelPreview([])
                {
                    Elements = candidateElements,
                    CreatedElements = GetCreatedElements(commitRequest.Value, previousElementIds, candidateElementsById),
                    ModifiedElements = [.. modifiedElements.DistinctBy(changedElement => changedElement.Id)],
                    DeletedElements = [.. deletedElements.DistinctBy(changedElement => changedElement.Id)],
                    ModelVersion = this.modelVersion
                };
            }
        }

        /// <summary>
        /// Creates a commit from the given request: each <see cref="DataVersionRequest"/> of its change with a payload adds or
        /// replaces the element that has its identity, and each one without payload removes it. The provider keeps the
        /// payloads as the DTOs of the model. When the model is read from the project of a server, the commit is created on the
        /// server first.
        /// </summary>
        /// <param name="commitRequest">The <see cref="CommitRequest"/> that describes the commit.</param>
        /// <returns>The created <see cref="Commit"/>, whose previous commit is the one created before it.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="commitRequest"/> is <c>null</c>.
        /// </exception>
        /// <exception cref="ArgumentException">
        /// Thrown when a <see cref="DataVersionRequest"/> has no identity, or a payload that is not the element of its
        /// identity. The model is then left unchanged.
        /// </exception>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or refuses the commit. The model is then left unchanged.
        /// </exception>
        public Commit CreateCommit(CommitRequest commitRequest)
        {
            ArgumentNullException.ThrowIfNull(commitRequest);

            lock (this.modelLock)
            {
                return this.ApplyCommit(commitRequest);
            }
        }

        /// <summary>
        /// Gets the element of the loaded model that has the given identifier.
        /// </summary>
        /// <param name="elementId">The <c>Id</c> of the element.</param>
        /// <returns>
        /// The <see cref="IElement"/> that has the given identifier, or <c>null</c> when the loaded model contains no
        /// such element.
        /// </returns>
        public IElement GetElementById(Guid elementId)
        {
            return this.elementsById.GetValueOrDefault(elementId);
        }

        /// <summary>
        /// Gets the element of the loaded model that has the given identifier, or fails with a message the AI assistant can
        /// act on.
        /// </summary>
        /// <param name="elementId">The <c>Id</c> of the element.</param>
        /// <returns>The <see cref="IElement"/> that has the given identifier.</returns>
        /// <exception cref="McpException">
        /// Thrown when the loaded model contains no such element. Unlike other exceptions, the message of an
        /// <see cref="McpException"/> is sent back to the AI assistant.
        /// </exception>
        public IElement GetRequiredElementById(Guid elementId)
        {
            return this.GetElementById(elementId) ?? throw CreateUnknownIdentifierException(elementId);
        }

        /// <summary>
        /// Gets the element of the loaded model, or else of the standard library, that has the given identifier, or fails with
        /// a message the AI assistant can act on. Only the tools that show an element use the library: the others work on the
        /// model alone.
        /// </summary>
        /// <param name="elementId">The <c>Id</c> of the element.</param>
        /// <returns>The <see cref="IElement"/> that has the given identifier.</returns>
        /// <exception cref="McpException">
        /// Thrown when neither the loaded model nor the standard library contains such an element. Unlike other exceptions,
        /// the message of an <see cref="McpException"/> is sent back to the AI assistant.
        /// </exception>
        public IElement GetRequiredModelOrLibraryElementById(Guid elementId)
        {
            return this.GetElementById(elementId) ?? this.standardLibrary.Elements.GetValueOrDefault(elementId) ?? throw CreateUnknownIdentifierException(elementId);
        }

        /// <summary>
        /// Gets the identifiers of the requirements of the loaded model: the <c>reqId</c> of its requirement definitions and usages.
        /// </summary>
        /// <returns>The identifiers, compared character by character.</returns>
        public HashSet<string> GetRequirementIds()
        {
            var elements = this.Elements;

            return new HashSet<string>(elements.OfType<IRequirementUsage>().Select(requirement => requirement.ReqId)
                .Concat(elements.OfType<IRequirementDefinition>().Select(requirement => requirement.ReqId))
                .Where(identifier => !string.IsNullOrWhiteSpace(identifier)), StringComparer.Ordinal);
        }

        /// <summary>
        /// Creates the exception that tells the AI assistant that no element has an identifier.
        /// </summary>
        /// <param name="elementId">The unknown <c>Id</c>.</param>
        /// <returns>The <see cref="McpException"/>, whose message is sent back to the AI assistant.</returns>
        private static McpException CreateUnknownIdentifierException(Guid elementId)
        {
            return new McpException($"No element has the identifier '{elementId}'. Use find_elements_by_name or list_children to get a valid identifier.");
        }

        /// <summary>
        /// Tells whether a <see cref="DataVersionRequest"/> can be committed: it has an identity, and either no payload or
        /// the element that has this identity as payload.
        /// </summary>
        /// <param name="dataVersion">The <see cref="DataVersionRequest"/> to check.</param>
        /// <returns><c>true</c> when the <see cref="DataVersionRequest"/> can be committed.</returns>
        private static bool IsValid(DataVersionRequest dataVersion)
        {
            return dataVersion?.Identity != null && dataVersion.Payload switch
            {
                null => true,
                DtoElement element => element.Id == dataVersion.Identity.Id,
                _ => false
            };
        }

        /// <summary>
        /// Tells whether an element is of a kind that a change creates: a package, a definition, a usage that is not a
        /// relationship, a connection definition or a connector. The conjugate of a port definition, the ends of a
        /// connector and the features of the ends of a flow are built by the server.
        /// </summary>
        /// <param name="element">The element.</param>
        /// <returns><c>true</c> when a change creates elements of this kind.</returns>
        private static bool IsCreatedByChange(IElement element)
        {
            return element switch
            {
                IConjugatedPortDefinition or { owner: IConnector or IFlowEnd } => false,
                IConnectionDefinition or IConnectorAsUsage => true,
                IPackage or IDefinition or IUsage => element is not IRelationship,
                _ => false
            };
        }

        /// <summary>
        /// Tells whether a new element is owned the way a change creates it: through one of the
        /// <see cref="MemberMembershipTypes"/>, and so is each of its owners that is new too.
        /// </summary>
        /// <param name="element">The new element.</param>
        /// <param name="newElementIds">The <c>Id</c> of the elements created by the commit.</param>
        /// <returns><c>true</c> when the element is owned as a member, up to an element that existed before the commit.</returns>
        private static bool IsOwnedAsMember(IElement element, HashSet<Guid> newElementIds)
        {
            for (var current = element; current != null && newElementIds.Contains(current.Id); current = current.OwningRelationship?.OwningRelatedElement)
            {
                if (current.OwningRelationship != null && !MemberMembershipTypes.Contains(current.OwningRelationship.GetType()))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Reads the DTOs of the elements stored in a JSON stream of the Systems Modeling API.
        /// </summary>
        /// <param name="stream">The <see cref="Stream"/> that contains the JSON.</param>
        /// <returns>The DTOs of the elements.</returns>
        private List<DtoElement> ReadElementDtos(Stream stream)
        {
            return this.deSerializer
                .DeSerialize(stream, SerializationModeKind.JSON, SerializationTargetKind.PSM, false)
                .OfType<DtoElement>()
                .ToList();
        }

        /// <summary>
        /// Gets the elements that a commit creates as a change creates them: the new packages, definitions and usages owned as
        /// members, without the elements that the server builds around them, such as memberships, values, documentation or the
        /// subject of a requirement.
        /// </summary>
        /// <param name="commitRequest">The <see cref="CommitRequest"/>.</param>
        /// <param name="previousElementIds">The <c>Id</c> of the elements of the model before the commit.</param>
        /// <param name="elementsById">The elements of the model after the commit, indexed by their <c>Id</c>.</param>
        /// <returns>The created elements, in the order of the change of the commit.</returns>
        private static List<CreatedElement> GetCreatedElements(CommitRequest commitRequest, HashSet<Guid> previousElementIds, Dictionary<Guid, IElement> elementsById)
        {
            var newElementIds = commitRequest.Change
                .Where(dataVersion => dataVersion.Payload != null && !previousElementIds.Contains(dataVersion.Identity.Id))
                .Select(dataVersion => dataVersion.Identity.Id)
                .ToHashSet();

            return commitRequest.Change
                .Where(dataVersion => newElementIds.Contains(dataVersion.Identity.Id))
                .Select(dataVersion => elementsById[dataVersion.Identity.Id])
                .Where(element => IsCreatedByChange(element) && IsOwnedAsMember(element, newElementIds))
                .Select(element => new CreatedElement(element.Id, element.qualifiedName, element.GetType().Name))
                .ToList();
        }

        /// <summary>
        /// Tries to get the <c>Id</c> that the identity of a change designates once its batch has been turned into a commit: an
        /// identifier, or a temporary name of the batch or of a previous one.
        /// </summary>
        /// <param name="identity">The identity of the change.</param>
        /// <param name="temporaryNames">The temporary names known after the batch, indexed by name.</param>
        /// <param name="elementId">The designated <c>Id</c>, or <see cref="Guid.Empty"/> when the identity designates nothing.</param>
        /// <returns><c>true</c> when the identity designates an <c>Id</c>.</returns>
        private static bool TryResolveIdentity(string identity, Dictionary<string, Guid> temporaryNames, out Guid elementId)
        {
            return Guid.TryParse(identity, out elementId) || (identity != null && temporaryNames.TryGetValue(identity, out elementId));
        }

        /// <summary>
        /// Builds, with SysML2.NET, the POCOs of the elements of a model from their DTOs. The named elements of the standard
        /// library are given to the assembler first, so that the references of the model to the library are resolved, but
        /// they are neither rebuilt nor returned.
        /// </summary>
        /// <param name="dtos">The DTOs of the model.</param>
        /// <returns>The elements of the model, in the order of their DTOs.</returns>
        private List<IElement> BuildElements(List<DtoElement> dtos)
        {
            var assembler = new Assembler();
            assembler.AddElements(this.standardLibrary.NamedElements.Values, dtos);
            assembler.Synchronize(dtos);

            return [.. dtos.Select(dto => assembler.Cache[dto.Id].Value)];
        }

        /// <summary>
        /// Applies a <see cref="CommitRequest"/> to the loaded model. The caller holds the lock. When the model is read from the
        /// project of a server, the commit is first created on the server, and the model in memory is changed only once the
        /// server has accepted it.
        /// </summary>
        /// <param name="commitRequest">The <see cref="CommitRequest"/> that describes the commit.</param>
        /// <returns>The created <see cref="Commit"/>.</returns>
        /// <exception cref="ArgumentException">
        /// Thrown when the request has no change or a <see cref="DataVersionRequest"/> cannot be committed, before any
        /// modification.
        /// </exception>
        /// <exception cref="McpException">
        /// Thrown when the server cannot be reached or refuses the commit; the model is then left unchanged.
        /// </exception>
        private Commit ApplyCommit(CommitRequest commitRequest)
        {
            var dtos = this.MergeCommit(commitRequest);

            if (this.serverProject != null)
            {
                var serverCommit = this.PostCommit(commitRequest);
                var followsKnownHead = serverCommit.PreviousCommit?.Contains(this.headCommitId) ?? false;

                this.SetModel(dtos);

                // A commit made elsewhere since the last reading is not in memory: an unknown head has the next call read the model again.
                this.headCommitId = followsKnownHead ? serverCommit.Id : Guid.Empty;

                return serverCommit;
            }

            var commit = new Commit
            {
                Id = Guid.NewGuid(),
                Created = DateTime.UtcNow,
                Name = commitRequest.Name,
                Description = commitRequest.Description,
                PreviousCommit = this.headCommitId == Guid.Empty ? [] : [this.headCommitId]
            };

            this.SetModel(dtos);
            this.headCommitId = commit.Id;

            return commit;
        }

        /// <summary>
        /// Sends a commit to the project of the server and waits for its answer. The tools that apply a batch are synchronous,
        /// and the caller holds the lock, so that no other batch and no reading replaces the model while the server answers.
        /// </summary>
        /// <param name="commitRequest">The <see cref="CommitRequest"/> to send.</param>
        /// <returns>The <see cref="Commit"/> created by the server.</returns>
        /// <exception cref="McpException">Thrown when the server cannot be reached or refuses the commit.</exception>
        private Commit PostCommit(CommitRequest commitRequest)
        {
            return this.serverProject.CommitAsync(commitRequest, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Gets the DTOs of the model that a <see cref="CommitRequest"/> would give, without modifying the loaded model: each
        /// <see cref="DataVersionRequest"/> with a payload adds or replaces the DTO that has its identity, and each one without
        /// payload removes it. The caller holds the lock.
        /// </summary>
        /// <param name="commitRequest">The <see cref="CommitRequest"/> that describes the commit.</param>
        /// <returns>The DTOs of the model after the commit.</returns>
        /// <exception cref="ArgumentException">
        /// Thrown when the request has no change or a <see cref="DataVersionRequest"/> cannot be committed.
        /// </exception>
        private List<DtoElement> MergeCommit(CommitRequest commitRequest)
        {
            if (commitRequest.Change == null || !commitRequest.Change.TrueForAll(IsValid))
            {
                throw new ArgumentException("Each data version must have an identity, and either no payload or the element that has this identity as payload.", nameof(commitRequest));
            }

            var dtosById = this.ElementDtos.ToDictionary(dto => dto.Id);

            foreach (var dataVersion in commitRequest.Change)
            {
                if (dataVersion.Payload is DtoElement element)
                {
                    dtosById[element.Id] = element;
                }
                else
                {
                    dtosById.Remove(dataVersion.Identity.Id);
                }
            }

            return [.. dtosById.Values];
        }

        /// <summary>
        /// Replaces the loaded model by the one made of the given DTOs, whose POCOs are built by SysML2.NET.
        /// </summary>
        /// <param name="dtos">The DTOs of the new model.</param>
        private void SetModel(List<DtoElement> dtos)
        {
            var loadedElements = BuildElements(dtos);

            var loadedRootElements = loadedElements
                .Where(element => element.OwningRelationship == null && element is not IRelationship { OwningRelatedElement: not null })
                .ToList();

            var loadedElementsById = loadedElements.ToDictionary(element => element.Id);

            this.ElementDtos = dtos;
            this.Elements = loadedElements;
            this.RootElements = loadedRootElements;
            this.elementsById = loadedElementsById;
            this.modelVersion++;

            // Read on first use, once per version of the model, since most commits are followed by no conversion of units.
            this.units = new Lazy<LibraryUnits>(() => LibraryUnits.Read(loadedElements, this.standardLibrary.Units));
        }
    }
}
