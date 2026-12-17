// ------------------------------------------------------------------------------------------------
//  <copyright file="ModelChangeApplier.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Changes
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;

    using ErrorOr;

    using Mycelium.Fabric.Mcp.Services;

    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PSM.DTO;
    using SysML2.NET.Serializer.Json;

    using Error = ErrorOr.Error;

    /// <summary>
    /// The <see cref="IModelChangeApplier"/> that applies a batch of <see cref="ModelChange"/>s to a copy of a SysML v2 model
    /// made of DTOs, and describes the result as a <see cref="CommitRequest"/>: the <c>DataVersionRequest</c> records of the
    /// elements that the batch creates, updates and deletes.
    /// </summary>
    /// <remarks>
    /// The applier holds no state: each call works on its own copy of the model, through a <see cref="ModelChangeBatch"/>,
    /// and the temporary names of the previous batches are given by the caller. A single instance can therefore be registered
    /// as a singleton, and the model it is given is never modified.
    /// </remarks>
    public class ModelChangeApplier : IModelChangeApplier
    {
        /// <summary>
        /// The options of the JSON writer, shared by every copy: the default ones, since the copy is read back at once.
        /// </summary>
        private static readonly JsonWriterOptions WriterOptions = new();

        /// <summary>
        /// The <see cref="ISerializer"/> that writes the DTOs to copy.
        /// </summary>
        private readonly ISerializer serializer;

        /// <summary>
        /// The <see cref="IDeSerializer"/> that reads the copied DTOs back.
        /// </summary>
        private readonly IDeSerializer deSerializer;

        /// <summary>
        /// The <see cref="IStandardLibrary"/> whose elements the model can reference.
        /// </summary>
        private readonly IStandardLibrary standardLibrary;

        /// <summary>
        /// Whether the model can reference the elements of the standard library.
        /// </summary>
        private readonly bool canReferenceLibrary;

        /// <summary>
        /// Initializes a new instance of the <see cref="ModelChangeApplier"/> class.
        /// </summary>
        /// <param name="serializer">The <see cref="ISerializer"/> that writes the DTOs to copy.</param>
        /// <param name="deSerializer">The <see cref="IDeSerializer"/> that reads the copied DTOs back.</param>
        /// <param name="standardLibrary">The <see cref="IStandardLibrary"/> whose elements the model can reference.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="serializer"/>, <paramref name="deSerializer"/> or <paramref name="standardLibrary"/> is
        /// <c>null</c>.
        /// </exception>
        public ModelChangeApplier(ISerializer serializer, IDeSerializer deSerializer, IStandardLibrary standardLibrary) : this(serializer, deSerializer, standardLibrary, true)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ModelChangeApplier"/> class.
        /// </summary>
        /// <param name="serializer">The <see cref="ISerializer"/> that writes the DTOs to copy.</param>
        /// <param name="deSerializer">The <see cref="IDeSerializer"/> that reads the copied DTOs back.</param>
        /// <param name="standardLibrary">The <see cref="IStandardLibrary"/> whose elements the model can reference.</param>
        /// <param name="canReferenceLibrary">
        /// Whether the model can reference the elements of the standard library: <c>false</c> for the project of a server that
        /// does not hold the library, where a unit is copied into the <c>SI</c> package of the model and any other reference
        /// to the library is refused.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="serializer"/>, <paramref name="deSerializer"/> or <paramref name="standardLibrary"/> is
        /// <c>null</c>.
        /// </exception>
        public ModelChangeApplier(ISerializer serializer, IDeSerializer deSerializer, IStandardLibrary standardLibrary, bool canReferenceLibrary)
        {
            ArgumentNullException.ThrowIfNull(serializer);
            ArgumentNullException.ThrowIfNull(deSerializer);
            ArgumentNullException.ThrowIfNull(standardLibrary);

            this.serializer = serializer;
            this.deSerializer = deSerializer;
            this.standardLibrary = standardLibrary;
            this.canReferenceLibrary = canReferenceLibrary;
        }

        /// <summary>
        /// Applies a batch of changes, in order, to a copy of the given model, and returns the <see cref="CommitRequest"/>
        /// that makes the same modifications. Every change is checked, so that all the problems of the batch are reported at
        /// once.
        /// </summary>
        /// <param name="model">The DTOs of the model to modify, which are left unchanged.</param>
        /// <param name="changes">The changes to apply.</param>
        /// <param name="temporaryNames">
        /// The <c>Id</c> of the elements created by the previous batches, indexed by their temporary name, which the changes can
        /// use like the temporary names of their own batch. When the batch is applied, the temporary names that it gives are
        /// added to it (a name already in it designates the new element from then on); when it is refused, it is left unchanged.
        /// </param>
        /// <returns>
        /// The <see cref="CommitRequest"/>, or a validation <see cref="Error"/> for each problem of the batch.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="model"/>, <paramref name="changes"/> or <paramref name="temporaryNames"/> is <c>null</c>.
        /// </exception>
        public ErrorOr<CommitRequest> Apply(IReadOnlyCollection<IElement> model, IReadOnlyList<ModelChange> changes, Dictionary<string, Guid> temporaryNames)
        {
            ArgumentNullException.ThrowIfNull(model);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(temporaryNames);

            var batch = new ModelChangeBatch(this.CopyElements(model), new Dictionary<string, Guid>(temporaryNames), this.standardLibrary, this.canReferenceLibrary);
            var problems = batch.Apply(changes);

            if (problems.Count > 0)
            {
                return problems.Select(problem => Error.Validation(description: problem)).ToList();
            }

            batch.AddTemporaryNamesTo(temporaryNames);

            return batch.CreateCommitRequest();
        }

        /// <summary>
        /// Copies DTOs by writing them to JSON and reading them back, so that a batch can modify the copy without touching
        /// the model.
        /// </summary>
        /// <param name="elements">The DTOs to copy.</param>
        /// <returns>The copied DTOs.</returns>
        private List<IElement> CopyElements(IReadOnlyCollection<IElement> elements)
        {
            using var stream = new MemoryStream();

            this.serializer.Serialize(elements, SerializationModeKind.JSON, false, stream, WriterOptions);
            stream.Position = 0;

            return this.deSerializer
                .DeSerialize(stream, SerializationModeKind.JSON, SerializationTargetKind.PSM, false)
                .OfType<IElement>()
                .ToList();
        }
    }
}
