// ------------------------------------------------------------------------------------------------
//  <copyright file="ErrorTypeExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Http
{
    using ErrorOr;

    using Microsoft.AspNetCore.Http;

    /// <summary>
    /// Maps the <see cref="ErrorType"/> of a failed operation onto the status code of the HTTP response that reports it.
    /// </summary>
    public static class ErrorTypeExtensions
    {
        /// <param name="errorType">The type of the error an operation returned.</param>
        extension(ErrorType errorType)
        {
            /// <summary>
            /// Gets the status code the response reporting the error answers with: <c>400</c>, <c>401</c>, <c>403</c>, <c>404</c> or <c>409</c> for a
            /// validation, unauthorized, forbidden, not-found or conflict error, and <c>500</c> for any other type.
            /// </summary>
            public int StatusCode => errorType switch
            {
                ErrorType.Validation => StatusCodes.Status400BadRequest,
                ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status500InternalServerError
            };
        }
    }
}
