// ------------------------------------------------------------------------------------------------
//  <copyright file="SessionApi.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Modules
{
    using System.Threading.Tasks;

    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Http;

    /// <summary>
    /// Hand-coded request handlers for the Session routes registered by the generated companion partial.
    /// </summary>
    /// <remarks>
    /// Binds the operations of the <c>Session</c> tag of the Mycelium Functional Data Service ICD 0.4.2 to their routes. The interface control
    /// document describes the tag as: The single call a client makes when it opens a session.
    /// <para>
    /// No operation is implemented yet: each handler logs its invocation and answers <c>500</c> until the Functional Data services behind it exist.
    /// </para>
    /// </remarks>
    public partial class SessionApi : ApiBase
    {
        /// <summary>
        /// Handles <c>GET /mycelium/session</c>: <c>getSession</c>, “Get session” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Not yet implemented — answers <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task GetSession(HttpContext context, ILogger<SessionApi> logger)
        {
            const string operationId = "getSession";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            return NotYetImplemented(context, operationId);
        }
    }
}
