// ------------------------------------------------------------------------------------------------
//  <copyright file="DaoBaseTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Persistence.Integration
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Persistence;
    using Mycelium.SDK;
    using Mycelium.SDK.DTO;

    using Npgsql;

    using NUnit.Framework;

    [TestFixture]
    [Category("Integration")]
    public class DaoBaseTestFixture
    {
        private static readonly string[] OwnershipReferences = ["createdBy", "updatedBy", "owningProject"];

        private static readonly string[] ProjectMemberReferences = ["createdBy", "updatedBy", "activeOwnership", "owningProject", "owns", "user"];

        private static readonly string[] ProjectInvitationReferences = ["createdBy", "updatedBy", "invitee", "ownerships", "owningProject"];

        private static readonly string[] OrganizationInvitationReferences = ["createdBy", "updatedBy", "invitee", "owningOrganization"];

        private static readonly string[] FunctionalProjectReferences =
            ["createdBy", "updatedBy", "branchRules", "defines", "involves", "owningOrganization", "policy", "reviews"];

        private ServiceProvider serviceProvider;

        private AsyncServiceScope scope;

        private IDatabaseHandler databaseHandler;

        [SetUp]
        public void SetUp()
        {
            this.serviceProvider = PostgreSqlTestHost.CreateServiceProvider();
            this.scope = this.serviceProvider.CreateAsyncScope();
            this.databaseHandler = this.scope.ServiceProvider.GetRequiredService<IDatabaseHandler>();
        }

        [TearDown]
        public async Task TearDown()
        {
            await this.scope.DisposeAsync();
            await this.serviceProvider.DisposeAsync();
        }

        [Test]
        public async Task VerifyCreateReadUpdateAndDeleteAsync()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownership = BuildOwnership(seed.Project.Id, seed.User.Id);
            var ownershipDao = this.GetDao<IOwnership>();

            var created = await this.WriteAsync(transaction => ownershipDao.CreateAsync(transaction, ownership, CancellationToken.None));

            Assert.That(created.Value, Is.SameAs(ownership));

            await AssertStoredDocumentAsync(ownership, OwnershipReferences);

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None))
            {
                var stored = await ownershipDao.ReadByIdAsync(transactionScope.Transaction, ownership.Id, CancellationToken.None);
                var all = await ownershipDao.ReadAllAsync(transactionScope.Transaction, CancellationToken.None);
                var missing = await ownershipDao.ReadByIdAsync(transactionScope.Transaction, Guid.NewGuid(), CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(stored.Name, Is.EqualTo(ownership.Name));
                    Assert.That(stored.OwningProject, Is.EqualTo(seed.Project.Id));
                    Assert.That(all.Select(thing => thing.Id), Does.Contain(ownership.Id));
                    Assert.That(missing, Is.Null);
                }
            }

            ownership.Name = "renamed";

            await this.WriteAsync(transaction => ownershipDao.UpdateAsync(transaction, ownership, CancellationToken.None));
            await AssertStoredDocumentAsync(ownership, OwnershipReferences);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ReadAsync<IOwnership>(ownership.Id)).Name, Is.EqualTo("renamed"));
                Assert.That(await ReadColumnAsync<Guid>("SELECT owning_project FROM fabric.ownership WHERE id = @id", ownership.Id), Is.EqualTo(seed.Project.Id));
            }

            var deleted = await this.WriteAsync(transaction => ownershipDao.DeleteAsync(transaction, ownership.Id, CancellationToken.None));
            var deletedAgain = await this.WriteAsync(transaction => ownershipDao.DeleteAsync(transaction, ownership.Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deleted.Value, Is.True);
                Assert.That(deletedAgain.Value, Is.False);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(ownership.Id), Is.Zero);
            }
        }

        [Test]
        public async Task CreateAsync_WithMessages_WritesEveryInheritanceRowAndListsTheParts()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);

            var review = new Review
            {
                Id = Guid.NewGuid(),
                CreatedBy = seed.User.Id,
                UpdatedBy = seed.User.Id,
                Title = "the review",
                Description = "the review",
                OwningProject = seed.Project.Id,
                Reviewers = [seed.User.Id]
            };

            var comment = new Comment
            {
                Id = Guid.NewGuid(),
                CreatedBy = seed.User.Id,
                UpdatedBy = seed.User.Id,
                Content = "the comment",
                OwningReview = review.Id
            };

            var replies = Enumerable.Range(0, 2).Select(_ => new Reply
            {
                Id = Guid.NewGuid(),
                CreatedBy = seed.User.Id,
                UpdatedBy = seed.User.Id,
                Content = "the reply",
                OwningComment = comment.Id,
                Quotes = comment.Id
            }).ToList();

            await this.WriteAsync(async transaction =>
            {
                await PostgreSqlTestHost.StoreAsync<IReview>(this.scope.ServiceProvider, transaction, review);
                await PostgreSqlTestHost.StoreAsync<IComment>(this.scope.ServiceProvider, transaction, comment);

                foreach (var reply in replies)
                {
                    await PostgreSqlTestHost.StoreAsync<IReply>(this.scope.ServiceProvider, transaction, reply);
                }

                return true;
            });

            const string CommentRowsSql = """
                SELECT EXISTS (SELECT 1 FROM fabric.thing WHERE id = @id)
                    AND EXISTS (SELECT 1 FROM fabric.auditable_thing WHERE id = @id)
                    AND EXISTS (SELECT 1 FROM fabric.message WHERE id = @id)
                    AND EXISTS (SELECT 1 FROM fabric.comment WHERE id = @id)
                """;

            const string ReplyRowsSql = """
                SELECT EXISTS (SELECT 1 FROM fabric.thing WHERE id = @id)
                    AND EXISTS (SELECT 1 FROM fabric.auditable_thing WHERE id = @id)
                    AND EXISTS (SELECT 1 FROM fabric.message WHERE id = @id)
                    AND EXISTS (SELECT 1 FROM fabric.reply WHERE id = @id)
                """;

            var storedReview = await this.ReadAsync<IReview>(review.Id);
            var storedComment = await this.ReadAsync<IComment>(comment.Id);
            var storedReply = await this.ReadAsync<IReply>(replies[0].Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await ReadColumnAsync<bool>(CommentRowsSql, comment.Id), Is.True);
                Assert.That(await ReadColumnAsync<bool>(ReplyRowsSql, replies[0].Id), Is.True);
                Assert.That(storedReview.Comments, Is.EqualTo(new[] { comment.Id }));
                Assert.That(storedReview.Reviewers, Is.EqualTo(new[] { seed.User.Id }));
                Assert.That(storedComment.OwningReview, Is.EqualTo(review.Id));
                Assert.That(storedComment.Quotes, Is.Null);
                Assert.That(storedComment.Replies, Is.EquivalentTo(replies.Select(reply => reply.Id)));
                Assert.That(storedReply.OwningComment, Is.EqualTo(comment.Id));
                Assert.That(storedReply.Quotes, Is.EqualTo(comment.Id));
            }
        }

        [Test]
        public async Task CreateAsync_WithProjectMember_StoresScalarReferencesLinkRowsAndAnAbsentOptionalReference()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownerships = new[] { BuildOwnership(seed.Project.Id, seed.User.Id), BuildOwnership(seed.Project.Id, seed.User.Id) };
            var member = BuildProjectMember(seed.Project.Id, seed.User.Id, [.. ownerships.Select(ownership => ownership.Id)]);

            await this.StoreOwnershipsAsync(ownerships);
            await this.WriteAsync(transaction => this.GetDao<IProjectMember>().CreateAsync(transaction, member, CancellationToken.None));
            await AssertStoredDocumentAsync(member, ProjectMemberReferences);

            var stored = await this.ReadAsync<IProjectMember>(member.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await ReadColumnAsync<Guid>("SELECT owning_project FROM fabric.project_member WHERE id = @id", member.Id), Is.EqualTo(seed.Project.Id));
                Assert.That(await ReadColumnAsync<Guid>("SELECT model_user FROM fabric.project_member WHERE id = @id", member.Id), Is.EqualTo(seed.User.Id));
                Assert.That(await ReadColumnAsync<bool>("SELECT active_ownership IS NULL FROM fabric.project_member WHERE id = @id", member.Id), Is.True);

                Assert.That(await ReadColumnAsync<Guid[]>("SELECT array_agg(target_id) FROM fabric.project_member_owns WHERE source_id = @id", member.Id),
                    Is.EquivalentTo(member.Owns));

                Assert.That(stored.OwningProject, Is.EqualTo(seed.Project.Id));
                Assert.That(stored.User, Is.EqualTo(seed.User.Id));
                Assert.That(stored.ActiveOwnership, Is.Null);
                Assert.That(stored.Owns, Is.EquivalentTo(member.Owns));
            }
        }

        [Test]
        public async Task ApplyOppositeCollectionsAsync_WithListsTheDataStoreDoesNotHold_ReturnsTheStoredLists()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownership = BuildOwnership(seed.Project.Id, seed.User.Id);
            var (project, policy) = PostgreSqlTestHost.BuildProject(seed.Organization.Id, seed.User.Id);
            var projectDao = this.GetDao<IFunctionalProject>();

            await this.StoreOwnershipsAsync(ownership);

            // The collection stored through the opposite owner reference is read back from the column of the ownership.
            var storedProject = await this.ReadAsync<IFunctionalProject>(seed.Project.Id);

            Assert.That(storedProject.Defines, Is.EqualTo(new[] { ownership.Id }));

            project.Defines = [Guid.NewGuid()];

            await this.WriteAsync(async transaction =>
            {
                await transaction.DeferConstraintsAsync(CancellationToken.None);
                await projectDao.CreateAsync(transaction, project, CancellationToken.None);
                await PostgreSqlTestHost.StoreAsync<IFunctionalProjectPolicy>(this.scope.ServiceProvider, transaction, policy);
                await projectDao.ApplyOppositeCollectionsAsync(transaction, [project], CancellationToken.None);

                return true;
            });

            await AssertStoredDocumentAsync(project, FunctionalProjectReferences);

            storedProject.Defines = [Guid.NewGuid(), Guid.NewGuid()];
            storedProject.Involves = [Guid.NewGuid()];

            await this.WriteAsync(async transaction =>
            {
                await projectDao.UpdateAsync(transaction, storedProject, CancellationToken.None);
                await projectDao.ApplyOppositeCollectionsAsync(transaction, [storedProject], CancellationToken.None);

                return true;
            });

            await AssertStoredDocumentAsync(storedProject, FunctionalProjectReferences);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(project.Defines, Is.Empty);
                Assert.That(storedProject.Defines, Is.EqualTo(new[] { ownership.Id }));
                Assert.That(storedProject.Involves, Is.Empty);
            }
        }

        [Test]
        public async Task UpdateAsync_WithoutRelationChange_LeavesTheRelationalRowsUntouched()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownership = BuildOwnership(seed.Project.Id, seed.User.Id);
            var member = BuildProjectMember(seed.Project.Id, seed.User.Id, [ownership.Id]);

            await this.StoreOwnershipsAsync(ownership);
            await this.WriteAsync(transaction => this.GetDao<IProjectMember>().CreateAsync(transaction, member, CancellationToken.None));

            var rowVersionsBefore = await ReadRowVersionsAsync(member.Id, ownership.Id);

            member.Role = ProjectMemberRole.Viewer;

            await this.WriteAsync(transaction => this.GetDao<IProjectMember>().UpdateAsync(transaction, member, CancellationToken.None));
            await AssertStoredDocumentAsync(member, ProjectMemberReferences);

            var rowVersionsAfter = await ReadRowVersionsAsync(member.Id, ownership.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rowVersionsAfter.Thing, Is.Not.EqualTo(rowVersionsBefore.Thing));
                Assert.That(rowVersionsAfter.AuditableThing, Is.EqualTo(rowVersionsBefore.AuditableThing));
                Assert.That(rowVersionsAfter.ProjectMember, Is.EqualTo(rowVersionsBefore.ProjectMember));
                Assert.That(rowVersionsAfter.Link, Is.EqualTo(rowVersionsBefore.Link));
                Assert.That((await this.ReadAsync<IProjectMember>(member.Id)).Role, Is.EqualTo(ProjectMemberRole.Viewer));
            }
        }

        [Test]
        public async Task UpdateAsync_WithAddedAndRemovedLinks_TouchesOnlyThoseLinkRows()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownerships = Enumerable.Range(0, 3).Select(_ => BuildOwnership(seed.Project.Id, seed.User.Id)).ToArray();
            var member = BuildProjectMember(seed.Project.Id, seed.User.Id, [ownerships[0].Id, ownerships[1].Id]);

            await this.StoreOwnershipsAsync(ownerships);
            await this.WriteAsync(transaction => this.GetDao<IProjectMember>().CreateAsync(transaction, member, CancellationToken.None));

            var keptLinkBefore = await ReadRowVersionsAsync(member.Id, ownerships[1].Id);

            member.Owns = [ownerships[1].Id, ownerships[2].Id];

            await this.WriteAsync(transaction => this.GetDao<IProjectMember>().UpdateAsync(transaction, member, CancellationToken.None));
            await AssertStoredDocumentAsync(member, ProjectMemberReferences);

            var keptLinkAfter = await ReadRowVersionsAsync(member.Id, ownerships[1].Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(await ReadColumnAsync<Guid[]>("SELECT array_agg(target_id) FROM fabric.project_member_owns WHERE source_id = @id", member.Id),
                    Is.EquivalentTo(member.Owns));

                Assert.That(keptLinkAfter.Link, Is.EqualTo(keptLinkBefore.Link));
                Assert.That(keptLinkAfter.ProjectMember, Is.EqualTo(keptLinkBefore.ProjectMember));
                Assert.That((await this.ReadAsync<IProjectMember>(member.Id)).Owns, Is.EquivalentTo(member.Owns));
            }
        }

        [Test]
        public async Task DeleteAsync_WithCompositionParts_DeletesThePartAndThenTheOwnerWithItsRemainingParts()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownerships = new[] { BuildOwnership(seed.Project.Id, seed.User.Id), BuildOwnership(seed.Project.Id, seed.User.Id) };

            await this.StoreOwnershipsAsync(ownerships);

            var deletedPart = await this.WriteAsync(transaction => this.GetDao<IOwnership>().DeleteAsync(transaction, ownerships[0].Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deletedPart.Value, Is.True);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(ownerships[0].Id), Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(ownerships[1].Id), Is.EqualTo(1));
                Assert.That((await this.ReadAsync<IFunctionalProject>(seed.Project.Id)).Defines, Is.EqualTo(new[] { ownerships[1].Id }));
            }

            var deletedOwner = await this.WriteAsync(transaction => this.GetDao<IFunctionalProject>().DeleteAsync(transaction, seed.Project.Id, CancellationToken.None));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(deletedOwner.Value, Is.True);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(seed.Project.Id), Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(ownerships[1].Id), Is.Zero);
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(seed.Project.Policy), Is.Zero);
            }
        }

        [Test]
        public async Task ReadByIdAsync_AfterDeletingAReferencedObject_NoLongerReturnsItsIdentifier()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownerships = new[] { BuildOwnership(seed.Project.Id, seed.User.Id), BuildOwnership(seed.Project.Id, seed.User.Id) };
            var member = BuildProjectMember(seed.Project.Id, seed.User.Id, [.. ownerships.Select(ownership => ownership.Id)]);

            await this.StoreOwnershipsAsync(ownerships);
            await this.WriteAsync(transaction => this.GetDao<IProjectMember>().CreateAsync(transaction, member, CancellationToken.None));
            await this.WriteAsync(transaction => this.GetDao<IOwnership>().DeleteAsync(transaction, ownerships[0].Id, CancellationToken.None));

            Assert.That((await this.ReadAsync<IProjectMember>(member.Id)).Owns, Is.EqualTo(new[] { ownerships[1].Id }));
        }

        [Test]
        public async Task ReadByIdsAsync_WithIdentifiersOfAnotherClassAndWithoutObject_ReturnsTheObjectsOfTheClass()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownerships = new[] { BuildOwnership(seed.Project.Id, seed.User.Id), BuildOwnership(seed.Project.Id, seed.User.Id) };

            await this.StoreOwnershipsAsync(ownerships);

            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None);

            var stored = await this.GetDao<IOwnership>().ReadByIdsAsync(transactionScope.Transaction, [ownerships[0].Id, seed.Project.Id, Guid.NewGuid(), ownerships[1].Id],
                CancellationToken.None);

            Assert.That(stored.Select(ownership => ownership.Id), Is.EquivalentTo(ownerships.Select(ownership => ownership.Id)));
        }

        [Test]
        public async Task CreateAsync_WithInvitations_StoresAndReadsTheirReferences()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var ownerships = new[] { BuildOwnership(seed.Project.Id, seed.User.Id), BuildOwnership(seed.Project.Id, seed.User.Id) };
            var organizationInvitation = BuildOrganizationInvitation(seed.Organization.Id, seed.User.Id);
            var projectInvitation = BuildProjectInvitation(seed.Project.Id, seed.User.Id, [.. ownerships.Select(ownership => ownership.Id)]);

            organizationInvitation.Invitee = seed.User.Id;

            await this.StoreOwnershipsAsync(ownerships);

            await this.WriteAsync(async transaction =>
            {
                await PostgreSqlTestHost.StoreAsync<IOrganizationInvitation>(this.scope.ServiceProvider, transaction, organizationInvitation);
                await PostgreSqlTestHost.StoreAsync<IProjectInvitation>(this.scope.ServiceProvider, transaction, projectInvitation);

                return true;
            });

            await AssertStoredDocumentAsync(organizationInvitation, OrganizationInvitationReferences);
            await AssertStoredDocumentAsync(projectInvitation, ProjectInvitationReferences);

            var storedOrganizationInvitation = await this.ReadAsync<IOrganizationInvitation>(organizationInvitation.Id);
            var storedProjectInvitation = await this.ReadAsync<IProjectInvitation>(projectInvitation.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(storedOrganizationInvitation.OwningOrganization, Is.EqualTo(seed.Organization.Id));
                Assert.That(storedOrganizationInvitation.Invitee, Is.EqualTo(seed.User.Id));
                Assert.That(storedOrganizationInvitation.InviteeEmail, Is.EqualTo(organizationInvitation.InviteeEmail));
                Assert.That(storedProjectInvitation.OwningProject, Is.EqualTo(seed.Project.Id));
                Assert.That(storedProjectInvitation.Invitee, Is.Null);
                Assert.That(storedProjectInvitation.Ownerships, Is.EquivalentTo(projectInvitation.Ownerships));
            }
        }

        [Test]
        public async Task UpdateAsync_WithOwnedObjects_RoundTripsTheirOwnerReferences()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var projectMember = BuildProjectMember(seed.Project.Id, seed.User.Id, []);
            var organizationInvitation = BuildOrganizationInvitation(seed.Organization.Id, seed.User.Id);
            var projectInvitation = BuildProjectInvitation(seed.Project.Id, seed.User.Id, []);

            var organizationMember = new OrganizationMember
            {
                Id = Guid.NewGuid(),
                CreatedBy = seed.User.Id,
                UpdatedBy = seed.User.Id,
                OwningOrganization = seed.Organization.Id,
                User = seed.User.Id
            };

            await this.WriteAsync(async transaction =>
            {
                await PostgreSqlTestHost.StoreAsync<IProjectMember>(this.scope.ServiceProvider, transaction, projectMember);
                await PostgreSqlTestHost.StoreAsync<IOrganizationMember>(this.scope.ServiceProvider, transaction, organizationMember);
                await PostgreSqlTestHost.StoreAsync<IOrganizationInvitation>(this.scope.ServiceProvider, transaction, organizationInvitation);
                await PostgreSqlTestHost.StoreAsync<IProjectInvitation>(this.scope.ServiceProvider, transaction, projectInvitation);

                return true;
            });

            var storedProject = await this.ReadAsync<IFunctionalProject>(seed.Project.Id);
            var storedProjectMember = await this.ReadAsync<IProjectMember>(projectMember.Id);
            var storedOrganizationMember = await this.ReadAsync<IOrganizationMember>(organizationMember.Id);
            var storedOrganizationInvitation = await this.ReadAsync<IOrganizationInvitation>(organizationInvitation.Id);
            var storedProjectInvitation = await this.ReadAsync<IProjectInvitation>(projectInvitation.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(storedProject.OwningOrganization, Is.EqualTo(seed.Organization.Id));
                Assert.That(storedProjectMember.OwningProject, Is.EqualTo(seed.Project.Id));
                Assert.That(storedOrganizationMember.OwningOrganization, Is.EqualTo(seed.Organization.Id));
                Assert.That(storedOrganizationInvitation.OwningOrganization, Is.EqualTo(seed.Organization.Id));
                Assert.That(storedProjectInvitation.OwningProject, Is.EqualTo(seed.Project.Id));
            }

            storedProject.Description = "updated";
            storedProjectMember.Role = ProjectMemberRole.Viewer;
            storedOrganizationMember.Role = OrganizationMembershipRole.Member;
            storedOrganizationInvitation.InviteeEmail = "updated@example.test";
            storedProjectInvitation.InviteeEmail = "updated@example.test";

            await this.WriteAsync(async transaction =>
            {
                Assert.That((await this.GetDao<IFunctionalProject>().UpdateAsync(transaction, storedProject, CancellationToken.None)).IsError, Is.False);
                Assert.That((await this.GetDao<IProjectMember>().UpdateAsync(transaction, storedProjectMember, CancellationToken.None)).IsError, Is.False);
                Assert.That((await this.GetDao<IOrganizationMember>().UpdateAsync(transaction, storedOrganizationMember, CancellationToken.None)).IsError, Is.False);

                Assert.That((await this.GetDao<IOrganizationInvitation>().UpdateAsync(transaction, storedOrganizationInvitation, CancellationToken.None)).IsError,
                    Is.False);

                Assert.That((await this.GetDao<IProjectInvitation>().UpdateAsync(transaction, storedProjectInvitation, CancellationToken.None)).IsError, Is.False);

                return true;
            });

            var updatedProject = await this.ReadAsync<IFunctionalProject>(seed.Project.Id);
            var updatedProjectMember = await this.ReadAsync<IProjectMember>(projectMember.Id);
            var updatedOrganizationMember = await this.ReadAsync<IOrganizationMember>(organizationMember.Id);
            var updatedOrganizationInvitation = await this.ReadAsync<IOrganizationInvitation>(organizationInvitation.Id);
            var updatedProjectInvitation = await this.ReadAsync<IProjectInvitation>(projectInvitation.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updatedProject.OwningOrganization, Is.EqualTo(seed.Organization.Id));
                Assert.That(updatedProject.Description, Is.EqualTo("updated"));
                Assert.That(updatedProjectMember.OwningProject, Is.EqualTo(seed.Project.Id));
                Assert.That(updatedProjectMember.Role, Is.EqualTo(ProjectMemberRole.Viewer));
                Assert.That(updatedOrganizationMember.OwningOrganization, Is.EqualTo(seed.Organization.Id));
                Assert.That(updatedOrganizationMember.Role, Is.EqualTo(OrganizationMembershipRole.Member));
                Assert.That(updatedOrganizationInvitation.OwningOrganization, Is.EqualTo(seed.Organization.Id));
                Assert.That(updatedOrganizationInvitation.InviteeEmail, Is.EqualTo("updated@example.test"));
                Assert.That(updatedProjectInvitation.OwningProject, Is.EqualTo(seed.Project.Id));
                Assert.That(updatedProjectInvitation.InviteeEmail, Is.EqualTo("updated@example.test"));
            }
        }

        [Test]
        public async Task CreateAsync_WithManagedValues_ReturnsTheStoredTimesAndStoresTheCarriedUsers()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var updater = PostgreSqlTestHost.BuildUser(seed.User.Id);
            var ownership = BuildOwnership(seed.Project.Id, seed.User.Id);
            var transactionTime = DateTime.MinValue;

            ownership.UpdatedBy = updater.Id;
            ownership.CreatedOn = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            ownership.UpdatedOn = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Local);

            var created = await this.WriteAsync(async transaction =>
            {
                await PostgreSqlTestHost.StoreAsync<IUser>(this.scope.ServiceProvider, transaction, updater);
                transactionTime = await ReadTransactionTimeAsync(transaction);

                return await this.GetDao<IOwnership>().CreateAsync(transaction, ownership, CancellationToken.None);
            });

            var stored = await this.ReadAsync<IOwnership>(ownership.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(created.Value, Is.SameAs(ownership));
                Assert.That(ownership.CreatedOn, Is.EqualTo(transactionTime));
                Assert.That(ownership.UpdatedOn, Is.EqualTo(transactionTime));
                Assert.That(ownership.CreatedOn.Kind, Is.EqualTo(DateTimeKind.Utc));
                Assert.That(ownership.UpdatedOn.Kind, Is.EqualTo(DateTimeKind.Utc));
                Assert.That(stored.CreatedOn, Is.EqualTo(ownership.CreatedOn));
                Assert.That(stored.UpdatedOn, Is.EqualTo(ownership.UpdatedOn));
                Assert.That(stored.CreatedBy, Is.EqualTo(seed.User.Id));
                Assert.That(stored.UpdatedBy, Is.EqualTo(updater.Id));
            }
        }

        [Test]
        public async Task UpdateAsync_WithManagedValues_ReturnsTheStoredTimesAndKeepsTheCreator()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var updater = PostgreSqlTestHost.BuildUser(seed.User.Id);
            var ownership = BuildOwnership(seed.Project.Id, seed.User.Id);
            var member = BuildProjectMember(seed.Project.Id, seed.User.Id, []);
            var projectMemberDao = this.GetDao<IProjectMember>();

            await this.StoreOwnershipsAsync(ownership);

            await this.WriteAsync(async transaction =>
            {
                await PostgreSqlTestHost.StoreAsync<IUser>(this.scope.ServiceProvider, transaction, updater);
                await PostgreSqlTestHost.StoreAsync<IProjectMember>(this.scope.ServiceProvider, transaction, member);

                return true;
            });

            var createdOn = member.CreatedOn;
            var firstUpdateTime = DateTime.MinValue;

            // The update stores the updater the DTO carries, keeps the stored creator whatever the DTO carries, and assigns the times itself.
            member.Role = ProjectMemberRole.Viewer;
            member.CreatedBy = updater.Id;
            member.UpdatedBy = updater.Id;
            member.CreatedOn = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            member.UpdatedOn = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            var updated = await this.WriteAsync(async transaction =>
            {
                firstUpdateTime = await ReadTransactionTimeAsync(transaction);

                return await projectMemberDao.UpdateAsync(transaction, member, CancellationToken.None);
            });

            var storedAfterFirstUpdate = await this.ReadAsync<IProjectMember>(member.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.Value, Is.SameAs(member));
                Assert.That(member.CreatedOn, Is.EqualTo(createdOn));
                Assert.That(member.UpdatedOn, Is.EqualTo(firstUpdateTime));
                Assert.That(member.UpdatedOn, Is.GreaterThan(createdOn));
                Assert.That(member.CreatedOn.Kind, Is.EqualTo(DateTimeKind.Utc));
                Assert.That(member.UpdatedOn.Kind, Is.EqualTo(DateTimeKind.Utc));
                Assert.That(member.CreatedBy, Is.EqualTo(seed.User.Id));
                Assert.That(storedAfterFirstUpdate.CreatedOn, Is.EqualTo(member.CreatedOn));
                Assert.That(storedAfterFirstUpdate.UpdatedOn, Is.EqualTo(member.UpdatedOn));
                Assert.That(storedAfterFirstUpdate.CreatedBy, Is.EqualTo(seed.User.Id));
                Assert.That(storedAfterFirstUpdate.UpdatedBy, Is.EqualTo(updater.Id));
            }

            // An update that changes only a reference and a link row still assigns a new update time; its relation statements bind the creator
            // parameter without referencing it, which Npgsql accepts.
            member.ActiveOwnership = ownership.Id;
            member.Owns = [ownership.Id];

            var secondUpdateTime = DateTime.MinValue;

            await this.WriteAsync(async transaction =>
            {
                secondUpdateTime = await ReadTransactionTimeAsync(transaction);

                return await projectMemberDao.UpdateAsync(transaction, member, CancellationToken.None);
            });

            var storedAfterSecondUpdate = await this.ReadAsync<IProjectMember>(member.Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(member.UpdatedOn, Is.EqualTo(secondUpdateTime));
                Assert.That(member.UpdatedOn, Is.GreaterThan(firstUpdateTime));
                Assert.That(member.CreatedOn, Is.EqualTo(createdOn));
                Assert.That(storedAfterSecondUpdate.UpdatedOn, Is.EqualTo(member.UpdatedOn));
                Assert.That(storedAfterSecondUpdate.ActiveOwnership, Is.EqualTo(ownership.Id));
                Assert.That(storedAfterSecondUpdate.Owns, Is.EqualTo(new[] { ownership.Id }));
            }

            var unknown = BuildProjectMember(seed.Project.Id, seed.User.Id, []);

            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None);

            var notFound = await projectMemberDao.UpdateAsync(transactionScope.Transaction, unknown, CancellationToken.None);

            Assert.That(notFound.FirstError.Code, Is.EqualTo(DataStoreErrors.NotFoundCode));
        }

        [Test]
        public async Task CreateAsync_WithFailingStatementAfterTheRootInsert_ReturnsTheFailure()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);

            // The link row naming an ownership the data store does not hold is the last statement of the batch.
            var member = BuildProjectMember(seed.Project.Id, seed.User.Id, [Guid.NewGuid()]);

            await using (var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None))
            {
                var result = await this.GetDao<IProjectMember>().CreateAsync(transactionScope.Transaction, member, CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(result.IsError, Is.True);
                    Assert.That(result.FirstError.Code, Is.EqualTo(DataStoreErrors.ReferenceViolatedCode));
                }

                await transactionScope.RollbackAsync(CancellationToken.None);
            }

            Assert.That(await PostgreSqlTestHost.CountThingsAsync(member.Id), Is.Zero);
        }

        [Test]
        public async Task DeleteAsync_WithReplacedPolicy_CommitsTheReplacement()
        {
            var seed = await PostgreSqlTestHost.SeedProjectAsync(this.serviceProvider);
            var oldPolicyId = seed.Project.Policy;

            var newPolicy = new FunctionalProjectPolicy
            {
                Id = Guid.NewGuid(),
                CreatedBy = seed.User.Id,
                UpdatedBy = seed.User.Id,
                OwningProject = seed.Project.Id,
                AllowVersionBranching = true
            };

            await this.WriteAsync(async transaction =>
            {
                await transaction.DeferConstraintsAsync(CancellationToken.None);
                await PostgreSqlTestHost.StoreAsync<IFunctionalProjectPolicy>(this.scope.ServiceProvider, transaction, newPolicy);

                var project = await this.GetDao<IFunctionalProject>().ReadByIdAsync(transaction, seed.Project.Id, CancellationToken.None);

                project.Policy = newPolicy.Id;

                Assert.That((await this.GetDao<IFunctionalProject>().UpdateAsync(transaction, project, CancellationToken.None)).IsError, Is.False);

                return await this.GetDao<IFunctionalProjectPolicy>().DeleteAsync(transaction, oldPolicyId, CancellationToken.None);
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That((await this.ReadAsync<IFunctionalProject>(seed.Project.Id)).Policy, Is.EqualTo(newPolicy.Id));
                Assert.That(await ReadColumnAsync<Guid>("SELECT policy FROM fabric.functional_project WHERE id = @id", seed.Project.Id), Is.EqualTo(newPolicy.Id));
                Assert.That(await PostgreSqlTestHost.CountThingsAsync(oldPolicyId), Is.Zero);
            }
        }

        private static Ownership BuildOwnership(Guid projectId, Guid userId)
        {
            return new Ownership
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                Name = $"ownership-{Guid.NewGuid()}",
                ShortName = "own",
                Description = "the ownership",
                OwningProject = projectId
            };
        }

        private static ProjectMember BuildProjectMember(Guid projectId, Guid userId, Guid[] owns)
        {
            return new ProjectMember
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                OwningProject = projectId,
                User = userId,
                Owns = [.. owns]
            };
        }

        private static OrganizationInvitation BuildOrganizationInvitation(Guid organizationId, Guid userId)
        {
            return new OrganizationInvitation
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                InviteeEmail = "invitee@example.test",
                ExpiresOn = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                OwningOrganization = organizationId
            };
        }

        private static ProjectInvitation BuildProjectInvitation(Guid projectId, Guid userId, Guid[] ownerships)
        {
            return new ProjectInvitation
            {
                Id = Guid.NewGuid(),
                CreatedBy = userId,
                UpdatedBy = userId,
                InviteeEmail = "invitee@example.test",
                ExpiresOn = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                OwningProject = projectId,
                Ownerships = [.. ownerships]
            };
        }

        private static async Task<T> ReadColumnAsync<T>(string sql, Guid id)
        {
            return await PostgreSqlTestHost.ReadValueAsync<T>(sql, new NpgsqlParameter("id", id));
        }

        private static async Task AssertStoredDocumentAsync(IThing thing, string[] referenceMembers)
        {
            const string DocumentAgreesSql = """
                SELECT thing.class_kind = @class_kind
                    AND thing.data ->> '@type' = thing.class_kind
                    AND (thing.data ->> '@id')::uuid = thing.id
                    AND NOT (thing.data ?| @reference_members)
                FROM fabric.thing
                WHERE thing.id = @id
                """;

            var agrees = await PostgreSqlTestHost.ReadValueAsync<bool>(DocumentAgreesSql, new NpgsqlParameter("id", thing.Id),
                new NpgsqlParameter("class_kind", thing.GetType().Name), new NpgsqlParameter<string[]>("reference_members", referenceMembers));

            Assert.That(agrees, Is.True, () => $"The stored row and document of {thing.GetType().Name} {thing.Id} disagree or the document holds a reference");
        }

        private static async Task<(string Thing, string AuditableThing, string ProjectMember, string Link)> ReadRowVersionsAsync(Guid memberId, Guid ownershipId)
        {
            const string RowVersionsSql = """
                SELECT
                    (SELECT xmin::text FROM fabric.thing WHERE id = @id),
                    (SELECT xmin::text FROM fabric.auditable_thing WHERE id = @id),
                    (SELECT xmin::text FROM fabric.project_member WHERE id = @id),
                    (SELECT xmin::text FROM fabric.project_member_owns WHERE source_id = @id AND target_id = @target_id)
                """;

            await using var command = PostgreSqlTestHost.DataSource.CreateCommand(RowVersionsSql);

            command.Parameters.Add(new NpgsqlParameter("id", memberId));
            command.Parameters.Add(new NpgsqlParameter("target_id", ownershipId));

            await using var reader = await command.ExecuteReaderAsync();

            await reader.ReadAsync();

            return (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3));
        }

        private static async Task<DateTime> ReadTransactionTimeAsync(IDataStoreTransaction transaction)
        {
            var npgsqlTransaction = NpgsqlDataStoreTransaction.Recover(transaction);

            await using var command = new NpgsqlCommand("SELECT transaction_timestamp()", npgsqlTransaction.Connection, npgsqlTransaction);

            return (DateTime)await command.ExecuteScalarAsync();
        }

        private IDao<TDto> GetDao<TDto>() where TDto : class, IThing
        {
            return this.scope.ServiceProvider.GetRequiredService<IDao<TDto>>();
        }

        private async Task<TDto> ReadAsync<TDto>(Guid id) where TDto : class, IThing
        {
            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadOnly, CancellationToken.None);

            return await this.GetDao<TDto>().ReadByIdAsync(transactionScope.Transaction, id, CancellationToken.None);
        }

        private async Task<T> WriteAsync<T>(Func<IDataStoreTransaction, Task<T>> write)
        {
            await using var transactionScope = await this.databaseHandler.BeginTransactionAsync(TransactionMode.ReadWrite, CancellationToken.None);

            var result = await write(transactionScope.Transaction);
            var commit = await transactionScope.CommitAsync(CancellationToken.None);

            Assert.That(commit.IsError, Is.False, () => $"The data store refused the commit: {commit.FirstError.Description}");

            return result;
        }

        private async Task StoreOwnershipsAsync(params Ownership[] ownerships)
        {
            await this.WriteAsync(async transaction =>
            {
                foreach (var ownership in ownerships)
                {
                    await PostgreSqlTestHost.StoreAsync<IOwnership>(this.scope.ServiceProvider, transaction, ownership);
                }

                return true;
            });
        }
    }
}
