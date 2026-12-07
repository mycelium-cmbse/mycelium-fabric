// ------------------------------------------------------------------------------------------------
//  <copyright file="SqlSchemaMigratorTestFixture.cs" company="Starion Group S.A.">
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

    using Npgsql;

    using SysML2.NET.Dal;

    [TestFixture]
    [Category("Integration")]
    public class SqlSchemaMigratorTestFixture
    {
        private const string FabricScriptName = "fabric_0001_head_graph.sql";

        [Test]
        public async Task VerifyMigrateAsync()
        {
            var database = $"migration_{Guid.NewGuid():N}";
            string[] expectedScripts = [.. SqlSchemaScripts.GetAll().Select(script => script.Name), .. FabricSchemaScripts.GetAll().Select(script => script.Name)];

            await using (var create = PostgreSqlTestHost.DataSource.CreateCommand($"CREATE DATABASE {database}"))
            {
                await create.ExecuteNonQueryAsync();
            }

            try
            {
                var connectionString = new NpgsqlConnectionStringBuilder(PostgreSqlTestHost.ConnectionString) { Database = database }.ConnectionString;
                await using var dataSource = NpgsqlDataSource.Create(connectionString);
                var migrator = new SqlSchemaMigrator(dataSource, new FakeLogger<SqlSchemaMigrator>());

                var applied = await migrator.MigrateAsync(CancellationToken.None);
                var reapplied = await migrator.MigrateAsync(CancellationToken.None);

                await using var history = dataSource.CreateCommand("SELECT script_name FROM public.schema_migration");
                await using var reader = await history.ExecuteReaderAsync();
                var recorded = new List<string>();

                while (await reader.ReadAsync())
                {
                    recorded.Add(reader.GetString(0));
                }

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(applied, Is.EqualTo(expectedScripts));
                    Assert.That(applied[^1], Is.EqualTo(FabricScriptName));
                    Assert.That(recorded, Is.EquivalentTo(expectedScripts));
                    Assert.That(reapplied, Is.Empty);
                }
            }
            finally
            {
                await using var drop = PostgreSqlTestHost.DataSource.CreateCommand($"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
                await drop.ExecuteNonQueryAsync();
            }
        }
    }
}
