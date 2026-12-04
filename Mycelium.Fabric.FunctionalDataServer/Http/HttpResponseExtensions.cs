// ------------------------------------------------------------------------------------------------
//  <copyright file="HttpResponseExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Http
{
    using System;
    using System.Threading.Tasks;

    using Carter.Response;

    using Microsoft.AspNetCore.Http;

    /// <summary>
    /// Writes the error model of the Mycelium Functional Data Service interface control document onto a response.
    /// </summary>
    public static class HttpResponseExtensions
    {
        /// <param name="response">The response the error is written to.</param>
        extension(HttpResponse response)
        {
            /// <summary>
            /// Writes the interface control document <see cref="Error"/> model through content negotiation, as every error response of the service is.
            /// </summary>
            /// <param name="statusCode">The status code of the response.</param>
            /// <param name="description">The description of the error.</param>
            /// <returns>A <see cref="Task"/> that completes once the response is written.</returns>
            /// <exception cref="ArgumentNullException">The response is null.</exception>
            public Task NegotiateErrorAsync(int statusCode, string description)
            {
                ArgumentNullException.ThrowIfNull(response);

                response.StatusCode = statusCode;

                return response.Negotiate(new Error { Description = description }, response.HttpContext.RequestAborted);
            }
        }
    }
}
