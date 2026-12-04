// ------------------------------------------------------------------------------------------------
//  <copyright file="NegotiatedExceptionHandler.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Http
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.WebUtilities;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// Answers an exception no handler caught with the interface control document <see cref="Error"/> model, through content negotiation.
    /// </summary>
    public sealed class NegotiatedExceptionHandler : IExceptionHandler
    {
        /// <summary>
        /// The endpoint logged for a request that failed before routing selected one.
        /// </summary>
        private const string UnroutedEndpoint = "Unrouted request";

        /// <summary>
        /// Initializes a new instance of the <see cref="NegotiatedExceptionHandler"/> class.
        /// </summary>
        /// <param name="logger">The (injected) logger the exception is recorded with.</param>
        /// <exception cref="ArgumentNullException"><paramref name="logger"/> is null.</exception>
        public NegotiatedExceptionHandler(ILogger<NegotiatedExceptionHandler> logger)
        {
            ArgumentNullException.ThrowIfNull(logger);

            this.Logger = logger;
        }

        /// <summary>
        /// Gets the (injected) logger the exception is recorded with.
        /// </summary>
        private ILogger<NegotiatedExceptionHandler> Logger { get; }

        /// <summary>
        /// Writes the response reporting an exception: the status of a <see cref="BadHttpRequestException"/>, otherwise a logged <c>500</c>.
        /// </summary>
        /// <param name="httpContext">The <see cref="HttpContext"/> of the request.</param>
        /// <param name="exception">The exception no handler caught.</param>
        /// <param name="cancellationToken">The <see cref="CancellationToken"/> of the request.</param>
        /// <returns><c>true</c>, since every exception is answered, or needs no answer once the client has gone.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="httpContext"/> is null.</exception>
        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(httpContext);

            switch (exception)
            {
                case OperationCanceledException when httpContext.RequestAborted.IsCancellationRequested:
                    return true;

                case BadHttpRequestException badRequest:
                    await httpContext.Response.NegotiateErrorAsync(badRequest.StatusCode,
                        $"{ReasonPhrases.GetReasonPhrase(badRequest.StatusCode)}: {httpContext.Request.Method} {httpContext.Request.Path}");

                    return true;

                default:
                    if (this.Logger.IsEnabled(LogLevel.Error))
                    {
                        this.Logger.LogError(exception, "{Endpoint} failed unexpectedly (trace {TraceIdentifier})", httpContext.GetEndpoint()?.DisplayName ?? UnroutedEndpoint,
                            httpContext.TraceIdentifier);
                    }

                    await httpContext.Response.NegotiateErrorAsync(StatusCodes.Status500InternalServerError, "The server did not complete the request.");

                    return true;
            }
        }
    }
}
