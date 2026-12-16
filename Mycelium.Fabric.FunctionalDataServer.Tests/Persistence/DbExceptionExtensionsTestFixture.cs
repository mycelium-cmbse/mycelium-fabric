// ------------------------------------------------------------------------------------------------
//  <copyright file="DbExceptionExtensionsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence
{
    using System;
    using System.Data.Common;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;

    using Npgsql;

    using NUnit.Framework;

    [TestFixture]
    public class DbExceptionExtensionsTestFixture
    {
        private const string ClassKind = "Organization";

        private static readonly Guid Id = Guid.NewGuid();

        [Test]
        public void VerifyTryToDataStoreError()
        {
            Assert.That(() => ((DbException)null).TryToDataStoreError(ClassKind, Id, out _), Throws.ArgumentNullException);

            var reference = MapWrite(CreateException("23503"));
            var unique = MapWrite(CreateException("23505"));
            var exclusion = MapWrite(CreateException("23P01"));
            var check = MapWrite(CreateException("23514"));
            var readOnly = MapWrite(CreateException("25006"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reference.IsMapped, Is.True);
                Assert.That(reference.Error.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(reference.Error.Code, Is.EqualTo(DataStoreErrors.ReferenceViolatedCode));
                Assert.That(reference.Error.Description, Does.Contain($"{ClassKind} {Id}").And.Contain("reference"));
                Assert.That(unique.IsMapped, Is.True);
                Assert.That(unique.Error.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(unique.Error.Code, Is.EqualTo(DataStoreErrors.UniqueViolatedCode));
                Assert.That(unique.Error.Description, Does.Contain($"{ClassKind} {Id}").And.Contain("unique"));
                Assert.That(exclusion.IsMapped, Is.True);
                Assert.That(exclusion.Error.Code, Is.EqualTo(DataStoreErrors.UniqueViolatedCode));
                Assert.That(check.IsMapped, Is.True);
                Assert.That(check.Error.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(check.Error.Code, Is.EqualTo(DataStoreErrors.CheckViolatedCode));
                Assert.That(check.Error.Description, Is.EqualTo($"The write of {ClassKind} {Id} stores a state that a check of the data store refuses"));
                Assert.That(readOnly.IsMapped, Is.True);
                Assert.That(readOnly.Error.Type, Is.EqualTo(ErrorType.Unexpected));
                Assert.That(readOnly.Error.Code, Is.EqualTo(DataStoreErrors.ReadOnlyViolatedCode));
                Assert.That(readOnly.Error.Description, Does.Contain($"{ClassKind} {Id}").And.Contain("read-only"));
                Assert.That(MapWrite(CreateException("23502")).IsMapped, Is.False);
                Assert.That(MapWrite(CreateException("40001")).IsMapped, Is.False);
                Assert.That(MapWrite(CreateException(null)).IsMapped, Is.False);
                Assert.That(reference.Error.Description, Does.Not.EndWith("."));
            }
        }

        [Test]
        public void VerifyTryToCommitError()
        {
            Assert.That(() => ((DbException)null).TryToCommitError(out _), Throws.ArgumentNullException);

            var reference = MapCommit(CreatePostgresException("23503", "functional_project_id_policy_fkey"));
            var unique = MapCommit(CreatePostgresException("23505", "organization_name_key"));
            var exclusion = MapCommit(CreatePostgresException("23P01", "organization_name_excl"));
            var check = MapCommit(CreatePostgresException("23514", "organization_name_check"));
            var unnamedCheck = MapCommit(CreatePostgresException("23514", null));
            var unnamed = MapCommit(CreateException("23505"));
            var blank = MapCommit(CreatePostgresException("23503", " "));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(reference.IsMapped, Is.True);
                Assert.That(reference.Error.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(reference.Error.Code, Is.EqualTo(DataStoreErrors.ReferenceViolatedCode));
                Assert.That(reference.Error.Description, Does.Contain("functional_project_id_policy_fkey"));
                Assert.That(unique.IsMapped, Is.True);
                Assert.That(unique.Error.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(unique.Error.Code, Is.EqualTo(DataStoreErrors.UniqueViolatedCode));
                Assert.That(unique.Error.Description, Does.Contain("organization_name_key"));
                Assert.That(exclusion.IsMapped, Is.True);
                Assert.That(exclusion.Error.Code, Is.EqualTo(DataStoreErrors.UniqueViolatedCode));
                Assert.That(exclusion.Error.Description, Does.Contain("organization_name_excl"));
                Assert.That(check.IsMapped, Is.True);
                Assert.That(check.Error.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(check.Error.Code, Is.EqualTo(DataStoreErrors.CheckViolatedCode));

                Assert.That(check.Error.Description,
                    Is.EqualTo("The commit violates the constraint organization_name_check: it stores a state that a check of the data store refuses"));

                Assert.That(unnamedCheck.IsMapped, Is.True);
                Assert.That(unnamedCheck.Error.Type, Is.EqualTo(ErrorType.Conflict));
                Assert.That(unnamedCheck.Error.Code, Is.EqualTo(DataStoreErrors.CheckViolatedCode));
                Assert.That(unnamedCheck.Error.Description, Is.EqualTo("The commit stores a state that a check of the data store refuses"));
                Assert.That(unnamed.IsMapped, Is.True);
                Assert.That(unnamed.Error.Code, Is.EqualTo(DataStoreErrors.UniqueViolatedCode));
                Assert.That(unnamed.Error.Description, Does.Not.Contain("constraint"));
                Assert.That(blank.Error.Description, Does.Not.Contain("constraint"));
                Assert.That(MapCommit(CreatePostgresException("25006", null)).IsMapped, Is.False);
                Assert.That(MapCommit(CreateException("40001")).IsMapped, Is.False);
                Assert.That(MapCommit(CreateException(null)).IsMapped, Is.False);
            }
        }

        private static DbException CreateException(string sqlState)
        {
            var exception = new Mock<DbException>();
            exception.Setup(dbException => dbException.SqlState).Returns(sqlState);

            return exception.Object;
        }

        private static PostgresException CreatePostgresException(string sqlState, string constraintName)
        {
            return new PostgresException("refused", "ERROR", "ERROR", sqlState, constraintName: constraintName);
        }

        private static (bool IsMapped, Error Error) MapWrite(DbException exception)
        {
            var isMapped = exception.TryToDataStoreError(ClassKind, Id, out var error);

            return (isMapped, error);
        }

        private static (bool IsMapped, Error Error) MapCommit(DbException exception)
        {
            var isMapped = exception.TryToCommitError(out var error);

            return (isMapped, error);
        }
    }
}
