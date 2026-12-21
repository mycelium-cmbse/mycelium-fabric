// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingsBody.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// A handler parameter bound to the list of objects the request body carries.
    /// </summary>
    /// <typeparam name="TThing">The class of the objects the body is expected to carry; for <see cref="IThing"/>, any class.</typeparam>
    /// <remarks>
    /// Binding never fails, so that the handler reports a rejected body with its own operation identifier. The objects are not validated: the
    /// service layer validates them.
    /// </remarks>
    public sealed class ThingsBody<TThing> : IBindableFromHttpContext<ThingsBody<TThing>> where TThing : class, IThing
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ThingsBody{TThing}"/> class.
        /// </summary>
        /// <param name="content">The objects the body carries, or the error that prevented reading them.</param>
        public ThingsBody(ErrorOr<IReadOnlyList<TThing>> content)
        {
            this.Content = content;
        }

        /// <summary>
        /// Gets the objects the body carries, in body order, or the error that prevented reading them.
        /// </summary>
        public ErrorOr<IReadOnlyList<TThing>> Content { get; }

        /// <summary>
        /// Binds the parameter by reading the request body through the registered <see cref="IRequestBodyReader"/>.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being bound.</param>
        /// <param name="parameter">The handler parameter being bound.</param>
        /// <returns>The bound <see cref="ThingsBody{TThing}"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        public static async ValueTask<ThingsBody<TThing>> BindAsync(HttpContext context, ParameterInfo parameter)
        {
            ArgumentNullException.ThrowIfNull(context);

            var reader = context.RequestServices.GetRequiredService<IRequestBodyReader>();

            return new ThingsBody<TThing>(await reader.ReadThingsAsync<TThing>(context.Request));
        }
    }
}
