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

    using Microsoft.AspNetCore.Authentication;
    using Microsoft.AspNetCore.Authentication.JwtBearer;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Logging;

    using Mycelium.Fabric.FunctionalDataServer.Http;

    /// <summary>
    /// Hand-coded request handlers for the Auth routes registered by the generated companion partial.
    /// </summary>
    /// <remarks>
    /// Binds the operations of the <c>Auth</c> tag of the Mycelium Functional Data Service ICD 0.4.1 to their routes. The interface control document
    /// describes the tag as: The nginx auth_request target, answering 200, 401 or 403 and stamping the resolved account onto the request it allows.
    /// <para>
    /// No operation is implemented yet: each handler logs its invocation and answers <c>500</c> until the Functional Data services behind it exist.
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
        /// Handles <c>GET /internal/auth</c>: <c>checkAccess</c>, “Check access” (Mycelium Functional Data Service ICD 0.4.1).
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being handled.</param>
        /// <param name="originalUri">The <c>X-Original-URI</c> header: the request being checked, forwarded by nginx.</param>
        /// <param name="originalMethod">The <c>X-Original-Method</c> header: the verb the action is inferred from.</param>
        /// <param name="logger">The <see cref="ILogger"/> resolved from the request services.</param>
        /// <returns>A <see cref="Task"/> that completes once the response has been written.</returns>
        /// <remarks>
        /// Both headers are required by the interface control document, so a request missing either is answered <c>400</c>. The bearer token the
        /// nginx subrequest forwards is then validated against the <c>bearerAuth</c> JWT scheme the interface control document declares, and a request
        /// without a valid token is answered <c>401</c>. Authorizing the action (<c>403</c>) and stamping the resolved account onto the request are not
        /// yet implemented — an authenticated request is answered <c>500</c> with an interface control document <c>Error</c> payload.
        /// </remarks>
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(typeof(Error), StatusCodes.Status500InternalServerError)]
        private static async Task CheckAccess(HttpContext context, [FromHeader(Name = OriginalUriHeader)] string originalUri, [FromHeader(Name = OriginalMethodHeader)] string originalMethod, ILogger<AuthApi> logger)
        {
            const string operationId = "checkAccess";

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(InvokedLogTemplate, operationId);
            }

            if (string.IsNullOrWhiteSpace(originalUri) || string.IsNullOrWhiteSpace(originalMethod))
            {
                await Invalid(context, operationId, $"the {OriginalUriHeader} and {OriginalMethodHeader} headers are required.");

                return;
            }

            var authentication = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);

            if (!authentication.Succeeded)
            {
                await Unauthenticated(context, operationId);

                return;
            }

            await NotYetImplemented(context, operationId);
        }
    }
}
