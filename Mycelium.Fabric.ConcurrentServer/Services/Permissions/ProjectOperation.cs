// ------------------------------------------------------------------------------------------------
//  <copyright file="ProjectOperation.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Services.Permissions
{
    /// <summary>
    /// The kinds of change an actor attempts on a project, each of which an <see cref="IPermissionPolicy"/> may allow or forbid.
    /// </summary>
    public enum ProjectOperation
    {
        /// <summary>
        /// Commits a change to a branch.
        /// </summary>
        Commit,

        /// <summary>
        /// Merges commits into a branch.
        /// </summary>
        Merge,

        /// <summary>
        /// Creates or deletes a branch.
        /// </summary>
        ManageBranches,

        /// <summary>
        /// Creates or deletes a tag.
        /// </summary>
        ManageTags,

        /// <summary>
        /// Creates or deletes a project usage.
        /// </summary>
        ManageUsages,

        /// <summary>
        /// Creates or deletes an external relationship.
        /// </summary>
        ManageExternalRelationships,

        /// <summary>
        /// Creates, updates or deletes a query.
        /// </summary>
        ManageQueries,

        /// <summary>
        /// Creates, updates or deletes the project itself, or sets its default branch.
        /// </summary>
        Administer
    }
}
