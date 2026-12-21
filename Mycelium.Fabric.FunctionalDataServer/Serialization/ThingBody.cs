// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingBody.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Serialization
{
    using System;
    using System.Reflection;
    using System.Threading.Tasks;

    using ErrorOr;

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// A handler parameter bound to the one object the request body carries.
    /// </summary>
    /// <typeparam name="TThing">The class of the object the body is expected to carry; for <see cref="IThing"/>, any class.</typeparam>
    /// <remarks>
    /// Binding never fails, so that the handler reports a rejected body with its own operation identifier. The object is not validated: the service
    /// layer validates it.
    /// </remarks>
    public sealed class ThingBody<TThing> : IBindableFromHttpContext<ThingBody<TThing>> where TThing : class, IThing
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ThingBody{TThing}"/> class.
        /// </summary>
        /// <param name="content">The object the body carries, or the error that prevented reading it.</param>
        public ThingBody(ErrorOr<TThing> content)
        {
            this.Content = content;
        }

        /// <summary>
        /// Gets the object the body carries, or the error that prevented reading it.
        /// </summary>
        public ErrorOr<TThing> Content { get; }

        /// <summary>
        /// Binds the parameter by reading the request body through the registered <see cref="IRequestBodyReader"/>.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being bound.</param>
        /// <param name="parameter">The handler parameter being bound.</param>
        /// <returns>The bound <see cref="ThingBody{TThing}"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        public static async ValueTask<ThingBody<TThing>> BindAsync(HttpContext context, ParameterInfo parameter)
        {
            ArgumentNullException.ThrowIfNull(context);

            var reader = context.RequestServices.GetRequiredService<IRequestBodyReader>();

            return new ThingBody<TThing>(await reader.ReadThingAsync<TThing>(context.Request));
        }
    }
}
