// ------------------------------------------------------------------------------------------------
//  <copyright file="DataVersionRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Pim
{
    using System;
    using System.Collections.Generic;
    using System.Data.Common;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Data;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.Common;
    using SysML2.NET.Core;
    using SysML2.NET.PIM.DTO;

    /// <summary>
    /// Implements the <see cref="IDataVersionRepository"/> over <c>element_version</c> and the tables the <see cref="IDataDao"/> of each kind writes.
    /// </summary>
    /// <remarks>
    /// Versions page by the creation timestamp of their commit.
    /// </remarks>
    public sealed class DataVersionRepository : RecordRepositoryBase<DataVersion>, IDataVersionRepository
    {
        /// <summary>
        /// The query that reads the project of each of the commits <c>@commit_ids</c>.
        /// </summary>
        private const string CommitProjectsSql = "SELECT id, project_id FROM sysml2.commit WHERE id = ANY(@commit_ids)";

        /// <summary>
        /// The query that reads the project and the kind of each of the identities <c>@identity_ids</c> the store holds.
        /// </summary>
        private const string IdentitiesSql = "SELECT id, project_id, class_kind FROM sysml2.data_identity WHERE id = ANY(@identity_ids)";

        /// <summary>
        /// The query that takes, in identifier order, the key share lock a usage of each of the projects <c>@used_project_ids</c> needs.
        /// </summary>
        /// <remarks>
        /// Taken before the change writes anything: a reference to the used project's data, written first, would hold a lock that a concurrent
        /// deletion of that project waits on while the usage waits on the deletion's lock on the project.
        /// </remarks>
        private const string LockUsedProjectsSql = "SELECT id FROM sysml2.project WHERE id = ANY(@used_project_ids) ORDER BY id FOR KEY SHARE";

        /// <summary>
        /// The statement that creates the identities of the data a change creates for the first time, unless a concurrent change already has.
        /// </summary>
        /// <remarks>
        /// The identities are inserted in the order of their identifiers, so two changes that create some of the same identities wait on each other
        /// instead of deadlocking. The conflict has no target because <c>data_identity</c> is unique on both (<c>id</c>) and (<c>id</c>, <c>class_kind</c>).
        /// </remarks>
        private const string InsertIdentitiesSql = """
            INSERT INTO sysml2.data_identity (id, project_id, class_kind)
            SELECT identity.id, identity.project_id, identity.class_kind
            FROM unnest(@identity_ids, @project_ids, @class_kinds) AS identity(id, project_id, class_kind)
            ORDER BY identity.id
            ON CONFLICT DO NOTHING;
            """;

        /// <summary>
        /// The query that reads the identities <c>@identity_ids</c> a concurrent change created for another project or another kind.
        /// </summary>
        private const string ConflictingIdentitiesSql = """
            SELECT identity.id, identity.project_id, identity.class_kind
            FROM sysml2.data_identity AS identity
            JOIN unnest(@identity_ids, @project_ids, @class_kinds) AS requested(id, project_id, class_kind) ON requested.id = identity.id
            WHERE identity.project_id <> requested.project_id OR identity.class_kind <> requested.class_kind;
            """;

        /// <summary>
        /// Initializes a new instance of the <see cref="DataVersionRepository"/> class.
        /// </summary>
        /// <param name="dataDaoProvider">The <see cref="IDataDaoProvider"/> that resolves the data access object of each kind of data.</param>
        /// <param name="dataPayloadReader">The <see cref="IDataPayloadReader"/> that reads the payloads of the versions.</param>
        /// <param name="logger">The <see cref="ILogger{TCategoryName}"/> that summarizes each change written.</param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="dataDaoProvider"/>, <paramref name="dataPayloadReader"/> or <paramref name="logger"/> is <c>null</c>.
        /// </exception>
        public DataVersionRepository(IDataDaoProvider dataDaoProvider, IDataPayloadReader dataPayloadReader, ILogger<DataVersionRepository> logger)
        {
            this.DataDaoProvider = dataDaoProvider ?? throw new ArgumentNullException(nameof(dataDaoProvider));
            this.DataPayloadReader = dataPayloadReader ?? throw new ArgumentNullException(nameof(dataPayloadReader));
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the SQL of the columns <see cref="ReadRecord"/> reads.
        /// </summary>
        protected override string Columns =>
            "data_version.version_id AS id, data_version.project_id, data_version.identity_id, data_version.commit_id, data_version.class_kind, data_version.tombstone";

        /// <summary>
        /// Gets the SQL of the creation timestamp of the commit of a version.
        /// </summary>
        protected override string CreatedColumn => "version_commit.created";

        /// <summary>
        /// Gets the column of each property a filter can narrow the versions by.
        /// </summary>
        protected override IReadOnlyDictionary<string, FilterColumn> FilterColumns { get; } = new Dictionary<string, FilterColumn>
        {
            [IdProperty] = new("data_version.version_id", NpgsqlDbType.Uuid),
            ["commit"] = new("data_version.commit_id", NpgsqlDbType.Uuid),
            ["identity"] = new("data_version.identity_id", NpgsqlDbType.Uuid)
        };

        /// <summary>
        /// Gets the SQL of the tables the versions are read from.
        /// </summary>
        protected override string From => "sysml2.element_version AS data_version JOIN sysml2.commit AS version_commit ON version_commit.id = data_version.commit_id";

        /// <summary>
        /// Gets the SQL of the identifier of a version.
        /// </summary>
        protected override string IdColumn => "data_version.version_id";

        /// <summary>
        /// Gets the SQL condition that keeps every version, a version being append-only.
        /// </summary>
        protected override string LiveCondition => "TRUE";

        /// <summary>
        /// Gets the <see cref="IDataDaoProvider"/> that resolves the data access object of each kind of data.
        /// </summary>
        private IDataDaoProvider DataDaoProvider { get; }

        /// <summary>
        /// Gets the <see cref="IDataPayloadReader"/> that reads the payloads of the versions.
        /// </summary>
        private IDataPayloadReader DataPayloadReader { get; }

        /// <summary>
        /// Gets the <see cref="ILogger{TCategoryName}"/> that summarizes each change written.
        /// </summary>
        private ILogger<DataVersionRepository> Logger { get; }

        /// <summary>
        /// Writes one version at its commit, with its identity when the store does not hold it yet.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The version, with its identifier, identity and commit; one without payload is a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The written version, or the errors <see cref="CreateChangeAsync"/> reports.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="record"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>, the version has no identity, or its payload is of no stored type.
        /// </exception>
        public override async Task<ErrorOr<DataVersion>> CreateAsync(IDataStoreTransaction transaction, DataVersion record, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(record);

            var created = await this.CreateChangeAsync(transaction, [record], cancellationToken);

            return created.IsError ? created.Errors : record;
        }

        /// <summary>
        /// Writes the versions of a change, with one statement per kind of data, after the identities the store does not hold yet.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="records">The versions, each with its identifier, identity and commit; one without payload is a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The outcome of the operation, <see cref="ErrorType.Validation"/> when the commit of a version does not exist, when a version deletes an
        /// identity the store does not hold, when its identity belongs to another project or when its payload is of another kind than its identity,
        /// or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="records"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>, a version has no identity, or a payload is of no stored type.
        /// </exception>
        public async Task<ErrorOr<Success>> CreateChangeAsync(IDataStoreTransaction transaction, IReadOnlyList<DataVersion> records, CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(records);

            if (records.Any(record => record?.Identity == null))
            {
                throw new ArgumentException("Every version of a change names its identity.", nameof(records));
            }

            var written = await this.WriteChangeAsync(sqlTransaction, records, cancellationToken);

            if (this.Logger.IsEnabled(LogLevel.Debug))
            {
                if (written.IsError)
                {
                    this.Logger.LogDebug("Writing a change of {VersionCount} versions failed with {ErrorCount} errors", records.Count, written.Errors.Count);
                }
                else
                {
                    this.Logger.LogDebug("Wrote a change of {VersionCount} versions in {BatchCount} batches, creating {CreatedIdentityCount} identities and adopting "
                                         + "{AdoptedIdentityCount} that a concurrent change created first", records.Count, written.Value.BatchCount,
                        written.Value.CreatedIdentityCount, written.Value.AdoptedIdentityCount);
                }
            }

            return written.IsError ? written.Errors : Result.Success;
        }

        /// <summary>
        /// Creates the identities of the given data that the store does not hold yet, verifying the others belong to the project and have their kind.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the data belongs to.</param>
        /// <param name="payloads">The data.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The outcome of the operation, <see cref="ErrorType.Validation"/> when an identity belongs to another project or is of another kind than its data,
        /// or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="payloads"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>, or a payload is of no stored type.</exception>
        public async Task<ErrorOr<Success>> CreateIdentitiesAsync(IDataStoreTransaction transaction, Guid projectId, IReadOnlyList<IData> payloads,
            CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(payloads);

            if (payloads.Count == 0)
            {
                return Result.Success;
            }

            var known = await sqlTransaction.ExecuteReaderAsync(IdentitiesSql,
                [new NpgsqlParameter<Guid[]>("identity_ids", [.. payloads.Select(payload => payload.Id).Distinct()])], ReadIdentity, cancellationToken);

            if (known.IsError)
            {
                return known.Errors;
            }

            var knownIdentities = known.Value.ToDictionary(identity => identity.Id);
            var requested = payloads.DistinctBy(payload => payload.Id)
                .Select(payload => new StoredIdentity(payload.Id, projectId, this.DataDaoProvider.Resolve(payload.GetType()).ClassKind))
                .ToList();

            var mismatch = requested.Where(identity => knownIdentities.ContainsKey(identity.Id))
                .Select(identity => VerifyIdentity(knownIdentities[identity.Id], projectId, identity.ClassKind))
                .FirstOrDefault(verified => verified.IsError);

            if (mismatch.IsError)
            {
                return mismatch.Errors;
            }

            List<StoredIdentity> created = [.. requested.Where(identity => !knownIdentities.ContainsKey(identity.Id))];

            if (created.Count == 0)
            {
                return Result.Success;
            }

            var inserted = await InsertIdentitiesAsync(sqlTransaction, created, cancellationToken);

            return inserted.IsError ? inserted.Errors : Result.Success;
        }

        /// <summary>
        /// Refuses to delete a version.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="recordId">The identifier of the version.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: a version is append-only; a deletion is a new version without payload.</exception>
        public override Task<ErrorOr<Deleted>> DeleteAsync(IDataStoreTransaction transaction, Guid recordId, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Systems Modeling API and Services 1.0 §7.1.2 makes a DataVersion append-only: a deletion is a version without payload.");

        /// <summary>
        /// Reads the versions of a project with the given identifiers, with their payloads.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="projectId">The identifier of the project the versions belong to.</param>
        /// <param name="versionIds">The identifiers of the versions.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions found, none for an identifier the project has no version of, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="versionIds"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<IReadOnlyList<DataVersion>>> ReadByIdsAsync(IDataStoreTransaction transaction, Guid projectId, IReadOnlyCollection<Guid> versionIds,
            CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(versionIds);

            if (versionIds.Count == 0)
            {
                return Array.Empty<DataVersion>();
            }

            var sql = $"SELECT {this.Columns} FROM {this.From} WHERE data_version.project_id = @project_id AND {this.IdColumn} = ANY(@version_ids)";

            var records = await sqlTransaction.ExecuteReaderAsync(sql,
                [CreateParameter("project_id", NpgsqlDbType.Uuid, projectId), new NpgsqlParameter<Guid[]>("version_ids", [.. versionIds.Distinct()])], this.ReadRecord,
                cancellationToken);

            return records.IsError ? records.Errors : await this.CompleteAsync(sqlTransaction, records.Value, cancellationToken);
        }

        /// <summary>
        /// Refuses to update a version.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="record">The version.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: a version belongs to an immutable commit.</exception>
        public override Task<ErrorOr<DataVersion>> UpdateAsync(IDataStoreTransaction transaction, DataVersion record, CancellationToken cancellationToken) =>
            throw new NotSupportedException("Systems Modeling API and Services 1.0 §7.1.2 makes a commit, and so its change, immutable.");

        /// <summary>
        /// Reads the payloads of the versions that have one.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="records">The versions, each carrying the location of its payload.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The versions with their payloads, or the errors the store raised.</returns>
        protected override async Task<ErrorOr<IReadOnlyList<DataVersion>>> CompleteAsync(ISqlTransaction transaction, IReadOnlyList<DataVersion> records,
            CancellationToken cancellationToken)
        {
            List<StoredVersion> stored = [.. records.Select(record => record.Payload).OfType<StoredPayload>().Select(payload => payload.Version)];

            var payloads = await this.DataPayloadReader.ReadAsync(transaction, stored, cancellationToken);

            if (payloads.IsError)
            {
                return payloads.Errors;
            }

            foreach (var record in records)
            {
                record.Payload = record.Payload == null ? null : payloads.Value.GetValueOrDefault(record.Id);
            }

            DataVersion[] completed = [.. records];

            return completed;
        }

        /// <summary>
        /// Reads the version of the current row, its payload to be read by <see cref="CompleteAsync"/>.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="DataVersion"/>.</returns>
        protected override DataVersion ReadRecord(DbDataReader reader)
        {
            var version = new StoredVersion(reader.GetGuid("project_id"), reader.GetGuid("id"), reader.GetGuid("identity_id"), (ClassKind)reader.GetInt16("class_kind"));

            return new DataVersion
            {
                Id = version.VersionId,
                Commit = reader.GetGuid("commit_id"),
                Identity = new DataIdentity { Id = version.IdentityId },
                Payload = reader.GetBoolean("tombstone") ? null : new StoredPayload(version)
            };
        }

        /// <summary>
        /// Creates the parameters that describe identities, aligned by position.
        /// </summary>
        /// <param name="identities">The identities.</param>
        /// <returns>The <c>identity_ids</c>, <c>project_ids</c> and <c>class_kinds</c> parameters.</returns>
        private static List<NpgsqlParameter> CreateIdentityParameters(IReadOnlyList<StoredIdentity> identities) =>
        [
            new NpgsqlParameter<Guid[]>("identity_ids", [.. identities.Select(identity => identity.Id)]),
            new NpgsqlParameter<Guid[]>("project_ids", [.. identities.Select(identity => identity.ProjectId)]),
            new NpgsqlParameter<short[]>("class_kinds", [.. identities.Select(identity => (short)identity.ClassKind)])
        ];

        /// <summary>
        /// Creates the identities a change creates for the first time, and verifies the ones a concurrent change created first.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="identities">The identities, each with the project and the kind the change gives it.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The number of identities this change inserted, <see cref="ErrorType.Validation"/> when a concurrent change created one of the identities
        /// for another project or another kind, or the errors the store raised.
        /// </returns>
        private static async Task<ErrorOr<int>> InsertIdentitiesAsync(ISqlTransaction transaction, IReadOnlyList<StoredIdentity> identities,
            CancellationToken cancellationToken)
        {
            var inserted = await transaction.ExecuteNonQueryAsync(InsertIdentitiesSql, CreateIdentityParameters(identities), cancellationToken);

            if (inserted.IsError)
            {
                return inserted.Errors;
            }

            var conflicting = await transaction.ExecuteReaderAsync(ConflictingIdentitiesSql, CreateIdentityParameters(identities), ReadIdentity, cancellationToken);

            if (conflicting.IsError)
            {
                return conflicting.Errors;
            }

            if (conflicting.Value.Count == 0)
            {
                return inserted.Value;
            }

            var requested = identities.First(identity => identity.Id == conflicting.Value[0].Id);

            return VerifyIdentity(conflicting.Value[0], requested.ProjectId, requested.ClassKind).Errors;
        }

        /// <summary>
        /// Reads the identity of the current row.
        /// </summary>
        /// <param name="reader">The <see cref="DbDataReader"/> positioned on the row.</param>
        /// <returns>The <see cref="StoredIdentity"/>.</returns>
        private static StoredIdentity ReadIdentity(DbDataReader reader) =>
            new(reader.GetGuid("id"), reader.GetGuid("project_id"), (ClassKind)reader.GetInt16("class_kind"));

        /// <summary>
        /// Verifies that a stored identity can be versioned in a project with data of a kind.
        /// </summary>
        /// <param name="identity">The stored identity.</param>
        /// <param name="projectId">The identifier of the project the version is written in.</param>
        /// <param name="classKind">The kind of the data, or <c>null</c> for a deletion.</param>
        /// <returns>Success, or <see cref="ErrorType.Validation"/> when the identity belongs to another project or identifies another kind.</returns>
        private static ErrorOr<Success> VerifyIdentity(StoredIdentity identity, Guid projectId, ClassKind? classKind)
        {
            if (identity.ProjectId != projectId)
            {
                return Error.Validation("dataVersion.identity.project", $"The identity {identity.Id} belongs to project {identity.ProjectId}, not to project {projectId}.");
            }

            if (classKind.HasValue && classKind != identity.ClassKind)
            {
                return Error.Validation("dataVersion.identity.kind", $"The identity {identity.Id} identifies a {identity.ClassKind}, so it cannot version a {classKind}.");
            }

            return Result.Success;
        }

        /// <summary>
        /// Resolves the project a version is written in and the data access object that writes it, noting the identity it creates.
        /// </summary>
        /// <param name="record">The version.</param>
        /// <param name="projectByCommit">The project of each commit of the change that exists.</param>
        /// <param name="knownIdentities">The identities of the change the store holds.</param>
        /// <param name="newIdentities">The identities the change creates, to which a created identity is added.</param>
        /// <returns>The project and the <see cref="IDataDao"/>, or the validation error of the version.</returns>
        private ErrorOr<(Guid ProjectId, IDataDao Dao)> ResolveTarget(DataVersion record, Dictionary<Guid, Guid> projectByCommit,
            Dictionary<Guid, StoredIdentity> knownIdentities, Dictionary<Guid, StoredIdentity> newIdentities)
        {
            if (!projectByCommit.TryGetValue(record.Commit, out var projectId))
            {
                return Error.Validation("dataVersion.commit.unknown", $"The commit {record.Commit} of the DataVersion {record.Id} does not exist.");
            }

            var identityId = record.Identity.Id;
            var dao = record.Payload == null ? null : this.DataDaoProvider.Resolve(record.Payload.GetType());
            var identity = knownIdentities.GetValueOrDefault(identityId) ?? newIdentities.GetValueOrDefault(identityId);

            if (identity is null && dao is null)
            {
                return Error.Validation("dataVersion.identity.unknown", $"The DataVersion {record.Id} deletes the identity {identityId}, which does not exist.");
            }

            if (identity is null)
            {
                newIdentities[identityId] = new StoredIdentity(identityId, projectId, dao.ClassKind);

                return (projectId, dao);
            }

            var verified = VerifyIdentity(identity, projectId, dao?.ClassKind);

            return verified.IsError ? verified.Errors : (projectId, dao ?? this.DataDaoProvider.Resolve(identity.ClassKind));
        }

        /// <summary>
        /// Writes the versions of a change, with the identities the store does not hold yet.
        /// </summary>
        /// <param name="sqlTransaction">The <see cref="ISqlTransaction"/> the operation takes part in.</param>
        /// <param name="records">The versions, each with its identifier, identity and commit; one without payload is a deletion.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>What was written, or the errors that prevented it.</returns>
        private async Task<ErrorOr<WrittenChange>> WriteChangeAsync(ISqlTransaction sqlTransaction, IReadOnlyList<DataVersion> records, CancellationToken cancellationToken)
        {
            var projects = await sqlTransaction.ExecuteReaderAsync(CommitProjectsSql,
                [new NpgsqlParameter<Guid[]>("commit_ids", [.. records.Select(record => record.Commit).Distinct()])],
                reader => (CommitId: reader.GetGuid("id"), ProjectId: reader.GetGuid("project_id")), cancellationToken);

            if (projects.IsError)
            {
                return projects.Errors;
            }

            Guid[] usedProjectIds = [.. records.Select(record => record.Payload).OfType<ProjectUsage>().Select(usage => usage.UsedProject).Distinct()];

            if (usedProjectIds.Length != 0)
            {
                var locked = await sqlTransaction.ExecuteReaderAsync(LockUsedProjectsSql, [new NpgsqlParameter<Guid[]>("used_project_ids", usedProjectIds)],
                    reader => reader.GetGuid(0), cancellationToken);

                if (locked.IsError)
                {
                    return locked.Errors;
                }
            }

            var identities = await sqlTransaction.ExecuteReaderAsync(IdentitiesSql,
                [new NpgsqlParameter<Guid[]>("identity_ids", [.. records.Select(record => record.Identity.Id).Distinct()])], ReadIdentity, cancellationToken);

            if (identities.IsError)
            {
                return identities.Errors;
            }

            var projectByCommit = projects.Value.ToDictionary(row => row.CommitId, row => row.ProjectId);
            var knownIdentities = identities.Value.ToDictionary(identity => identity.Id);
            Dictionary<Guid, StoredIdentity> newIdentities = [];
            List<(DataVersion Version, Guid ProjectId, IDataDao Dao)> targets = [];

            foreach (var record in records)
            {
                var target = this.ResolveTarget(record, projectByCommit, knownIdentities, newIdentities);

                if (target.IsError)
                {
                    return target.Errors;
                }

                targets.Add((record, target.Value.ProjectId, target.Value.Dao));
            }

            var createdIdentityCount = 0;

            if (newIdentities.Count != 0)
            {
                var identitiesCreated = await InsertIdentitiesAsync(sqlTransaction, [.. newIdentities.Values], cancellationToken);

                if (identitiesCreated.IsError)
                {
                    return identitiesCreated.Errors;
                }

                createdIdentityCount = identitiesCreated.Value;
            }

            var batches = targets.GroupBy(target => (target.ProjectId, target.Dao.ClassKind)).ToList();

            foreach (var batch in batches)
            {
                var written = await batch.First().Dao.WriteAsync(sqlTransaction, batch.Key.ProjectId, [.. batch.Select(target => target.Version)], cancellationToken);

                if (written.IsError)
                {
                    return written.Errors;
                }
            }

            return new WrittenChange(batches.Count, createdIdentityCount, newIdentities.Count - createdIdentityCount);
        }

        /// <summary>
        /// Describes a data identity: the project that owns it and the kind of the data it identifies.
        /// </summary>
        /// <param name="Id">The identifier of the identity.</param>
        /// <param name="ProjectId">The identifier of the project that owns it.</param>
        /// <param name="ClassKind">The kind of the data it identifies.</param>
        private sealed record StoredIdentity(Guid Id, Guid ProjectId, ClassKind ClassKind);

        /// <summary>
        /// Counts what a change wrote.
        /// </summary>
        /// <param name="BatchCount">The number of statements the versions were written in, one per project and kind.</param>
        /// <param name="CreatedIdentityCount">The number of identities the change created.</param>
        /// <param name="AdoptedIdentityCount">The number of identities new to the change that a concurrent change created first.</param>
        private readonly record struct WrittenChange(int BatchCount, int CreatedIdentityCount, int AdoptedIdentityCount);

        /// <summary>
        /// Stands for the payload of a version until <see cref="CompleteAsync"/> reads it.
        /// </summary>
        /// <param name="version">The <see cref="StoredVersion"/> that locates the payload.</param>
        private sealed class StoredPayload(StoredVersion version) : IData
        {
            /// <summary>
            /// Gets or sets the identifier of the data identity of the payload.
            /// </summary>
            public Guid Id { get; set; } = version.IdentityId;

            /// <summary>
            /// Gets the <see cref="StoredVersion"/> that locates the payload.
            /// </summary>
            public StoredVersion Version { get; } = version;
        }
    }
}
