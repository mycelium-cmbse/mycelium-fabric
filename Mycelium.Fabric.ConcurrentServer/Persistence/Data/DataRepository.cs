// ------------------------------------------------------------------------------------------------
//  <copyright file="DataRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Data
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.PSM;

    /// <summary>
    /// Implements the <see cref="IDataRepository"/> over the state of a commit and the <see cref="IDataDao"/> of each kind of data.
    /// </summary>
    /// <remarks>
    /// Only non-derived properties are stored, so no read here selects on a derived value: the services compute those from the assembled elements.
    /// </remarks>
    public sealed class DataRepository : VersionedDataRepositoryBase, IDataRepository
    {
        /// <summary>
        /// The query that reads the identities of the data that relate to the elements <c>@element_ids</c> at the commit <c>@commit_id</c>,
        /// through the target of a relationship or the element end of an external relationship, transitively.
        /// </summary>
        private const string DependentClosureSql = $"""
            WITH RECURSIVE state AS MATERIALIZED (
                SELECT state_commit.project_id, data_version.identity_id, data_version.version_id
                FROM {StateAtCommit}
                WHERE state_commit.id = @commit_id
            ), incoming AS MATERIALIZED (
                SELECT state.identity_id, link.target_identity
                FROM state JOIN sysml2.relationship_target AS link ON link.project_id = state.project_id AND link.version_id = state.version_id
                UNION ALL
                SELECT state.identity_id, link.target_identity
                FROM state JOIN sysml2.dependency_supplier AS link ON link.project_id = state.project_id AND link.version_id = state.version_id
                UNION ALL
                SELECT state.identity_id, link.element_end
                FROM state JOIN sysml2.external_relationship_version AS link ON link.project_id = state.project_id AND link.version_id = state.version_id
            ), closure (identity_id) AS (
                SELECT unnest(@element_ids)
                UNION
                SELECT incoming.identity_id FROM closure JOIN incoming ON incoming.target_identity = closure.identity_id
            )
            SELECT closure.identity_id FROM closure WHERE closure.identity_id <> ALL(@element_ids);
            """;

        /// <summary>
        /// Initializes a new instance of the <see cref="DataRepository"/> class.
        /// </summary>
        /// <param name="dataDaoProvider">The <see cref="IDataDaoProvider"/> that tells the kinds of each type of data.</param>
        /// <param name="dataPayloadReader">The <see cref="IDataPayloadReader"/> that reads the payloads of the versions.</param>
        /// <exception cref="ArgumentNullException"><paramref name="dataDaoProvider"/> or <paramref name="dataPayloadReader"/> is <c>null</c>.</exception>
        public DataRepository(IDataDaoProvider dataDaoProvider, IDataPayloadReader dataPayloadReader) : base(dataPayloadReader)
        {
            this.DataDaoProvider = dataDaoProvider ?? throw new ArgumentNullException(nameof(dataDaoProvider));
        }

        /// <summary>
        /// Gets the <see cref="IDataDaoProvider"/> that tells the kinds of each type of data.
        /// </summary>
        private IDataDaoProvider DataDaoProvider { get; }

        /// <summary>
        /// Reads one page of the data of a given type as it stands at a commit, ordered by identifier.
        /// </summary>
        /// <typeparam name="TData">The type of data that is read.</typeparam>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the data is read at.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of data, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public Task<ErrorOr<PagedResult<TData>>> ReadAsync<TData>(IDataStoreTransaction transaction, Guid commitId, QueryParameters queryParameters,
            CancellationToken cancellationToken) where TData : class, IData
        {
            return this.ReadDataPageAsync<TData>(transaction, commitId, "TRUE", [], queryParameters, cancellationToken);
        }

        /// <summary>
        /// Reads the data with the given identifier as it stands at a commit.
        /// </summary>
        /// <typeparam name="TData">The type of data that is read.</typeparam>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the data is read at.</param>
        /// <param name="dataId">The identifier of the data.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The data, <see cref="ErrorType.NotFound"/> when the commit does not exist or when no data of the type has the identifier at it, or the
        /// errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<TData>> ReadByIdAsync<TData>(IDataStoreTransaction transaction, Guid commitId, Guid dataId, CancellationToken cancellationToken)
            where TData : class, IData
        {
            var data = await this.ReadByIdsAsync<TData>(transaction, commitId, [dataId], cancellationToken);

            if (data.IsError)
            {
                return data.Errors;
            }

            return data.Value.Count == 0
                ? Error.NotFound("data.notFound", $"No {typeof(TData).Name} {dataId} exists at commit {commitId}.")
                : data.Value[0];
        }

        /// <summary>
        /// Reads, in one query, the data with any of the given identifiers as it stands at a commit.
        /// </summary>
        /// <typeparam name="TData">The type of data that is read.</typeparam>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the data is read at.</param>
        /// <param name="dataIds">The identifiers of the data.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The data of the type that exists at the commit, none for an identifier that does not, <see cref="ErrorType.NotFound"/> when the commit
        /// does not exist, or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="dataIds"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<IReadOnlyList<TData>>> ReadByIdsAsync<TData>(IDataStoreTransaction transaction, Guid commitId, IReadOnlyCollection<Guid> dataIds,
            CancellationToken cancellationToken) where TData : class, IData
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(dataIds);

            var parameters = await ReadStateParametersAsync(sqlTransaction, commitId, cancellationToken);

            if (parameters.IsError)
            {
                return parameters.Errors;
            }

            var versions = await this.ReadVersionsAsync(sqlTransaction, $"SELECT {StoredColumns} FROM {IdentitiesAtCommit} WHERE state_commit.id = @commit_id",
                [.. parameters.Value, new NpgsqlParameter<Guid[]>("data_ids", [.. dataIds.Distinct()])], cancellationToken);

            if (versions.IsError)
            {
                return versions.Errors;
            }

            List<TData> data = [.. versions.Value.Select(version => version.Payload).OfType<TData>()];

            if (versions.Value.Count == 0)
            {
                var verified = await VerifyCommitsExistAsync(sqlTransaction, [commitId], cancellationToken);

                if (verified.IsError)
                {
                    return verified.Errors;
                }
            }

            return data;
        }

        /// <summary>
        /// Reads the identifiers of the data that cannot outlive the given elements at a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the data is read at.</param>
        /// <param name="elementIds">The identifiers of the elements the closure starts from.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>
        /// The identifiers of the relationships whose target is in the closure and of the external relationships whose element end is, besides
        /// <paramref name="elementIds"/>, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="elementIds"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public async Task<ErrorOr<IReadOnlyList<Guid>>> ReadDependentDataClosureAsync(IDataStoreTransaction transaction, Guid commitId, IReadOnlyList<Guid> elementIds,
            CancellationToken cancellationToken)
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(elementIds);

            var parameters = await ReadStateParametersAsync(sqlTransaction, commitId, cancellationToken);

            if (parameters.IsError)
            {
                return parameters.Errors;
            }

            var dependents = await sqlTransaction.ExecuteReaderAsync(DependentClosureSql,
                [.. parameters.Value, new NpgsqlParameter<Guid[]>("element_ids", [.. elementIds])], reader => reader.GetGuid(0), cancellationToken);

            if (dependents.IsError || dependents.Value.Count != 0)
            {
                return dependents;
            }

            var verified = await VerifyCommitsExistAsync(sqlTransaction, [commitId], cancellationToken);

            return verified.IsError ? verified.Errors : dependents;
        }

        /// <summary>
        /// Reads one page of the external relationships that an element is an end of at a commit.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the external relationships are read at.</param>
        /// <param name="elementId">The identifier of the element that is an end of the external relationships.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of external relationships, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public Task<ErrorOr<PagedResult<ExternalRelationship>>> ReadExternalRelationshipsByElementAsync(IDataStoreTransaction transaction, Guid commitId, Guid elementId,
            QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            const string condition = """
                EXISTS (SELECT 1 FROM sysml2.external_relationship_version AS link
                        WHERE link.project_id = data_version.project_id AND link.version_id = data_version.version_id AND link.element_end = @element_id)
                """;

            return this.ReadDataPageAsync<ExternalRelationship>(transaction, commitId, condition, [CreateParameter("element_id", NpgsqlDbType.Uuid, elementId)],
                queryParameters, cancellationToken);
        }

        /// <summary>
        /// Refuses to evaluate a filter on the data of a commit, which issue #130 leaves out.
        /// </summary>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the filter is evaluated at.</param>
        /// <param name="filter">The <see cref="SearchFilter"/> the data is narrowed by.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always: the translation of a query on the properties of the data is not implemented.</exception>
        public Task<ErrorOr<PagedResult<IData>>> ReadMatchingAsync(IDataStoreTransaction transaction, Guid commitId, SearchFilter filter, QueryParameters queryParameters,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException("Evaluating a query on the properties of the data of a commit (§7.2.4 executeQuery) is not implemented.");

        /// <summary>
        /// Reads one page of the data of a given type with any of the given identifiers as it stands at a commit, ordered by identifier.
        /// </summary>
        /// <typeparam name="TData">The type of data that is read.</typeparam>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the data is read at.</param>
        /// <param name="dataIds">The identifiers of the data.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of data, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/>, <paramref name="dataIds"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public Task<ErrorOr<PagedResult<TData>>> ReadPageByIdsAsync<TData>(IDataStoreTransaction transaction, Guid commitId, IReadOnlyCollection<Guid> dataIds,
            QueryParameters queryParameters, CancellationToken cancellationToken) where TData : class, IData
        {
            ArgumentNullException.ThrowIfNull(dataIds);

            return this.ReadDataPageAsync<TData>(transaction, commitId, $"{StateKeyColumn} = ANY(@data_ids)", [new NpgsqlParameter<Guid[]>("data_ids", [.. dataIds.Distinct()])],
                queryParameters, cancellationToken);
        }

        /// <summary>
        /// Reads one page of the data of a given type with any of the given identifiers, each as it stands at the first of the commits that holds it, ordered
        /// by identifier.
        /// </summary>
        /// <typeparam name="TData">The type of data that is read.</typeparam>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitIds">The identifiers of the commits the data is read at, in the order their versions take precedence.</param>
        /// <param name="dataIds">The identifiers of the data, each held by one of the commits.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of data, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="commitIds"/>, <paramref name="dataIds"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        /// <remarks>
        /// The page is selected among the identifiers, then only its data is read, one commit after the other, so its cursors keep their meaning.
        /// </remarks>
        public async Task<ErrorOr<PagedResult<TData>>> ReadPageByIdsAsync<TData>(IDataStoreTransaction transaction, IReadOnlyList<Guid> commitIds,
            IReadOnlyCollection<Guid> dataIds, QueryParameters queryParameters, CancellationToken cancellationToken) where TData : class, IData
        {
            ArgumentNullException.ThrowIfNull(commitIds);
            ArgumentNullException.ThrowIfNull(dataIds);

            var page = KeysetPage.From(queryParameters);

            if (page.IsError)
            {
                return page.Errors;
            }

            var keys = page.Value.Select(dataIds);
            Dictionary<Guid, TData> found = [];

            foreach (var commitId in commitIds.TakeWhile(_ => found.Count < keys.Records.Count))
            {
                var read = await this.ReadByIdsAsync<TData>(transaction, commitId, [.. keys.Records.Where(key => !found.ContainsKey(key))], cancellationToken);

                if (read.IsError)
                {
                    return read.Errors;
                }

                foreach (var data in read.Value)
                {
                    found.TryAdd(data.Id, data);
                }
            }

            return new PagedResult<TData> { Records = [.. keys.Records.Where(found.ContainsKey).Select(key => found[key])], Next = keys.Next, Previous = keys.Previous };
        }

        /// <summary>
        /// Reads one page of the elements that no relationship owns and, for a relationship, that no related element owns, at a commit.
        /// </summary>
        /// <remarks>
        /// KerML 1.0 §7.2.2.1: a root element heads an ownership tree, which includes the relationships its elements own.
        /// </remarks>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the elements are read at.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of elements, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="transaction"/> or <paramref name="queryParameters"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentException"><paramref name="transaction"/> is not an <see cref="ISqlTransaction"/>.</exception>
        public Task<ErrorOr<PagedResult<IElement>>> ReadRootElementsAsync(IDataStoreTransaction transaction, Guid commitId, QueryParameters queryParameters,
            CancellationToken cancellationToken)
        {
            const string condition = """
                data_version.owning_relationship IS NULL
                AND NOT EXISTS (SELECT 1 FROM sysml2.relationship_version AS link
                                WHERE link.project_id = data_version.project_id AND link.version_id = data_version.version_id
                                    AND link.owning_related_element IS NOT NULL)
                """;

            return this.ReadDataPageAsync<IElement>(transaction, commitId, condition, [], queryParameters, cancellationToken);
        }

        /// <summary>
        /// Reads one page of the data of a given type that satisfies a SQL condition at a commit.
        /// </summary>
        /// <typeparam name="TData">The type of data that is read.</typeparam>
        /// <param name="transaction">The <see cref="IDataStoreTransaction"/> the operation takes part in.</param>
        /// <param name="commitId">The identifier of the commit the data is read at.</param>
        /// <param name="condition">The SQL condition over the alias <c>data_version</c>.</param>
        /// <param name="parameters">The parameters the condition refers to.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of data, <see cref="ErrorType.NotFound"/> when the commit does not exist, or the errors the store raised.</returns>
        /// <remarks>
        /// The head branch is resolved first because PostgreSQL does not flatten a union arm that has a filter, so a page over <see cref="VersionedDataRepositoryBase.StateAtCommit"/>
        /// would sort the whole head graph instead of reading it in primary-key order. An empty page is read again through <see cref="VersionedDataRepositoryBase.StateAtCommit"/> when
        /// that branch no longer has the commit as head, since the two statements need not see the same head.
        /// </remarks>
        private async Task<ErrorOr<PagedResult<TData>>> ReadDataPageAsync<TData>(IDataStoreTransaction transaction, Guid commitId, string condition,
            List<NpgsqlParameter> parameters, QueryParameters queryParameters, CancellationToken cancellationToken) where TData : class, IData
        {
            var sqlTransaction = transaction.AsSqlTransaction();
            ArgumentNullException.ThrowIfNull(queryParameters);

            short[] classKinds = [.. this.DataDaoProvider.ClassKindsOf(typeof(TData)).Select(classKind => (short)classKind)];

            var headBranch = await ReadHeadBranchAsync(sqlTransaction, commitId, cancellationToken);

            if (headBranch.IsError)
            {
                return headBranch.Errors;
            }

            var page = await this.ReadStatePageAsync(sqlTransaction, commitId, headBranch.Value, classKinds, condition, parameters, queryParameters, cancellationToken);

            if (!page.IsError && page.Value.Records.Count == 0 && headBranch.Value.HasValue)
            {
                var stillHead = await ReadHeadBranchAsync(sqlTransaction, commitId, cancellationToken);

                if (stillHead.IsError)
                {
                    return stillHead.Errors;
                }

                if (stillHead.Value != headBranch.Value)
                {
                    page = await this.ReadStatePageAsync(sqlTransaction, commitId, null, classKinds, condition, parameters, queryParameters, cancellationToken);
                }
            }

            if (page.IsError)
            {
                return page.Errors;
            }

            return new PagedResult<TData>
            {
                Records = [.. page.Value.Records.Select(version => version.Payload).OfType<TData>()],
                Next = page.Value.Next,
                Previous = page.Value.Previous
            };
        }

        /// <summary>
        /// Reads one page of the data at a commit, from the head graph of a branch or from <see cref="VersionedDataRepositoryBase.StateAtCommit"/>.
        /// </summary>
        /// <param name="transaction">The <see cref="ISqlTransaction"/> the read takes part in.</param>
        /// <param name="commitId">The identifier of the commit the data is read at.</param>
        /// <param name="headBranchId">The identifier of the branch whose head graph is read, or <c>null</c> to read <see cref="VersionedDataRepositoryBase.StateAtCommit"/>.</param>
        /// <param name="classKinds">The kinds of data read.</param>
        /// <param name="condition">The SQL condition over the alias <c>data_version</c>.</param>
        /// <param name="parameters">The parameters the condition refers to, copied for the read.</param>
        /// <param name="queryParameters">The paging parameters applied to the result.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the operation.</param>
        /// <returns>The page of versions, or the errors the store raised.</returns>
        private Task<ErrorOr<PagedResult<DataVersion>>> ReadStatePageAsync(ISqlTransaction transaction, Guid commitId, Guid? headBranchId, short[] classKinds,
            string condition, IReadOnlyList<NpgsqlParameter> parameters, QueryParameters queryParameters, CancellationToken cancellationToken)
        {
            List<NpgsqlParameter> readParameters =
            [
                .. parameters.Select(parameter => parameter.Clone()),
                CreateCommitParameter(commitId),
                CreateHeadBranchParameter(HeadBranchIdParameter, headBranchId),
                new NpgsqlParameter<short[]>("class_kinds", classKinds)
            ];

            return this.ReadVersionPageAsync(transaction, headBranchId.HasValue ? HeadStateAtCommit : StateAtCommit, StateKeyColumn,
                $"state_commit.id = @commit_id AND data_version.class_kind = ANY(@class_kinds) AND {condition}", readParameters, [commitId], queryParameters,
                cancellationToken);
        }
    }
}
