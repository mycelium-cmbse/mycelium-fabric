// ------------------------------------------------------------------------------------------------
//  <copyright file="HeadPartitionReclaimer.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Hosting
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    using Npgsql;

    /// <summary>
    /// Detaches and drops, outside any request, the head graph partitions of the branches that are deleted or gone.
    /// </summary>
    /// <remarks>
    /// Each partition is detached concurrently, which waits for the transactions that may still see it without holding back the other branches; that
    /// form cannot run in a transaction, so every statement runs on its own.
    /// </remarks>
    public class HeadPartitionReclaimer : BackgroundService
    {
        /// <summary>
        /// The query that lists the head graph partitions of the branches that are deleted or gone, the elements before the references of each branch.
        /// </summary>
        private const string OrphanedPartitionsSql = """
            SELECT partition_table.relname, parent_table.relname, attached.inhdetachpending
            FROM pg_catalog.pg_class AS partition_table
            JOIN pg_catalog.pg_namespace AS partition_schema ON partition_schema.oid = partition_table.relnamespace AND partition_schema.nspname = 'fabric'
            LEFT JOIN pg_catalog.pg_inherits AS attached ON attached.inhrelid = partition_table.oid
            LEFT JOIN pg_catalog.pg_class AS parent_table ON parent_table.oid = attached.inhparent
            LEFT JOIN sysml2.branch AS branch ON branch.id = substring(partition_table.relname FROM '[0-9a-f]{32}$')::uuid
            WHERE partition_table.relkind = 'r' AND partition_table.relname ~ '^head_(element|reference)_[0-9a-f]{32}$'
                AND (branch.id IS NULL OR branch.deleted IS NOT NULL)
            ORDER BY substring(partition_table.relname FROM '[0-9a-f]{32}$'), partition_table.relname
            """;

        /// <summary>
        /// Initializes a new instance of the <see cref="HeadPartitionReclaimer"/> class.
        /// </summary>
        /// <param name="dataSource">The data source of the database that holds the head graphs.</param>
        /// <param name="options">The <see cref="HeadPartitionReclaimerOptions"/>.</param>
        /// <param name="logger">The logger reporting the reclaimed partitions and the failed passes.</param>
        /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
        public HeadPartitionReclaimer(NpgsqlDataSource dataSource, IOptions<HeadPartitionReclaimerOptions> options, ILogger<HeadPartitionReclaimer> logger)
        {
            this.DataSource = dataSource ?? throw new ArgumentNullException(nameof(dataSource));
            this.Interval = (options ?? throw new ArgumentNullException(nameof(options))).Value.Interval;
            this.Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Gets the data source of the database that holds the head graphs.
        /// </summary>
        private NpgsqlDataSource DataSource { get; }

        /// <summary>
        /// Gets the interval between two passes, the first one included.
        /// </summary>
        private TimeSpan Interval { get; }

        /// <summary>
        /// Gets the logger reporting the reclaimed partitions and the failed passes.
        /// </summary>
        private ILogger<HeadPartitionReclaimer> Logger { get; }

        /// <summary>
        /// Detaches and drops the head graph partitions of every branch that is deleted or gone.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the pass.</param>
        /// <returns>The number of partitions dropped.</returns>
        /// <remarks>
        /// A detachment an earlier pass left pending is finalized; a partition detached but not dropped is dropped.
        /// </remarks>
        public async Task<int> ReclaimAsync(CancellationToken cancellationToken)
        {
            var partitions = await this.ReadOrphanedPartitionsAsync(cancellationToken);

            foreach (var branchPartitions in partitions.GroupBy(partition => partition.Name[^32..]))
            {
                foreach (var partition in branchPartitions.Where(partition => partition.ParentName != null))
                {
                    var mode = partition.IsDetachPending ? "FINALIZE" : "CONCURRENTLY";
                    await this.ExecuteStatementAsync($"ALTER TABLE fabric.\"{partition.ParentName}\" DETACH PARTITION fabric.\"{partition.Name}\" {mode}", cancellationToken);
                }

                await this.ExecuteStatementAsync($"DROP TABLE {string.Join(", ", branchPartitions.Select(partition => $"fabric.\"{partition.Name}\""))}", cancellationToken);
            }

            if (partitions.Count > 0 && this.Logger.IsEnabled(LogLevel.Information))
            {
                this.Logger.LogInformation("Reclaimed {PartitionCount} head graph partitions of deleted branches", partitions.Count);
            }

            return partitions.Count;
        }

        /// <summary>
        /// Runs a pass at every interval until the host stops, logging a failed pass and leaving its partitions to the next one.
        /// </summary>
        /// <param name="stoppingToken">The <see cref="CancellationToken"/> that signals the host stops.</param>
        /// <returns>A <see cref="Task"/> that completes when the host stops.</returns>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(this.Interval);

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await this.ReclaimAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    if (this.Logger.IsEnabled(LogLevel.Error))
                    {
                        this.Logger.LogError(exception, "Reclaiming the head graph partitions of deleted branches failed");
                    }
                }
            }
        }

        /// <summary>
        /// Runs one statement outside any transaction.
        /// </summary>
        /// <param name="sql">The statement.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the statement.</param>
        /// <returns>A <see cref="Task"/> that completes once the statement ran.</returns>
        private async Task ExecuteStatementAsync(string sql, CancellationToken cancellationToken)
        {
            await using var command = this.DataSource.CreateCommand(sql);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>
        /// Reads the head graph partitions of the branches that are deleted or gone.
        /// </summary>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> that cancels the read.</param>
        /// <returns>The partitions, the elements before the references of each branch.</returns>
        private async Task<List<OrphanedPartition>> ReadOrphanedPartitionsAsync(CancellationToken cancellationToken)
        {
            await using var command = this.DataSource.CreateCommand(OrphanedPartitionsSql);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            List<OrphanedPartition> partitions = [];

            while (await reader.ReadAsync(cancellationToken))
            {
                partitions.Add(new OrphanedPartition(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), !reader.IsDBNull(2) && reader.GetBoolean(2)));
            }

            return partitions;
        }

        /// <summary>
        /// A head graph partition of a deleted or gone branch.
        /// </summary>
        /// <param name="Name">The name of the partition table, ending with the branch identifier.</param>
        /// <param name="ParentName">The name of the partitioned table it is attached to, or <c>null</c> once detached.</param>
        /// <param name="IsDetachPending">Whether a concurrent detachment of it was interrupted.</param>
        private sealed record OrphanedPartition(string Name, string ParentName, bool IsDetachPending);
    }
}
