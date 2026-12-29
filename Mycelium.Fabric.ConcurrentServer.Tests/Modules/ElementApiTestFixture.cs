// ------------------------------------------------------------------------------------------------
//  <copyright file="ElementApiTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Modules
{
    using System;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging;

    using Moq;

    using Mycelium.Fabric.ConcurrentServer.Modules;
    using Mycelium.Fabric.ConcurrentServer.Services.Graph;
    using Mycelium.Fabric.ConcurrentServer.Services.Pim;
    using Mycelium.Fabric.ConcurrentServer.Tests.TestHelpers;

    using SysML2.NET.Core.DTO.Core.Features;
    using SysML2.NET.Core.DTO.Kernel.DataTypes;
    using SysML2.NET.Core.DTO.Root.Elements;
    using SysML2.NET.Core.DTO.Root.Namespaces;
    using SysML2.NET.Core.DTO.Systems.Parts;
    using SysML2.NET.PSM;

    [TestFixture]
    public class ElementApiTestFixture
    {
        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Guid CommitId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid ElementId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid PackageId = Guid.Parse("33333333-3333-3333-3333-444444444444");

        private Mock<ILogger<ElementApi>> logger;

        private Mock<IElementNavigationService> navigationService;

        private Mock<IElementGraphService> elementGraphService;

        [SetUp]
        public void SetUp()
        {
            EndpointHost.ResetMocks();

            this.logger = EndpointHost.Logger<ElementApi>();

            this.navigationService = EndpointHost.NavigationService;
            this.elementGraphService = EndpointHost.ElementGraphService;

            this.elementGraphService.Setup(service => service.GetElementGraphAsync(ProjectId, CommitId, It.IsAny<CancellationToken>())).ReturnsAsync(Graph());
        }

        private static ErrorOr<IElement> Record()
        {
            return new PartDefinition { Id = ElementId, DeclaredName = "Vehicle" };
        }

        private static ElementGraph Graph()
        {
            var root = new Namespace { Id = Guid.NewGuid() };
            var packageMembership = new OwningMembership { Id = Guid.NewGuid(), OwningRelatedElement = root.Id, OwnedRelatedElement = [PackageId] };
            var membership = new OwningMembership { Id = Guid.NewGuid(), OwningRelatedElement = PackageId, OwnedRelatedElement = [ElementId] };
            var package = new Namespace { Id = PackageId, DeclaredName = "Package", OwningRelationship = packageMembership.Id, OwnedRelationship = [membership.Id] };
            var vehicle = new PartDefinition { Id = ElementId, DeclaredName = "Vehicle", OwningRelationship = membership.Id };
            root.OwnedRelationship = [packageMembership.Id];

            return ElementGraph.Assemble(CommitId, [root, packageMembership, package, membership, vehicle], LibraryGraph.Empty).Value;
        }

        [Test]
        public void VerifyAddRoutes()
        {
            var app = new TestEndpointRouteBuilder();

            Assert.That(app.RouteEndpoints(), Is.Empty);

            new ElementApi().AddRoutes(app);

            var templates = app.TemplatesByEndpointName();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(templates, Has.Count.EqualTo(4));
                Assert.That(templates["getElementsByProjectCommit"], Is.EqualTo("/projects/{projectId:guid}/commits/{commitId:guid}/elements"));
                Assert.That(templates["getElementByProjectCommitId"], Is.EqualTo("/projects/{projectId:guid}/commits/{commitId:guid}/elements/{elementId:guid}"));

                Assert.That(templates["getProjectUsageByProjectCommitElement"],
                    Is.EqualTo("/projects/{projectId:guid}/commits/{commitId:guid}/elements/{elementId:guid}/projectUsage"));

                Assert.That(templates["getRootsByProjectCommit"], Is.EqualTo("/projects/{projectId:guid}/commits/{commitId:guid}/roots"));
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(app.DeclaredStatusCodes("getElementsByProjectCommit"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("getElementByProjectCommitId"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("getProjectUsageByProjectCommitElement"), Is.EqualTo([200, 404, 500]));
                Assert.That(app.DeclaredStatusCodes("getRootsByProjectCommit"), Is.EqualTo([200, 404, 500]));
            }
        }

        [Test]
        public async Task VerifyGetElementsByProjectCommit()
        {
            this.navigationService
                .Setup(service => service.GetElementsAsync(ProjectId, CommitId, false, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<IElement> { Records = [Record().Value], Next = Page.FromCursor(1, ElementId), Previous = Page.FromCursor(2, ElementId) });

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getElementsByProjectCommit");

            invocation.AssertPayload(StatusCodes.Status200OK, ElementId.ToString());

            // §8.1.2 pairs Element with itself, so the Core serializer emits its own metaclass name.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.Payload()[0].GetProperty("@type").GetString(), Is.EqualTo("PartDefinition"));
                Assert.That(invocation.Payload()[0].TryGetProperty("qualifiedName", out _), Is.False);
            }

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements",
                prefer: "include-derived");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.Payload()[0].GetProperty("qualifiedName").GetString(), Is.EqualTo("Package::Vehicle"));
                Assert.That(invocation.PreferenceApplied, Is.EqualTo("include-derived"));
                Assert.That(invocation.Link, Does.Contain("rel=\"next\"").And.Contain("rel=\"prev\""));
            }

            this.navigationService
                .Setup(service => service.GetElementsAsync(ProjectId, CommitId, false, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("commit.notFound", "No commit with the given id exists."));

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements");

            invocation.AssertError(StatusCodes.Status404NotFound, "getElementsByProjectCommit");

            this.navigationService
                .Setup(service => service.GetElementsAsync(ProjectId, CommitId, true, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<IElement>());

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements?excludeUsed=true");

            Assert.That(invocation.Body, Is.EqualTo("[]"));

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements?excludeUsed=sometimes");

            invocation.AssertError(StatusCodes.Status400BadRequest, "getElementsByProjectCommit");

            this.navigationService.Verify(service => service.GetElementsAsync(ProjectId, CommitId, It.IsAny<bool>(), It.IsAny<QueryParameters>(),
                It.IsAny<CancellationToken>()), Times.Exactly(4));
        }

        [Test]
        public async Task GetElementsByProjectCommit_ExcludingUsedWithDerivedProperties_DerivesFromTheUsedElements()
        {
            var real = new DataType { Id = Guid.NewGuid(), DeclaredName = "Real" };
            var mass = new Feature { Id = ElementId, DeclaredName = "mass" };
            var typing = new FeatureTyping { Id = Guid.NewGuid(), OwningRelatedElement = mass.Id, TypedFeature = mass.Id, Type = real.Id };
            mass.OwnedRelationship = [typing.Id];

            var library = LibraryGraph.Assemble([Guid.NewGuid()], [real], LibraryGraph.Empty).Value;

            this.elementGraphService.Setup(service => service.GetElementGraphAsync(ProjectId, CommitId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(ElementGraph.Assemble(CommitId, [mass, typing], library));

            this.navigationService
                .Setup(service => service.GetElementsAsync(ProjectId, CommitId, true, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<IElement> { Records = [mass, typing] });

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements?excludeUsed=true",
                prefer: "include-derived");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.Payload().GetArrayLength(), Is.EqualTo(2));
                Assert.That(invocation.Payload()[0].GetProperty("type")[0].GetProperty("@id").GetString(), Is.EqualTo(real.Id.ToString()));
                Assert.That(invocation.PreferenceApplied, Is.EqualTo("include-derived"));
            }
        }

        [Test]
        public async Task VerifyGetElementByProjectCommitId()
        {
            this.navigationService
                .Setup(service => service.GetElementByIdAsync(ProjectId, CommitId, ElementId, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Record());

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements/{ElementId}");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getElementByProjectCommitId");

            invocation.AssertPayload(StatusCodes.Status200OK, ElementId.ToString());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.Payload().TryGetProperty("qualifiedName", out _), Is.False);
                Assert.That(invocation.PreferenceApplied, Is.Empty);
                Assert.That(invocation.Vary, Is.EqualTo("Prefer"));
                this.elementGraphService.Verify(service => service.GetElementGraphAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
            }

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements/{ElementId}",
                prefer: "include-derived");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.StatusCode, Is.EqualTo(StatusCodes.Status200OK));
                Assert.That(invocation.Payload().GetProperty("qualifiedName").GetString(), Is.EqualTo("Package::Vehicle"));
                Assert.That(invocation.Payload().GetProperty("owner").GetProperty("@id").GetString(), Is.EqualTo(PackageId.ToString()));
                Assert.That(invocation.PreferenceApplied, Is.EqualTo("include-derived"));
                Assert.That(invocation.Vary, Is.EqualTo("Prefer"));
            }

            this.elementGraphService.Setup(service => service.GetElementGraphAsync(ProjectId, CommitId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.Unexpected("element.graph", "The elements of the commit could not be read."));

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements/{ElementId}",
                prefer: "include-derived");

            invocation.AssertError(StatusCodes.Status500InternalServerError, "getElementByProjectCommitId");

            Assert.That(invocation.PreferenceApplied, Is.Empty);

            this.navigationService
                .Setup(service => service.GetElementByIdAsync(ProjectId, CommitId, ElementId, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Error.NotFound("element.notFound", "No element with the given id exists."));

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements/{ElementId}");

            invocation.AssertError(StatusCodes.Status404NotFound, "getElementByProjectCommitId");
        }

        [Test]
        public async Task VerifyGetProjectUsageByProjectCommitElement()
        {
            // This route has no counterpart in §8.1.3, so it stays unimplemented even with the
            // ProjectUsageService registered.
            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/elements/{ElementId}/projectUsage");

            invocation.AssertNotYetImplemented("getProjectUsageByProjectCommitElement");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getProjectUsageByProjectCommitElement");
        }

        [Test]
        public async Task VerifyGetRootsByProjectCommit()
        {
            this.navigationService
                .Setup(service => service.GetRootElementsAsync(ProjectId, CommitId, false, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<IElement> { Records = [Record().Value] });

            var invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/roots");

            EndpointInvocation.VerifyInformationLogged(this.logger, "getRootsByProjectCommit");

            invocation.AssertPayload(StatusCodes.Status200OK, ElementId.ToString());

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/roots", prefer: "include-derived");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(invocation.Payload()[0].GetProperty("qualifiedName").GetString(), Is.EqualTo("Package::Vehicle"));
                Assert.That(invocation.PreferenceApplied, Is.EqualTo("include-derived"));
            }

            this.navigationService
                .Setup(service => service.GetRootElementsAsync(ProjectId, CommitId, false, It.IsAny<QueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<IElement>());

            invocation = await EndpointInvocation.SendAsync(EndpointHost.Client, HttpMethod.Get, $"/projects/{ProjectId}/commits/{CommitId}/roots");

            Assert.That(invocation.Body, Is.EqualTo("[]"));
        }
    }
}
