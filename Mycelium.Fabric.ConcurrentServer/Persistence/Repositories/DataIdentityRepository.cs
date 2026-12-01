// ------------------------------------------------------------------------------------------------
//  <copyright file="DataIdentityRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Repositories
{
    using System;
    using System.Collections.Generic;
    using System.Data.Common;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using NpgsqlTypes;

    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the reads of the <see cref="IDataIdentityRepository"/> over the <c>data_identity</c> table.
    /// </summary>
    /// <remarks>
    /// The store types an identity by the kind of data it identifies, which a <see cref="DataIdentity"/> does not carry, so an identity is written
    /// with its first version by <see cref="DataVersionRepository.CreateAsync"/>. Identities page by identifier alone.
    /// </remarks>
    public sealed class DataIdentityRepository : RecordRepositoryBase<DataIdentity>, IDataIdentityRepository
    {
        /// <summary>
        /// Gets the SQL of the columns <see cref="ReadRecord"/> reads, the versions of an identity in the order of their commits.
        /// </summary>
        protected override string Columns => """
            data_identity.id,
                ARRAY(SELECT version.version_id FROM sysml2.element_version AS version JOIN sysml2.commit AS version_commit ON version_commit.id = version.commit_id
                      WHERE version.project_id = data_identity.project_id AND version.identity_id = data_identity.id
                      ORDER BY version_commit.created, version.version_id) AS versions
            """;

        /// <summary>
        /// Gets the SQL of the creation timestamp of an identity, which the store does not keep.
        /// </summary>
        protected override string CreatedColumn => KeysetPage.NoTimestamp;

        /// <summary>
        /// Gets the column of each property a filter can narrow the identities by.
        /// </summary>
        protected override IReadOnlyDictionary<string, FilterColumn> FilterColumns { get; } = new Dictionary<string, FilterColumn>
        {
            [IdProperty] = new("data_identity.id", NpgsqlDbType.Uuid)
        };

        /// <summary>
        /// Gets the SQL of the table the identities are read from.
        /// </summary>
        protected override string From => "sysml2.data_identity AS data_identity";

        /// <summary>
        /// Gets the SQL of the identifier of an identity.
        /// </summary>
        protected override string IdColumn => "data_identity.id";

        /// <summary>
        /// Gets the SQL condition that keeps every identity, an identity outliving the deletion of its data.
        /// </summary>
        protected override string LiveCondition => "TRUE";

        /// <summary>
        /// Refuses to create an identity on its own.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The identity.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: an identity is created with its first version, which gives its kind.</exception>
        public override Task<ErrorOr<DataIdentity>> CreateAsync(IDataStoreTransaction transaction, DataIdentity record, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The store types an identity by the kind of its data, so it is created with its first DataVersion.");

        /// <summary>
        /// Refuses to delete an identity.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the identity.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: Systems Modeling API and Services 1.0 §7.2.3 keeps deleted data accessible in previous commits.</exception>
        public override Task<ErrorOr<Deleted>> DeleteAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Systems Modeling API and Services 1.0 §7.2.3 keeps deleted data accessible in previous commits; a commit deletes it.");

        /// <summary>
        /// Refuses to update an identity.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The identity.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: the versions of an identity are those its commits write.</exception>
        public override Task<ErrorOr<DataIdentity>> UpdateAsync(IDataStoreTransaction transaction, DataIdentity record, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The versions of an identity are those its commits write.");

        /// <summary>
        /// Reads the identity of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="DataIdentity"/>.</returns>
        protected override DataIdentity ReadRecord(DbDataReader reader) => new() { Id = reader.GetGuid("id"), Version = reader.GetGuidList("versions") };
    }
}
