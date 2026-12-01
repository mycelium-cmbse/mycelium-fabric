// ------------------------------------------------------------------------------------------------
//  <copyright file="RepositoryTestContext.cs" company="Starion Group S.A.">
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
    using System.Data.Common;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Repositories;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Transactions;
    using Mycelium.Fabric.ConcurrentServer.Serialization;

    using SysML2.NET.Common;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.PIM.DTO;
    using SysML2.NET.Serializer.Json;

    internal sealed class RepositoryTestContext : IAsyncDisposable
    {
        private readonly ServiceProvider services;

        private readonly AsyncServiceScope scope;

        private DateTime lastCreated = DateTime.UtcNow.AddMinutes(-1);

        private RepositoryTestContext()
        {
            this.services = new ServiceCollection()
                .AddSingleton<DbDataSource>(PostgreSqlTestHost.DataSource)
                .AddSingleton<ISerializer, Serializer>()
                .AddSingleton<IDeSerializer, DeSerializer>()
                .AddLogging(logging => logging.SetMinimumLevel(LogLevel.Debug))
                .AddFakeLogging()
                .AddCoreDataAccess()
                .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

            this.scope = this.services.CreateAsyncScope();
        }

        public static RepositoryTestContext Create() => new();

        public static Namespace CreateNamespace(string name) => new() { Id = Guid.NewGuid(), ElementId = Guid.NewGuid().ToString(), DeclaredName = name };

        public static DataVersion Deletion(Guid identityId) => new() { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = identityId } };

        public static async Task<T> ReadAsync<T>(Func<ISqlTransaction, Task<T>> read)
        {
            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadOnly);

            return await read(transaction);
        }

        public static DataVersion Version(IData payload) => new() { Id = Guid.NewGuid(), Identity = new DataIdentity { Id = payload.Id }, Payload = payload };


        public static async Task WriteAsync(Func<ISqlTransaction, Task> write)
        {
            await using var transaction = await PostgreSqlTestHost.BeginAsync(TransactionMode.ReadWrite);

            await write(transaction);

            var committed = await transaction.CommitAsync(CancellationToken.None);
            Assert.That(committed.IsError, Is.False, () => committed.FirstError.Description);
        }

        public T Get<T>() => this.scope.ServiceProvider.GetRequiredService<T>();

        public DateTime NextCreated()
        {
            var now = DateTime.UtcNow;
            var created = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);

            this.lastCreated = created > this.lastCreated ? created : this.lastCreated.AddTicks(TimeSpan.TicksPerMicrosecond);

            return this.lastCreated;
        }

        public async Task<(Project Project, Commit Root, Branch Branch)> CreateProjectAsync(string name = null)
        {
            var project = new Project { Id = Guid.NewGuid(), Name = name ?? $"project {Guid.NewGuid()}", Description = "the project", Created = this.NextCreated() };
            var root = new Commit { Id = Guid.NewGuid(), OwningProject = project.Id, Created = this.NextCreated() };
            var branch = new Branch { Id = Guid.NewGuid(), Name = "main", OwningProject = project.Id, Head = root.Id, Created = this.NextCreated() };
            project.DefaultBranch = branch.Id;

            await WriteAsync(async transaction =>
            {
                await this.Get<IProjectRepository>().CreateAsync(transaction, project, CancellationToken.None);
                await this.Get<ICommitRepository>().CreateAsync(transaction, root, CancellationToken.None);
                await this.Get<IBranchRepository>().CreateAsync(transaction, branch, CancellationToken.None);
            });

            return (project, root, branch);
        }

        public async Task<Commit> CommitAsync(Guid projectId, IReadOnlyList<Guid> previousCommits, params DataVersion[] versions)
        {
            var commit = new Commit
            {
                Id = Guid.NewGuid(),
                OwningProject = projectId,
                Created = this.NextCreated(),
                Description = "a commit",
                PreviousCommits = [.. previousCommits],
                Change = [.. versions.Select(version => version.Id)]
            };

            await WriteAsync(async transaction =>
            {
                var created = await this.Get<ICommitRepository>().CreateAsync(transaction, commit, CancellationToken.None);
                Assert.That(created.IsError, Is.False, () => created.FirstError.Description);

                foreach (var version in versions)
                {
                    version.Commit = commit.Id;
                }

                var written = await this.Get<IDataVersionRepository>().CreateChangeAsync(transaction, versions, CancellationToken.None);
                Assert.That(written.IsError, Is.False, () => written.FirstError.Description);
            });

            return commit;
        }

        public async ValueTask DisposeAsync()
        {
            await this.scope.DisposeAsync();
            await this.services.DisposeAsync();
        }
    }
}
