// ------------------------------------------------------------------------------------------------
//  <copyright file="AuthApi.cs" company="Starion Group S.A.">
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
    /// Hand-coded request handler of the internal <c>checkAccess</c> route, which the generated companion partial registers but does not generate.
    /// </summary>
    /// <remarks>
    /// Binds the operations of the <c>Auth</c> tag of the Mycelium Functional Data Service ICD 0.4.2 to their routes. The interface control document
    /// describes the tag as: The nginx auth_request target guarding the Concurrent Server, answering 200, 401 or 403 and stamping the resolved account
    /// onto the request it forwards.
    /// <para>
    /// The operation is not implemented yet: the handler logs its invocation and answers <c>500</c> until the identity provider integration behind it exists.
    /// </para>
    /// </remarks>
    public partial class AuthApi : ApiBase
    {
        /// <summary>
        /// The header carrying the URI of the request being checked, which the nginx auth subrequest does not carry itself.
        /// </summary>
        private const string OriginalUriHeader = "X-Original-URI";

        /// <summary>
        /// The header carrying the verb of the request being checked, since the nginx auth subrequest is always a <c>GET</c>.
        /// </summary>
        private const string OriginalMethodHeader = "X-Original-Method";

        /// <summary>
        /// Handles <c>GET /internal/auth</c>: <c>checkAccess</c>, “Check access” (Mycelium Functional Data Service ICD 0.4.2).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="originalUri">The <c>X-Original-URI</c> header: the request being checked, forwarded by nginx.</param>
        /// <param name="originalMethod">The <c>X-Original-Method</c> header: the verb the action is inferred from.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// The interface control document describes the operation as: Authenticates and authorises a request bound for the Concurrent Server, before
        /// nginx forwards it there. It is never invoked ahead of a request to any other route in this document, each of which checks its own requests.
        /// <para>
        /// The nginx subrequest carries the bearer token of the request being checked, so a request without a valid one never reaches this handler:
        /// the fallback authorization policy answers it <c>401</c>, as it does for every route of this service. Both headers
        /// are required by the interface control document, so a request missing either is answered <c>400</c>. Authorizing the action (<c>403</c>) and
        /// stamping the resolved account onto the request are not yet implemented — answers <c>500</c> with an interface control document
        /// <c>Error</c> payload.
        /// </para>
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static Task CheckAccess(HttpContext context, [FromHeader(Name = OriginalUriHeader)] string originalUri, [FromHeader(Name = OriginalMethodHeader)] string originalMethod, ILogger<AuthApi> logger)
        {
            const string operationId = "checkAccess";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            if (string.IsNullOrWhiteSpace(originalUri) || string.IsNullOrWhiteSpace(originalMethod))
            {
                return Invalid(context, operationId, $"the {OriginalUriHeader} and {OriginalMethodHeader} headers are required.");
            }

            return NotYetImplemented(context, operationId);
        }
    }
}
