// ------------------------------------------------------------------------------------------------
//  <copyright file="DataStoreErrors.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;

    using ErrorOr;

    /// <summary>
    /// The catalogue of the errors that a data access object write or a commit returns when the Functional Data database refuses it. The error
    /// of a write names the class kind and the identifier of the object written; the error of a commit names the violated constraint.
    /// </summary>
    public static class DataStoreErrors
    {
        /// <summary>
        /// The code of the error of a write or a commit that breaks a reference.
        /// </summary>
        public const string ReferenceViolatedCode = "dataStore.reference.violated";

        /// <summary>
        /// The code of the error of a write or a commit that stores a value the data store requires to be unique and already holds.
        /// </summary>
        public const string UniqueViolatedCode = "dataStore.unique.violated";

        /// <summary>
        /// The code of the error of a write or a commit that stores a state a check of the data store refuses.
        /// </summary>
        public const string CheckViolatedCode = "dataStore.check.violated";

        /// <summary>
        /// The code of the error of a write issued in a read-only transaction.
        /// </summary>
        public const string ReadOnlyViolatedCode = "dataStore.readOnly.violated";

        /// <summary>
        /// The code of the error of an update whose identifier names no stored object of the class of the data access object.
        /// </summary>
        public const string NotFoundCode = "dataStore.notFound";

        /// <summary>
        /// Gives the <see cref="ErrorType.Conflict"/> error of a write that leaves a reference to an object the data store does not hold, or
        /// removes an object that another still references.
        /// </summary>
        /// <param name="classKind">The class kind of the object written.</param>
        /// <param name="id">The identifier of the object written.</param>
        /// <returns>The error, with the code <see cref="ReferenceViolatedCode"/>.</returns>
        public static Error ReferenceViolated(string classKind, Guid id)
        {
            return Error.Conflict(ReferenceViolatedCode,
                $"The write of {classKind} {id} leaves a reference to an object that the data store does not hold, or removes an object that another still references");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Conflict"/> error of a commit that leaves a reference to an object the data store does not hold, or
        /// removes an object that another still references.
        /// </summary>
        /// <param name="constraintName">The name of the violated constraint; when null or blank, the description names no constraint.</param>
        /// <returns>The error, with the code <see cref="ReferenceViolatedCode"/>.</returns>
        public static Error ReferenceViolated(string constraintName)
        {
            return Error.Conflict(ReferenceViolatedCode, $"The commit{DescribeConstraint(constraintName)} leaves a reference to an object that the data store "
                + "does not hold, or removes an object that another still references");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Conflict"/> error of a write that stores a value the data store requires to be unique and already holds.
        /// </summary>
        /// <param name="classKind">The class kind of the object written.</param>
        /// <param name="id">The identifier of the object written.</param>
        /// <returns>The error, with the code <see cref="UniqueViolatedCode"/>.</returns>
        public static Error UniqueViolated(string classKind, Guid id)
        {
            return Error.Conflict(UniqueViolatedCode,
                $"The write of {classKind} {id} stores a value that the data store requires to be unique and already holds");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Conflict"/> error of a commit that stores a value the data store requires to be unique and already holds.
        /// </summary>
        /// <param name="constraintName">The name of the violated constraint; when null or blank, the description names no constraint.</param>
        /// <returns>The error, with the code <see cref="UniqueViolatedCode"/>.</returns>
        public static Error UniqueViolated(string constraintName)
        {
            return Error.Conflict(UniqueViolatedCode,
                $"The commit{DescribeConstraint(constraintName)} stores a value that the data store requires to be unique and already holds");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Conflict"/> error of a write that stores a state a check of the data store refuses: a check constraint
        /// or a validation trigger of the schema.
        /// </summary>
        /// <param name="classKind">The class kind of the object written.</param>
        /// <param name="id">The identifier of the object written.</param>
        /// <returns>The error, with the code <see cref="CheckViolatedCode"/>.</returns>
        public static Error CheckViolated(string classKind, Guid id)
        {
            return Error.Conflict(CheckViolatedCode, $"The write of {classKind} {id} stores a state that a check of the data store refuses");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Conflict"/> error of a commit that stores a state a check of the data store refuses: a check constraint
        /// or a validation trigger of the schema.
        /// </summary>
        /// <param name="constraintName">
        /// The name of the violated constraint; when null or blank, as for a validation trigger, which raises no constraint name, the description
        /// names no constraint.
        /// </param>
        /// <returns>The error, with the code <see cref="CheckViolatedCode"/>.</returns>
        public static Error CheckViolated(string constraintName)
        {
            return Error.Conflict(CheckViolatedCode, $"The commit{DescribeConstraint(constraintName)} stores a state that a check of the data store refuses");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.Unexpected"/> error of a write issued in a read-only transaction.
        /// </summary>
        /// <param name="classKind">The class kind of the object written.</param>
        /// <param name="id">The identifier of the object written.</param>
        /// <returns>The error, with the code <see cref="ReadOnlyViolatedCode"/>.</returns>
        public static Error ReadOnlyViolated(string classKind, Guid id)
        {
            return Error.Unexpected(ReadOnlyViolatedCode, $"The write of {classKind} {id} was issued in a read-only transaction, which accepts no write");
        }

        /// <summary>
        /// Gives the <see cref="ErrorType.NotFound"/> error of an update whose identifier names no stored object of the class.
        /// </summary>
        /// <param name="classKind">The class kind of the data access object.</param>
        /// <param name="id">The identifier of the object to update.</param>
        /// <returns>The error, with the code <see cref="NotFoundCode"/>.</returns>
        public static Error NotFound(string classKind, Guid id)
        {
            return Error.NotFound(NotFoundCode, $"The update of {classKind} {id} found no stored {classKind} with that identifier");
        }

        /// <summary>
        /// Gives the part of a commit error description that names the violated constraint.
        /// </summary>
        /// <param name="constraintName">The name of the violated constraint, or null or blank when the database reported none.</param>
        /// <returns>The constraint clause, or an empty string when <paramref name="constraintName"/> is null or blank.</returns>
        private static string DescribeConstraint(string constraintName)
        {
            return string.IsNullOrWhiteSpace(constraintName) ? string.Empty : $" violates the constraint {constraintName}: it";
        }
    }
}
