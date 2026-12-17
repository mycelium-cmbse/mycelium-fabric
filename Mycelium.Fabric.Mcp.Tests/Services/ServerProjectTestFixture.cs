// ------------------------------------------------------------------------------------------------
//  <copyright file="ServerProjectTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.Mcp.Tests.Services
{
    using System;
    using System.Net;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.Options;

    using ModelContextProtocol;

    using Moq;

    using Mycelium.Fabric.Mcp.Services;

    using SysML2.NET.PSM;
    using SysML2.NET.PSM.DTO;
    using SysML2.NET.REST.Exceptions;

    using SySML2.NET.REST;

    using DtoElement = SysML2.NET.Core.DTO.Root.Elements.IElement;
    using DtoPartUsage = SysML2.NET.Core.DTO.Systems.Parts.PartUsage;

    /// <summary>
    /// Suite of tests for the <see cref="ServerProject"/> class.
    /// </summary>
    [TestFixture]
    public class ServerProjectTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("0193b8a2-5f4e-7c1d-9a3b-2e6f8d4c1a70");

        private static readonly Guid BranchId = Guid.Parse("0193b8a2-5f4e-7d22-8b14-6c0e9f3a5b81");

        private static readonly Guid CommitId = Guid.Parse("0193b8a3-0c7d-7e45-9f26-1d8b4a6e2c93");

        private Mock<IPsmApiClient> client;

        private ServerProject serverProject;

        [SetUp]
        public void SetUp()
        {
            this.client = new Mock<IPsmApiClient>();

            this.client.Setup(client => client.GetProjectByIdAsync(ProjectId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Project { Id = ProjectId, DefaultBranch = BranchId });

            this.client.Setup(client => client.GetBranchesByProjectAndIdAsync(ProjectId, BranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Branch { Id = BranchId, Head = CommitId });

            this.serverProject = new ServerProject(this.client.Object, CreateOptions(new Uri("https://fabric.example.com/"), ProjectId));
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ServerProject(null, CreateOptions(new Uri("https://fabric.example.com/"), ProjectId)), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ServerProject(this.client.Object, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ServerProject(this.client.Object, CreateOptions(null, ProjectId)), Throws.TypeOf<ArgumentException>());
                Assert.That(() => new ServerProject(this.client.Object, CreateOptions(new Uri("https://fabric.example.com/"), Guid.Empty)), Throws.TypeOf<ArgumentException>());
            }
        }

        [Test]
        public async Task VerifyGetHeadCommitId()
        {
            var firstHead = await this.serverProject.GetHeadCommitIdAsync(CancellationToken.None);
            var secondHead = await this.serverProject.GetHeadCommitIdAsync(CancellationToken.None);

            this.client.Setup(client => client.GetBranchesByProjectAndIdAsync(ProjectId, BranchId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Branch { Id = BranchId, Head = null });

            var headOfEmptyBranch = await this.serverProject.GetHeadCommitIdAsync(CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(firstHead, Is.EqualTo(CommitId));
                Assert.That(secondHead, Is.EqualTo(CommitId));
                Assert.That(headOfEmptyBranch, Is.EqualTo(Guid.Empty));

                // The default branch is read once, its head at each call.
                this.client.Verify(client => client.GetProjectByIdAsync(ProjectId, It.IsAny<CancellationToken>()), Times.Once);
                this.client.Verify(client => client.GetBranchesByProjectAndIdAsync(ProjectId, BranchId, It.IsAny<CancellationToken>()), Times.Exactly(3));
            }
        }

        [Test]
        public async Task VerifyGetElements()
        {
            var nextPage = Page.FromCursor(1, Guid.NewGuid());
            DtoElement[] firstRecords = [new DtoPartUsage { Id = Guid.NewGuid() }, new DtoPartUsage { Id = Guid.NewGuid() }];
            DtoElement[] secondRecords = [new DtoPartUsage { Id = Guid.NewGuid() }];

            this.client.Setup(client => client.GetElementsByProjectCommitAsync(ProjectId, CommitId, It.IsAny<bool?>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<DtoElement> { Records = firstRecords, Next = nextPage });

            this.client.Setup(client => client.GetElementsByProjectCommitAsync(ProjectId, CommitId, It.IsAny<bool?>(), It.Is<QueryParameters>(parameters => parameters != null && parameters.PageAfter.Equals(nextPage)), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<DtoElement> { Records = secondRecords });

            var elements = await this.serverProject.GetElementsAsync(CommitId, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(elements, Is.EqualTo([.. firstRecords, .. secondRecords]));
                this.client.Verify(client => client.GetElementsByProjectCommitAsync(ProjectId, CommitId, It.IsAny<bool?>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            }
        }

        [Test]
        public async Task VerifyCommit()
        {
            var commitRequest = new CommitRequest { Description = "A batch." };
            var createdCommit = new Commit { Id = Guid.NewGuid(), PreviousCommit = [CommitId] };

            this.client.Setup(client => client.PostCommitByProjectAsync(ProjectId, commitRequest, BranchId, It.IsAny<CancellationToken>())).ReturnsAsync(createdCommit);

            Assert.That(() => this.serverProject.CommitAsync(null, CancellationToken.None), Throws.TypeOf<ArgumentNullException>());

            var commit = await this.serverProject.CommitAsync(commitRequest, CancellationToken.None);

            this.client.Setup(client => client.PostCommitByProjectAsync(ProjectId, commitRequest, BranchId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new PsmApiException(HttpStatusCode.BadRequest, new Error { Description = "The element 1234 does not exist." }));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(commit, Is.SameAs(createdCommit));
                Assert.That(() => this.serverProject.CommitAsync(commitRequest, CancellationToken.None), Throws.TypeOf<McpException>().With.Message.Contains("400 The element 1234 does not exist."));
                this.client.Verify(client => client.GetProjectByIdAsync(ProjectId, It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Test]
        public void VerifyFailures()
        {
            this.client.Setup(client => client.GetElementsByProjectCommitAsync(ProjectId, CommitId, It.IsAny<bool?>(), It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new PsmApiException(HttpStatusCode.NotFound, new Error { Description = "The commit does not exist." }));

            this.client.Setup(client => client.GetProjectByIdAsync(ProjectId, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new HttpRequestException("No such host is known."));

            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var cancelledServerProject = new ServerProject(this.client.Object, CreateOptions(new Uri("https://fabric.example.com/"), ProjectId));

            this.client.Setup(client => client.GetProjectByIdAsync(ProjectId, cancellation.Token))
                .ThrowsAsync(new TaskCanceledException());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.serverProject.GetElementsAsync(CommitId, CancellationToken.None),
                    Throws.TypeOf<McpException>().With.Message.Contains("404 The commit does not exist."));

                Assert.That(() => this.serverProject.GetHeadCommitIdAsync(CancellationToken.None),
                    Throws.TypeOf<McpException>().With.Message.Contains("cannot be reached (No such host is known.)"));

                // A request cancelled by the caller is not a failure of the server.
                Assert.That(() => cancelledServerProject.GetHeadCommitIdAsync(cancellation.Token), Throws.TypeOf<TaskCanceledException>());
            }
        }

        /// <summary>
        /// Creates the <see cref="ServerProjectOptions"/> of a project.
        /// </summary>
        /// <param name="server">The address of the server.</param>
        /// <param name="projectId">The <c>Id</c> of the project.</param>
        /// <returns>The options.</returns>
        private static IOptions<ServerProjectOptions> CreateOptions(Uri server, Guid projectId)
        {
            return Options.Create(new ServerProjectOptions { Server = server, Project = projectId });
        }
    }
}
