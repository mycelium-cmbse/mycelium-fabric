// ------------------------------------------------------------------------------------------------
//  <copyright file="DbExceptionExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System;
    using System.Data.Common;

    using ErrorOr;

    using Npgsql;

    /// <summary>
    /// Translates the failures that the Functional Data database reports into the <see cref="DataStoreErrors"/> that the data access object writes
    /// and the commit return. It is the only type that names a SQL state.
    /// </summary>
    internal static class DbExceptionExtensions
    {
        /// <summary>
        /// The SQL state of a foreign-key violation.
        /// </summary>
        private const string ForeignKeyViolation = "23503";

        /// <summary>
        /// The SQL state of a uniqueness violation.
        /// </summary>
        private const string UniqueViolation = "23505";

        /// <summary>
        /// The SQL state of a check violation, which the check constraints and the validation triggers of the schema raise.
        /// </summary>
        private const string CheckViolation = "23514";

        /// <summary>
        /// The SQL state of an exclusion violation, which the exclusion constraints that enforce uniqueness raise.
        /// </summary>
        private const string ExclusionViolation = "23P01";

        /// <summary>
        /// The SQL state of a write issued in a read-only transaction.
        /// </summary>
        private const string ReadOnlySqlTransaction = "25006";

        /// <param name="exception">The <see cref="DbException"/> that is translated.</param>
        extension(DbException exception)
        {
            /// <summary>
            /// Translates the failure of a data access object write into the data-store error that names the object written.
            /// </summary>
            /// <param name="classKind">The class kind of the object written.</param>
            /// <param name="id">The identifier of the object written.</param>
            /// <param name="error">
            /// The <see cref="DataStoreErrors.ReferenceViolated(string, Guid)"/>, <see cref="DataStoreErrors.UniqueViolated(string, Guid)"/>,
            /// <see cref="DataStoreErrors.CheckViolated(string, Guid)"/> or <see cref="DataStoreErrors.ReadOnlyViolated"/> error the failure maps to;
            /// the default <see cref="Error"/> when it maps to none.
            /// </param>
            /// <returns><see langword="true"/> when the SQL state of the failure maps to a data-store error.</returns>
            /// <exception cref="ArgumentNullException">The exception is null.</exception>
            public bool TryToDataStoreError(string classKind, Guid id, out Error error)
            {
                ArgumentNullException.ThrowIfNull(exception);

                Error? mapped = exception.SqlState switch
                {
                    ForeignKeyViolation => DataStoreErrors.ReferenceViolated(classKind, id),
                    UniqueViolation or ExclusionViolation => DataStoreErrors.UniqueViolated(classKind, id),
                    CheckViolation => DataStoreErrors.CheckViolated(classKind, id),
                    ReadOnlySqlTransaction => DataStoreErrors.ReadOnlyViolated(classKind, id),
                    _ => null
                };

                error = mapped.GetValueOrDefault();

                return mapped.HasValue;
            }

            /// <summary>
            /// Translates the failure of a commit into the data-store error that names the violated constraint, as the Npgsql
            /// <see cref="PostgresException"/> reports it.
            /// </summary>
            /// <param name="error">
            /// The <see cref="DataStoreErrors.ReferenceViolated(string)"/>, <see cref="DataStoreErrors.UniqueViolated(string)"/> or
            /// <see cref="DataStoreErrors.CheckViolated(string)"/> error the failure maps to; the default <see cref="Error"/> when it maps to none.
            /// </param>
            /// <returns>
            /// <see langword="true"/> when the SQL state of the failure maps to a data-store error; <see langword="false"/> for any other state,
            /// including that of a write in a read-only transaction.
            /// </returns>
            /// <exception cref="ArgumentNullException">The exception is null.</exception>
            public bool TryToCommitError(out Error error)
            {
                ArgumentNullException.ThrowIfNull(exception);

                var constraintName = (exception as PostgresException)?.ConstraintName;

                Error? mapped = exception.SqlState switch
                {
                    ForeignKeyViolation => DataStoreErrors.ReferenceViolated(constraintName),
                    UniqueViolation or ExclusionViolation => DataStoreErrors.UniqueViolated(constraintName),
                    CheckViolation => DataStoreErrors.CheckViolated(constraintName),
                    _ => null
                };

                error = mapped.GetValueOrDefault();

                return mapped.HasValue;
            }
        }
    }
}
