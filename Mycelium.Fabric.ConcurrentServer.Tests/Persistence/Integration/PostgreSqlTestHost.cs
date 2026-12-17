// ------------------------------------------------------------------------------------------------
//  <copyright file="PostgreSqlTestHost.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Integration
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.Logging.Testing;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.Testing;

    using Npgsql;

    using SysML2.NET.Core;

    [SetUpFixture]
    public class PostgreSqlTestHost
    {
        private PostgreSqlContainerHost containerHost;

        public static string ConnectionString { get; private set; }

        public static NpgsqlDataSource DataSource { get; private set; }

        [OneTimeSetUp]
        public async Task StartAsync()
        {
            this.containerHost = new PostgreSqlContainerHost("max_locks_per_transaction=4096");

            await this.containerHost.StartAsync(CancellationToken.None);

            ConnectionString = this.containerHost.ConnectionString;
            DataSource = NpgsqlDataSource.Create(ConnectionString);

            await new SqlSchemaMigrator(DataSource, new FakeLogger<SqlSchemaMigrator>()).MigrateAsync(CancellationToken.None);
        }

        [OneTimeTearDown]
        public async Task StopAsync()
        {
            if (DataSource != null)
            {
                await DataSource.DisposeAsync();
            }

            if (this.containerHost != null)
            {
                await this.containerHost.DisposeAsync();
            }
        }

        public static async Task<ISqlTransaction> BeginAsync(TransactionMode mode)
        {
            var transaction = await new SqlTransactionFactory(DataSource).BeginAsync(mode, CancellationToken.None);

            return (ISqlTransaction)transaction.Value;
        }

        public static async Task<Guid> SeedProjectAsync()
        {
            var projectId = Guid.NewGuid();

            await ExecuteAsync("INSERT INTO sysml2.project (id, name) VALUES (@id, 'the project')", new NpgsqlParameter("id", projectId));

            return projectId;
        }

        public static async Task<Guid> SeedCommitAsync(Guid projectId)
        {
            var commitId = Guid.NewGuid();

            await ExecuteAsync("INSERT INTO sysml2.commit (id, project_id, model_version_id) VALUES (@id, @project_id, 1)", new NpgsqlParameter("id", commitId),
                new NpgsqlParameter("project_id", projectId));

            return commitId;
        }

        public static async Task SeedIdentitiesAsync(Guid projectId, ClassKind classKind, IReadOnlyCollection<Guid> identityIds)
        {
            await ExecuteAsync("INSERT INTO sysml2.data_identity (id, project_id, class_kind) SELECT id, @project_id, @class_kind FROM unnest(@ids) AS id",
                new NpgsqlParameter("project_id", projectId), new NpgsqlParameter("class_kind", (short)classKind), new NpgsqlParameter("ids", identityIds.ToArray()));
        }

        public static async Task<long> CountAsync(string sql, params NpgsqlParameter[] parameters)
        {
            await using var command = DataSource.CreateCommand(sql);
            command.Parameters.AddRange(parameters);

            return Convert.ToInt64(await command.ExecuteScalarAsync());
        }

        private static async Task ExecuteAsync(string sql, params NpgsqlParameter[] parameters)
        {
            await using var command = DataSource.CreateCommand(sql);
            command.Parameters.AddRange(parameters);

            await command.ExecuteNonQueryAsync();
        }
    }
}
