// ------------------------------------------------------------------------------------------------
//  <copyright file="KeycloakOptions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Identity
{
    /// <summary>
    /// The settings of the <see cref="KeycloakIdentityProviderClient"/>, read from the <c>Keycloak</c> section of the configuration. The composition
    /// root checks the required ones before the host runs.
    /// </summary>
    public class KeycloakOptions
    {
        /// <summary>
        /// The name of the section of the configuration that holds these settings.
        /// </summary>
        public const string SectionName = "Keycloak";

        /// <summary>
        /// Gets or sets the address of Keycloak, without the realm. Required.
        /// </summary>
        public string BaseAddress { get; set; }

        /// <summary>
        /// Gets or sets the realm that holds the users. Required.
        /// </summary>
        public string Realm { get; set; }

        /// <summary>
        /// Gets or sets the confidential client the Functional Data server signs in as. Required.
        /// </summary>
        public string ClientId { get; set; }

        /// <summary>
        /// Gets or sets the secret of the client named by <see cref="ClientId"/>, which is never committed, printed or logged. Required.
        /// </summary>
        public string ClientSecret { get; set; }

        /// <summary>
        /// Gets or sets the positive time-out of one request, in seconds.
        /// </summary>
        public int TimeoutSeconds { get; set; } = 10;
    }
}
