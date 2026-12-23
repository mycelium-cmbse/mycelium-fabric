// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingPatchBody.cs" company="Starion Group S.A.">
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
    /// A handler parameter bound to the patch of an object that the body of a <c>PATCH</c> request carries.
    /// </summary>
    /// <typeparam name="TThing">The class of the object the patch updates.</typeparam>
    /// <remarks>
    /// Binding never fails, so that the handler reports a rejected body with its own operation identifier. The patch is applied, and the patched
    /// object validated, after binding.
    /// </remarks>
    public sealed class ThingPatchBody<TThing> : IBindableFromHttpContext<ThingPatchBody<TThing>> where TThing : class, IThing
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ThingPatchBody{TThing}"/> class.
        /// </summary>
        /// <param name="content">The patch the body carries, or the error that prevented reading it.</param>
        public ThingPatchBody(ErrorOr<ThingPatch<TThing>> content)
        {
            this.Content = content;
        }

        /// <summary>
        /// Gets the patch the body carries, or the error that prevented reading it.
        /// </summary>
        public ErrorOr<ThingPatch<TThing>> Content { get; }

        /// <summary>
        /// Binds the parameter by reading the request body through the registered <see cref="IRequestBodyReader"/>.
        /// </summary>
        /// <param name="context">The <see cref="HttpContext"/> of the request being bound.</param>
        /// <param name="parameter">The handler parameter being bound.</param>
        /// <returns>The bound <see cref="ThingPatchBody{TThing}"/>.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        public static async ValueTask<ThingPatchBody<TThing>> BindAsync(HttpContext context, ParameterInfo parameter)
        {
            ArgumentNullException.ThrowIfNull(context);

            var reader = context.RequestServices.GetRequiredService<IRequestBodyReader>();

            return new ThingPatchBody<TThing>(await reader.ReadPatchAsync<TThing>(context.Request));
        }
    }
}
