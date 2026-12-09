// ------------------------------------------------------------------------------------------------
//  <copyright file="ITypeRepository.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Persistence
{
    using System.Diagnostics.CodeAnalysis;

    using Mycelium.SDK.DTO;

    /// <summary>
    /// The contract of the type repository of one abstract model class, under which that repository is registered and resolved. It declares no
    /// member: the read is the one of <see cref="IBaseRepository"/>.
    /// </summary>
    /// <typeparam name="TThing">The DTO interface of the abstract model class the repository reads.</typeparam>
    [SuppressMessage("Major Code Smell", "S2326:Unused type parameters should be removed",
        Justification = "TThing names the abstract class the repository reads, so that each type repository is a distinct contract.")]
    public interface ITypeRepository<TThing> : IBaseRepository where TThing : class, IThing
    {
    }
}
