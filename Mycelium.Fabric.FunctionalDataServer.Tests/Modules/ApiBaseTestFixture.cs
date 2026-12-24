// ------------------------------------------------------------------------------------------------
//  <copyright file="ApiBaseTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Claims;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Carter;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Logging.Testing;
    using Microsoft.IdentityModel.JsonWebTokens;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class ApiBaseTestFixture
    {
        private const string OperationId = "getOrganization";

        private const string Subject = "test-subject";

        private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly IReadOnlyList<IThing> Things = [new Organization { Id = OrganizationId, Name = "organization" }];

        private DefaultHttpContext context;

        private FakeLogger<ApiBaseTestFixture> logger;

        private Mock<IActingUserResolver> actingUserResolver;

        private CancellationTokenSource requestAborted;

        [SetUp]
        public void SetUp()
        {
            this.requestAborted = new CancellationTokenSource();

            this.ResetContext();
        }

        [TearDown]
        public void TearDown()
        {
            this.requestAborted.Dispose();
        }

        [Test]
        public async Task VerifyHandleAsync()
        {
            var receivedToken = CancellationToken.None;

            await TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status201Created, cancellationToken =>
            {
                receivedToken = cancellationToken;

                // The acting user is recorded before the operation runs.
                this.VerifyResolved(Subject);

                return Task.FromResult(ErrorOrFactory.From(Things));
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.context.Response.StatusCode, Is.EqualTo(StatusCodes.Status201Created));
                Assert.That(this.context.Response.ContentType, Is.EqualTo(JsonResponseNegotiator.MediaType));
                Assert.That(await this.ReadBodyAsync(), Is.EqualTo(EndpointInvocation.Serialized(Things)));
                Assert.That(receivedToken, Is.EqualTo(this.requestAborted.Token));
            }

            EndpointInvocation.VerifyInformationLogged(this.logger, OperationId, OrganizationId);
            Assert.That(this.logger.LatestRecord.Message, Is.EqualTo($"{OperationId} invoked for {OrganizationId}"));

            // A route value that is not a GUID is not logged, and a route that carries no GUID logs the plain invocation.
            this.ResetContext();
            this.context.Request.RouteValues["name"] = "forged\r\nentry";

            await TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK, _ => Task.FromResult(ErrorOrFactory.From(Things)));

            EndpointInvocation.VerifyInformationLogged(this.logger, OperationId, OrganizationId);
            Assert.That(this.logger.LatestRecord.Message, Is.EqualTo($"{OperationId} invoked for {OrganizationId}"));

            this.ResetContext();
            this.context.Request.RouteValues.Remove("organizationId");
            this.context.Request.RouteValues["name"] = "forged\r\nentry";

            await TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK, _ => Task.FromResult(ErrorOrFactory.From(Things)));

            EndpointInvocation.VerifyInformationLogged(this.logger, OperationId);
            Assert.That(this.logger.LatestRecord.Message, Is.EqualTo($"{OperationId} invoked"));

            // A principal without a subject is resolved as none, and the operation still runs.
            this.ResetContext();
            this.context.User = new ClaimsPrincipal(new ClaimsIdentity());

            await TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK, _ => Task.FromResult(ErrorOrFactory.From(Things)));

            Assert.That(await this.ReadBodyAsync(), Is.EqualTo(EndpointInvocation.Serialized(Things)));
            this.VerifyResolved(null);

            // Every error type is answered with its status code, and logged once at the level that status calls for.
            (Error Error, int StatusCode, LogLevel Level)[] expectations =
            [
                (Error.Validation("body.invalid", "the body is invalid"), StatusCodes.Status400BadRequest, LogLevel.Warning),
                (Error.Unauthorized("actingUser.missing", "no acting user"), StatusCodes.Status401Unauthorized, LogLevel.Warning),
                (Error.Forbidden("access.denied", "access is denied"), StatusCodes.Status403Forbidden, LogLevel.Warning),
                (Error.NotFound("organization.notFound", "no such organization"), StatusCodes.Status404NotFound, LogLevel.Warning),
                (Error.Conflict("organization.conflict", "the organization conflicts"), StatusCodes.Status409Conflict, LogLevel.Warning),
                (Error.Failure("store.failure", "the store failed"), StatusCodes.Status500InternalServerError, LogLevel.Error),
                (Error.Unexpected("store.unexpected", "the store broke"), StatusCodes.Status500InternalServerError, LogLevel.Error)
            ];

            foreach (var (error, statusCode, level) in expectations)
            {
                this.ResetContext();

                await TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK,
                    _ => Task.FromResult<ErrorOr<IReadOnlyList<IThing>>>(error));

                await this.AssertErrorAsync(statusCode, $"{OperationId}: {error.Description}");
                EndpointInvocation.VerifyFailureLogged(this.logger, OperationId, level, error.Code);
            }

            // Several errors are answered with the status of the first, and every description.
            this.ResetContext();

            await TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK,
                _ => Task.FromResult<ErrorOr<IReadOnlyList<IThing>>>(new List<Error>
                {
                    Error.NotFound("organization.notFound", "no such organization."),
                    Error.Unexpected("store.unexpected", "the store broke.")
                }));

            await this.AssertErrorAsync(StatusCodes.Status404NotFound, $"{OperationId}: no such organization. the store broke.");
            EndpointInvocation.VerifyFailureLogged(this.logger, OperationId, LogLevel.Warning, "organization.notFound, store.unexpected");

            using (Assert.EnterMultipleScope())
            {
                await Assert.ThatAsync(() => TestApi.Handle(null, OperationId, this.logger, StatusCodes.Status200OK, _ => Task.FromResult(ErrorOrFactory.From(Things))),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => TestApi.Handle(this.context, OperationId, null, StatusCodes.Status200OK, _ => Task.FromResult(ErrorOrFactory.From(Things))),
                    Throws.TypeOf<ArgumentNullException>());

                await Assert.ThatAsync(() => TestApi.Handle<IReadOnlyList<IThing>>(this.context, OperationId, this.logger, StatusCodes.Status200OK, null),
                    Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public async Task HandleAsync_WithErrorsOfTheActingUserResolver_AnswersThemWithoutCallingTheOperation()
        {
            var called = false;

            Task<ErrorOr<Deleted>> Operation()
            {
                called = true;

                return Task.FromResult<ErrorOr<Deleted>>(Result.Deleted);
            }

            Func<Task>[] handlings =
            [
                () => TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK, _ => Operation()),
                () => TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK, ErrorOrFactory.From(42), (_, _) => Operation()),
                () => TestApi.HandleNoContent(this.context, OperationId, this.logger, StatusCodes.Status204NoContent, _ => Operation()),
                () => TestApi.HandleNoContent(this.context, OperationId, this.logger, StatusCodes.Status204NoContent, ErrorOrFactory.From(42), (_, _) => Operation())
            ];

            (Error Error, int StatusCode, LogLevel Level)[] expectations =
            [
                (Error.Validation("index.unknown", "no such index"), StatusCodes.Status400BadRequest, LogLevel.Warning),
                (Error.Unexpected("store.unexpected", "the store broke"), StatusCodes.Status500InternalServerError, LogLevel.Error)
            ];

            foreach (var handling in handlings)
            {
                foreach (var (error, statusCode, level) in expectations)
                {
                    this.ResetContext();
                    this.actingUserResolver.Setup(resolver => resolver.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(error);

                    await handling();

                    Assert.That(called, Is.False);
                    await this.AssertErrorAsync(statusCode, $"{OperationId}: {error.Description}");
                    EndpointInvocation.VerifyFailureLogged(this.logger, OperationId, level, error.Code);
                    this.VerifyResolved(Subject);
                }
            }
        }

        [Test]
        public async Task VerifyHandleAsyncWithBody()
        {
            var receivedBody = 0;

            await TestApi.Handle(this.context, OperationId, this.logger, StatusCodes.Status200OK, ErrorOrFactory.From(42), (body, _) =>
            {
                receivedBody = body;
                this.VerifyResolved(Subject);

                return Task.FromResult(ErrorOrFactory.From(Things));
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(receivedBody, Is.EqualTo(42));
                Assert.That(this.context.Response.StatusCode, Is.EqualTo(StatusCodes.Status200OK));
                Assert.That(await this.ReadBodyAsync(), Is.EqualTo(EndpointInvocation.Serialized(Things)));
            }

            EndpointInvocation.VerifyInformationLogged(this.logger, OperationId, OrganizationId);

            // A body that could not be read is answered without calling the operation.
            this.ResetContext();

            var called = false;

            await TestApi.Handle<int, IReadOnlyList<IThing>>(this.context, OperationId, this.logger, StatusCodes.Status200OK,
                RequestBodyErrors.BodyMissing(), (_, _) =>
                {
                    called = true;

                    return Task.FromResult(ErrorOrFactory.From(Things));
                });

            Assert.That(called, Is.False);
            await this.AssertErrorAsync(StatusCodes.Status400BadRequest, $"{OperationId}: The request carries no body");
            EndpointInvocation.VerifyFailureLogged(this.logger, OperationId, LogLevel.Warning, RequestBodyErrors.BodyMissingCode);
            this.actingUserResolver.VerifyNoOtherCalls();

            await Assert.ThatAsync(() => TestApi.Handle<int, IReadOnlyList<IThing>>(this.context, OperationId, this.logger, StatusCodes.Status200OK, 42, null),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyHandleNoContentAsync()
        {
            var receivedToken = CancellationToken.None;

            await TestApi.HandleNoContent(this.context, OperationId, this.logger, StatusCodes.Status204NoContent, cancellationToken =>
            {
                receivedToken = cancellationToken;
                this.VerifyResolved(Subject);

                return Task.FromResult<ErrorOr<Deleted>>(Result.Deleted);
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.context.Response.StatusCode, Is.EqualTo(StatusCodes.Status204NoContent));
                Assert.That(this.context.Response.Body.Length, Is.EqualTo(0));
                Assert.That(receivedToken, Is.EqualTo(this.requestAborted.Token));
            }

            EndpointInvocation.VerifyInformationLogged(this.logger, OperationId, OrganizationId);

            // An error is answered with its status and payload even though a success writes nothing.
            this.ResetContext();

            await TestApi.HandleNoContent(this.context, OperationId, this.logger, StatusCodes.Status204NoContent,
                _ => Task.FromResult<ErrorOr<Deleted>>(Error.Conflict("member.last", "the last administrator cannot be removed")));

            await this.AssertErrorAsync(StatusCodes.Status409Conflict, $"{OperationId}: the last administrator cannot be removed");
            EndpointInvocation.VerifyFailureLogged(this.logger, OperationId, LogLevel.Warning, "member.last");

            await Assert.ThatAsync(() => TestApi.HandleNoContent<Deleted>(this.context, OperationId, this.logger, StatusCodes.Status204NoContent, null),
                Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyHandleNoContentAsyncWithBody()
        {
            var receivedBody = 0;

            await TestApi.HandleNoContent(this.context, OperationId, this.logger, StatusCodes.Status204NoContent, ErrorOrFactory.From(42), (body, _) =>
            {
                receivedBody = body;
                this.VerifyResolved(Subject);

                return Task.FromResult<ErrorOr<Deleted>>(Result.Deleted);
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(receivedBody, Is.EqualTo(42));
                Assert.That(this.context.Response.StatusCode, Is.EqualTo(StatusCodes.Status204NoContent));
                Assert.That(this.context.Response.Body.Length, Is.EqualTo(0));
            }

            EndpointInvocation.VerifyInformationLogged(this.logger, OperationId, OrganizationId);

            // A body that could not be read is answered without calling the operation.
            this.ResetContext();

            var called = false;

            await TestApi.HandleNoContent<int, Deleted>(this.context, OperationId, this.logger, StatusCodes.Status204NoContent,
                RequestBodyErrors.BodyInvalid("it carries 2 objects"), (_, _) =>
                {
                    called = true;

                    return Task.FromResult<ErrorOr<Deleted>>(Result.Deleted);
                });

            Assert.That(called, Is.False);
            await this.AssertErrorAsync(StatusCodes.Status400BadRequest, $"{OperationId}: The request body is not the JSON the route expects: it carries 2 objects");
            EndpointInvocation.VerifyFailureLogged(this.logger, OperationId, LogLevel.Warning, RequestBodyErrors.BodyInvalidCode);
            this.actingUserResolver.VerifyNoOtherCalls();

            await Assert.ThatAsync(() => TestApi.HandleNoContent<int, Deleted>(this.context, OperationId, this.logger, StatusCodes.Status204NoContent, 42, null),
                Throws.TypeOf<ArgumentNullException>());
        }

        private void ResetContext()
        {
            this.logger = new FakeLogger<ApiBaseTestFixture>();
            this.actingUserResolver = new Mock<IActingUserResolver>();
            this.actingUserResolver.Setup(resolver => resolver.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success);

            this.context = new DefaultHttpContext
            {
                RequestServices = new ServiceCollection()
                    .AddSingleton<IResponseNegotiator>(new JsonResponseNegotiator(new Serializer()))
                    .AddSingleton(this.actingUserResolver.Object)
                    .BuildServiceProvider(),
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, Subject)])),
                RequestAborted = this.requestAborted.Token,
                Response =
                {
                    Body = new MemoryStream()
                }
            };

            this.context.Request.RouteValues["organizationId"] = OrganizationId;
        }

        private void VerifyResolved(string externalIdentifier)
        {
            this.actingUserResolver.Verify(resolver => resolver.ResolveAsync(externalIdentifier, this.requestAborted.Token), Times.Once);
            this.actingUserResolver.VerifyNoOtherCalls();
        }

        private async Task<string> ReadBodyAsync()
        {
            this.context.Response.Body.Seek(0, SeekOrigin.Begin);

            using var reader = new StreamReader(this.context.Response.Body, leaveOpen: true);

            return await reader.ReadToEndAsync();
        }

        private async Task AssertErrorAsync(int statusCode, string description)
        {
            var error = JsonDocument.Parse(await this.ReadBodyAsync()).RootElement;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(this.context.Response.StatusCode, Is.EqualTo(statusCode));
                Assert.That(this.context.Response.ContentType, Is.EqualTo(JsonResponseNegotiator.MediaType));
                Assert.That(error.GetProperty("@type").GetString(), Is.EqualTo("Error"));
                Assert.That(error.GetProperty("description").GetString(), Is.EqualTo(description));
            }
        }

        // Exposes the protected frame of ApiBase to the fixture.
        private sealed class TestApi : ApiBase
        {
            internal static Task Handle<TResult>(HttpContext context, string operationId, ILogger logger, int statusCode,
                Func<CancellationToken, Task<ErrorOr<TResult>>> operation)
            {
                return HandleAsync(context, operationId, logger, statusCode, operation);
            }

            internal static Task Handle<TBody, TResult>(HttpContext context, string operationId, ILogger logger, int statusCode, ErrorOr<TBody> body,
                Func<TBody, CancellationToken, Task<ErrorOr<TResult>>> operation)
            {
                return HandleAsync(context, operationId, logger, statusCode, body, operation);
            }

            internal static Task HandleNoContent<TResult>(HttpContext context, string operationId, ILogger logger, int statusCode,
                Func<CancellationToken, Task<ErrorOr<TResult>>> operation)
            {
                return HandleNoContentAsync(context, operationId, logger, statusCode, operation);
            }

            internal static Task HandleNoContent<TBody, TResult>(HttpContext context, string operationId, ILogger logger, int statusCode, ErrorOr<TBody> body,
                Func<TBody, CancellationToken, Task<ErrorOr<TResult>>> operation)
            {
                return HandleNoContentAsync(context, operationId, logger, statusCode, body, operation);
            }
        }
    }
}
