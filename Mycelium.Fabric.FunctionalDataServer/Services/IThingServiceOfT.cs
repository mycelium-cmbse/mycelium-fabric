// ------------------------------------------------------------------------------------------------
//  <copyright file="IThingServiceOfT.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Services
{
    using System.Diagnostics.CodeAnalysis;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// The contract under which the service of one concrete model class is registered for its steps, so that <see cref="ThingServiceProvider"/>
    /// resolves the steps through a registration that no <c>I&lt;ConcreteClass&gt;Service</c> leads to. Only the <see cref="ThingChangeProcessor"/>
    /// calls them, through <see cref="IThingServiceProvider"/>, except for the validation of a containment chain, which the
    /// <see cref="ContainmentChainValidator"/> starts and the service of each owner continues. It declares no member: the steps are the ones of
    /// <see cref="IThingService"/>.
    /// </summary>
    /// <typeparam name="TThing">The DTO interface of the concrete model class the service is for.</typeparam>
    [SuppressMessage("Major Code Smell", "S2326:Unused type parameters should be removed",
        Justification = "TThing names the concrete class the service is for, so that the steps of each service are registered under a distinct contract.")]
    public interface IThingService<TThing> : IThingService where TThing : class, IThing
    {
    }
}
