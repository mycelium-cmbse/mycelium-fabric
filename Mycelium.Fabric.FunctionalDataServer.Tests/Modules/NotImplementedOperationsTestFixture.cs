// ------------------------------------------------------------------------------------------------
//  <copyright file="NotImplementedOperationsTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Modules
{
    using System;
    using System.Linq;
    using System.Threading.Tasks;

    using ErrorOr;

    using Moq;

    using Mycelium.Fabric.FunctionalDataServer.Modules;
    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Services;

    using NUnit.Framework;

    // Covers the members of the operations classes that are not implemented yet: every member of InvitationsOperations and SessionOperations, and
    // the remaining members of OrganizationsOperations, ProjectsOperations and UsersOperations. Their services are strict mocks, so that a call fails.
    [TestFixture]
    public class NotImplementedOperationsTestFixture
    {
        [Test]
        public async Task VerifyNotImplementedOperations()
        {
            var thingPatcher = Strict<IThingPatcher>();
            var containmentChainValidator = Strict<IContainmentChainValidator>();

            (OperationsBase Operations, Type Interface, string[] Members)[] classes =
            [
                (new InvitationsOperations(), typeof(IInvitationsOperations), Members(typeof(IInvitationsOperations))),
                (new SessionOperations(), typeof(ISessionOperations), Members(typeof(ISessionOperations))),
                (new OrganizationsOperations(Strict<IOrganizationService>(), Strict<IOrganizationMemberService>(), Strict<IOrganizationPolicyService>(), thingPatcher,
                        containmentChainValidator), typeof(IOrganizationsOperations),
                    [nameof(IOrganizationsOperations.GetOrganizationInvitationsAsync), nameof(IOrganizationsOperations.CreateOrganizationInvitationAsync)]),
                (new ProjectsOperations(Strict<IFunctionalProjectService>(), Strict<IProjectMemberService>(), Strict<IOwnershipService>(),
                        Strict<IBranchProtectionRuleService>(), thingPatcher, containmentChainValidator), typeof(IProjectsOperations),
                    [
                        nameof(IProjectsOperations.ReplaceBranchProtectionRulesAsync), nameof(IProjectsOperations.GetProjectInvitationsAsync),
                        nameof(IProjectsOperations.CreateProjectInvitationAsync)
                    ]),
                (new UsersOperations(Strict<IUserService>(), thingPatcher), typeof(IUsersOperations),
                    [nameof(IUsersOperations.CreateUserAsync), nameof(IUsersOperations.DeleteUserAsync), nameof(IUsersOperations.GetUserProjectsAsync)])
            ];

            var invoked = 0;

            foreach (var (operations, operationsInterface, members) in classes)
            {
                Assert.That(operations, Is.InstanceOf(operationsInterface));

                foreach (var method in operationsInterface.GetMethods().Where(method => members.Contains(method.Name)))
                {
                    var arguments = method.GetParameters().Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
                        .ToArray();

                    var task = (Task)method.Invoke(operations, arguments);

                    await task;

                    var result = (IErrorOr)task.GetType().GetProperty(nameof(Task<int>.Result)).GetValue(task);

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(result.IsError, Is.True, method.Name);
                        Assert.That(result.Errors, Is.EqualTo([OperationErrors.NotImplemented()]), method.Name);
                        Assert.That(result.Errors[0].Type, Is.EqualTo(ErrorType.Unexpected), method.Name);
                        Assert.That(result.Errors[0].Code, Is.EqualTo(OperationErrors.NotImplementedCode), method.Name);
                    }

                    invoked++;
                }
            }

            Assert.That(invoked, Is.EqualTo(4 + 1 + 2 + 3 + 3));
        }

        private static string[] Members(Type operationsInterface)
        {
            return [.. operationsInterface.GetMethods().Select(method => method.Name)];
        }

        private static T Strict<T>() where T : class
        {
            return new Mock<T>(MockBehavior.Strict).Object;
        }
    }
}
