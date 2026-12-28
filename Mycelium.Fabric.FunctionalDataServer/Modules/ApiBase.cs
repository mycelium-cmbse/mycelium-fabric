// ------------------------------------------------------------------------------------------------
//  <copyright file="ApiBase.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Carter.Response;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Routing;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Logging;
    using Microsoft.IdentityModel.JsonWebTokens;

    using Mycelium.Fabric.FunctionalDataServer.Http;
    using Mycelium.Fabric.FunctionalDataServer.Services;

    using Error = ErrorOr.Error;

    /// <summary>
    /// Base class of the Carter modules, carrying the frame every request handler runs in: the invocation log, the errors of the request body, the
    /// acting user of the request, the call of the operation, and the response that reports its result or its errors.
    /// </summary>
    /// <remarks>
    /// Modules are singletons, so handlers take their services as <c>[FromServices]</c> parameters, which the host registers for every route it serves.
    /// The frame gives the subject claim of the authenticated principal to the <see cref="IActingUserResolver"/> of the request services; when that
    /// returns errors, they are answered like those of the operation, which is not called.
    /// An exception the operation raises is not caught here: the <see cref="NegotiatedExceptionHandler"/> answers it.
    /// </remarks>
    public abstract class ApiBase
    {
        /// <summary>
        /// The log message template of the invocation of an operation whose route carries no identifier.
        /// </summary>
        protected const string InvokedLogTemplate = "{OperationId} invoked";

        /// <summary>
        /// The log message template of the invocation of an operation whose route carries identifiers: the route values that are GUIDs.
        /// </summary>
        private const string InvokedForIdentifiersLogTemplate = "{OperationId} invoked for {Identifiers}";

        /// <summary>
        /// The log message template of an operation that returned errors.
        /// </summary>
        private const string FailedLogTemplate = "{OperationId} failed with status {StatusCode}: {ErrorCodes}: {ErrorDescriptions}";

        /// <summary>
        /// Runs an operation and writes its result with the specified status code, or the response reporting its errors.
        /// </summary>
        /// <typeparam name="TResult">The type of the result the operation returns.</typeparam>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="operationId">The operation identifier of the route.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="statusCode">The status code of a successful result.</param>
        /// <param name="operation">The operation, given the <see cref="CancellationToken"/> of the request.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="logger"/> or <paramref name="operation"/> is null.</exception>
        protected static Task HandleAsync<TResult>(HttpContext context, string operationId, ILogger logger, int statusCode,
            Func<CancellationToken, Task<ErrorOr<TResult>>> operation)
        {
            return RunAsync(context, operationId, logger, statusCode, true, Result.Success, WithoutBody(operation));
        }

        /// <summary>
        /// Runs an operation on the request body and writes its result with the specified status code, or the response reporting its errors or
        /// those of the body, in which case the operation is not called.
        /// </summary>
        /// <typeparam name="TBody">The type of the content the request body carries.</typeparam>
        /// <typeparam name="TResult">The type of the result the operation returns.</typeparam>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="operationId">The operation identifier of the route.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="statusCode">The status code of a successful result.</param>
        /// <param name="body">The content the request body carries, or the errors that prevented reading it.</param>
        /// <param name="operation">The operation, given the content of the body and the <see cref="CancellationToken"/> of the request.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="logger"/> or <paramref name="operation"/> is null.</exception>
        protected static Task HandleAsync<TBody, TResult>(HttpContext context, string operationId, ILogger logger, int statusCode, ErrorOr<TBody> body,
            Func<TBody, CancellationToken, Task<ErrorOr<TResult>>> operation)
        {
            return RunAsync(context, operationId, logger, statusCode, true, body, operation);
        }

        /// <summary>
        /// Runs an operation and answers with the specified status code and no body, or with the response reporting its errors.
        /// </summary>
        /// <typeparam name="TResult">The type of the result the operation returns, which is not written.</typeparam>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="operationId">The operation identifier of the route.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="statusCode">The status code of a successful result.</param>
        /// <param name="operation">The operation, given the <see cref="CancellationToken"/> of the request.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="logger"/> or <paramref name="operation"/> is null.</exception>
        protected static Task HandleNoContentAsync<TResult>(HttpContext context, string operationId, ILogger logger, int statusCode,
            Func<CancellationToken, Task<ErrorOr<TResult>>> operation)
        {
            return RunAsync(context, operationId, logger, statusCode, false, Result.Success, WithoutBody(operation));
        }

        /// <summary>
        /// Runs an operation on the request body and answers with the specified status code and no body, or with the response reporting its errors
        /// or those of the body, in which case the operation is not called.
        /// </summary>
        /// <typeparam name="TBody">The type of the content the request body carries.</typeparam>
        /// <typeparam name="TResult">The type of the result the operation returns, which is not written.</typeparam>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="operationId">The operation identifier of the route.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="statusCode">The status code of a successful result.</param>
        /// <param name="body">The content the request body carries, or the errors that prevented reading it.</param>
        /// <param name="operation">The operation, given the content of the body and the <see cref="CancellationToken"/> of the request.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="logger"/> or <paramref name="operation"/> is null.</exception>
        protected static Task HandleNoContentAsync<TBody, TResult>(HttpContext context, string operationId, ILogger logger, int statusCode, ErrorOr<TBody> body,
            Func<TBody, CancellationToken, Task<ErrorOr<TResult>>> operation)
        {
            return RunAsync(context, operationId, logger, statusCode, false, body, operation);
        }

        /// <summary>
        /// Writes the <c>500</c> response of a route this server does not implement yet.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operationId">The operation id of the route.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        protected static Task NotYetImplemented(HttpContext context, string operationId)
        {
            ArgumentNullException.ThrowIfNull(context);

            return context.Response.NegotiateErrorAsync(StatusCodes.Status500InternalServerError, $"{operationId}: {OperationErrors.NotImplemented().Description}");
        }

        /// <summary>
        /// Writes the <c>400</c> response for a request the interface control document does not accept.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext" /> of the request.</param>
        /// <param name="operationId">The operation id of the route.</param>
        /// <param name="detail">What is invalid.</param>
        /// <returns>A <see cref="Task" /> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        protected static Task Invalid(HttpContext context, string operationId, string detail)
        {
            ArgumentNullException.ThrowIfNull(context);

            return context.Response.NegotiateErrorAsync(StatusCodes.Status400BadRequest, $"{operationId}: {detail}");
        }

        /// <summary>
        /// Gives an operation that takes no request body the form of one that does, where <see cref="Success"/> stands for the body.
        /// </summary>
        /// <typeparam name="TResult">The type of the result the operation returns.</typeparam>
        /// <param name="operation">The operation, given the <see cref="CancellationToken"/> of the request.</param>
        /// <returns>The operation, given a body it ignores and the <see cref="CancellationToken"/> of the request.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="operation"/> is null.</exception>
        private static Func<Success, CancellationToken, Task<ErrorOr<TResult>>> WithoutBody<TResult>(Func<CancellationToken, Task<ErrorOr<TResult>>> operation)
        {
            ArgumentNullException.ThrowIfNull(operation);

            return (_, cancellationToken) => operation(cancellationToken);
        }

        /// <summary>
        /// Logs the invocation, records the acting user of the request, runs the operation with the <see cref="CancellationToken"/> of the request, and
        /// writes the response: the status code and, when <paramref name="writesContent"/> is set, the result on success; the status code of the
        /// first error and the descriptions of every error on failure, which is logged once. The errors of the body are answered before the acting
        /// user is resolved, and those of its resolution before the operation is called.
        /// </summary>
        /// <typeparam name="TBody">The type of the content the request body carries.</typeparam>
        /// <typeparam name="TResult">The type of the result the operation returns.</typeparam>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="operationId">The operation identifier of the route.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="statusCode">The status code of a successful result.</param>
        /// <param name="writesContent">Whether a successful result is written as the response body.</param>
        /// <param name="body">The content the request body carries, or the errors that prevented reading it.</param>
        /// <param name="operation">The operation, given the content of the body and the <see cref="CancellationToken"/> of the request.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="logger"/> or <paramref name="operation"/> is null.</exception>
        private static async Task RunAsync<TBody, TResult>(HttpContext context, string operationId, ILogger logger, int statusCode, bool writesContent,
            ErrorOr<TBody> body, Func<TBody, CancellationToken, Task<ErrorOr<TResult>>> operation)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(logger);
            ArgumentNullException.ThrowIfNull(operation);

            LogInvocation(logger, operationId, context.Request.RouteValues);

            if (body.IsError)
            {
                await FailedAsync(context, operationId, logger, body.Errors);

                return;
            }

            var actingUserResolver = context.RequestServices.GetRequiredService<IActingUserResolver>();
            var resolution = await actingUserResolver.ResolveAsync(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, context.RequestAborted);

            if (resolution.IsError)
            {
                await FailedAsync(context, operationId, logger, resolution.Errors);

                return;
            }

            var result = await operation(body.Value, context.RequestAborted);

            if (result.IsError)
            {
                await FailedAsync(context, operationId, logger, result.Errors);

                return;
            }

            context.Response.StatusCode = statusCode;

            if (writesContent)
            {
                await context.Response.Negotiate(result.Value, context.RequestAborted);
            }
        }

        /// <summary>
        /// Logs the failure of a request once, at <see cref="LogLevel.Warning"/> for a status below <c>500</c> and at <see cref="LogLevel.Error"/>
        /// otherwise, and writes the response reporting its errors with the status code of the first one.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="operationId">The operation identifier of the route.</param>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="errors">The errors of the request body, of the resolution of the acting user or of the operation.</param>
        /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
        private static Task FailedAsync(HttpContext context, string operationId, ILogger logger, List<Error> errors)
        {
            var statusCode = errors[0].Type.StatusCode;
            var level = statusCode < StatusCodes.Status500InternalServerError ? LogLevel.Warning : LogLevel.Error;
            var descriptions = string.Join(" ", errors.Select(error => error.Description));

            if (logger.IsEnabled(level))
            {
                logger.Log(level, FailedLogTemplate, operationId, statusCode, string.Join(", ", errors.Select(error => error.Code)), descriptions);
            }

            return context.Response.NegotiateErrorAsync(statusCode, $"{operationId}: {descriptions}");
        }

        /// <summary>
        /// Logs the invocation of an operation once, at <see cref="LogLevel.Information"/>, with the identifiers its route carries: the route values
        /// that parse as a <see cref="Guid"/>, in route order. A route value that is not a GUID is not logged, nor is the name of any route value.
        /// </summary>
        /// <param name="logger">The logger of the module.</param>
        /// <param name="operationId">The operation identifier of the route.</param>
        /// <param name="routeValues">The route values of the request, of which only those that parse as a <see cref="Guid"/> are logged.</param>
        private static void LogInvocation(ILogger logger, string operationId, RouteValueDictionary routeValues)
        {
            if (!logger.IsEnabled(LogLevel.Information))
            {
                return;
            }

            var identifiers = routeValues.Values
                .Select(routeValue => Guid.TryParse(routeValue?.ToString(), out var identifier) ? identifier : (Guid?)null)
                .OfType<Guid>()
                .ToList();

            if (identifiers.Count == 0)
            {
                logger.LogInformation(InvokedLogTemplate, operationId);

                return;
            }

            logger.LogInformation(InvokedForIdentifiersLogTemplate, operationId, string.Join(", ", identifiers));
        }
    }
}
