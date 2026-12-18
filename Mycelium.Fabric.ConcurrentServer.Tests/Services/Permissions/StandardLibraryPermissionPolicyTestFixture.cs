// ------------------------------------------------------------------------------------------------
//  <copyright file="StandardLibraryPermissionPolicyTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Services.Permissions
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Services.Permissions;
    using Mycelium.SDK.Library;

    [TestFixture]
    public class StandardLibraryPermissionPolicyTestFixture
    {
        private static readonly Guid UserProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Actor Host = new("the host service", ActorKind.Host);

        [Test]
        public async Task VerifyAuthorizeAsync()
        {
            var catalog = new StandardLibraryCatalog();
            var policy = new StandardLibraryPermissionPolicy(catalog);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new StandardLibraryPermissionPolicy(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => policy.AuthorizeAsync(null, UserProjectId, ProjectOperation.Commit, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());
            }

            var userOnLibraries = await Task.WhenAll(catalog.Projects.SelectMany(library => Enum.GetValues<ProjectOperation>()
                .Select(operation => policy.AuthorizeAsync(Actor.Anonymous, library.Id, operation, CancellationToken.None))));

            var hostOnLibraries = await Task.WhenAll(catalog.Projects.SelectMany(library => Enum.GetValues<ProjectOperation>()
                .Select(operation => policy.AuthorizeAsync(Host, library.Id, operation, CancellationToken.None))));

            var userOnUserProject = await policy.AuthorizeAsync(Actor.Anonymous, UserProjectId, ProjectOperation.Commit, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(userOnLibraries.Select(decision => decision.FirstError.Type), Is.All.EqualTo(ErrorType.Forbidden));
                Assert.That(userOnLibraries.Select(decision => decision.FirstError.Code), Is.All.EqualTo("project.readOnly"));
                Assert.That(hostOnLibraries.Select(decision => decision.IsError), Is.All.False);
                Assert.That(userOnUserProject.IsError, Is.False);
            }
        }
    }
}
