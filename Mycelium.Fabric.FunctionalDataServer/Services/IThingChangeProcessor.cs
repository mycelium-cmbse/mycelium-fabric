// ------------------------------------------------------------------------------------------------
//  <copyright file="IThingChangeProcessor.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Http;

    /// <summary>
    /// Runs the parts of a service operation that cross classes, once for the services of every class: the transaction, the dispatch of each
    /// object to the <see cref="IThingService"/> of its class, the acting user, the containment check, the includes and the operation log.
    /// </summary>
    public interface IThingChangeProcessor
    {
        /// <summary>
        /// Runs a read in a read-only transaction: the read of the requested objects, then the includes that <paramref name="queryParameter"/>
        /// requests, then the after-read check of every returned object by the service of its class.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, as logged and named in error descriptions.</param>
        /// <param name="operation">The name of the read, as logged.</param>
        /// <param name="queryParameter">The <see cref="QueryParameter"/> of the read.</param>
        /// <param name="read">The read of the requested objects by the service, inside the transaction.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>The objects read followed by the included objects, each object once, or the errors of the read or of a check.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="queryParameter"/> or <paramref name="read"/> is null.</exception>
        Task<ErrorOr<IReadOnlyList<IThing>>> ReadAsync(string classKind, string operation, QueryParameter queryParameter,
            Func<IDataStoreTransaction, Task<ErrorOr<IReadOnlyList<IThing>>>> read, CancellationToken cancellationToken);

        /// <summary>
        /// Creates the specified objects, which can be of different classes, with the required parts the services create for them, in one
        /// read-write transaction.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, as logged and named in error descriptions.</param>
        /// <param name="things">The objects to create.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects created, the created parts included, which list in their collections stored through their opposite what the data store
        /// holds; or the errors of the creation, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        Task<ErrorOr<IReadOnlyList<IThing>>> CreateAsync(string classKind, IReadOnlyList<IThing> things, CancellationToken cancellationToken);

        /// <summary>
        /// Updates the specified objects, which can be of different classes, in one read-write transaction.
        /// </summary>
        /// <param name="classKind">The class kind of the service whose operation was called, as logged and named in error descriptions.</param>
        /// <param name="things">The new states of the objects, each identified by its <see cref="IThing.Id"/>.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// The objects updated, which list in their collections stored through their opposite what the data store holds; or the errors of the
        /// update, in which case nothing is written.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="things"/> is null.</exception>
        Task<ErrorOr<IReadOnlyList<IThing>>> UpdateAsync(string classKind, IReadOnlyList<IThing> things, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes the objects of the class of the service whose operation was called that have the specified identifiers, in one read-write
        /// transaction, each through that service; the database removes the objects they contain, of whatever class.
        /// </summary>
        /// <param name="classKind">
        /// The class kind of the service whose operation was called, to which the delete is limited, as logged and named in error descriptions.
        /// </param>
        /// <param name="ids">The identifiers of the objects to delete.</param>
        /// <param name="cancellationToken">The token canceling the operation.</param>
        /// <returns>
        /// <see cref="Deleted"/>; a not-found error naming every identifier that names no stored object of <paramref name="classKind"/>, in which case
        /// nothing is deleted; or the errors of the deletion, in which case nothing is deleted.
        /// </returns>
        /// <exception cref="ArgumentNullException"><paramref name="ids"/> is null.</exception>
        Task<ErrorOr<Deleted>> DeleteAsync(string classKind, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);
    }
}
