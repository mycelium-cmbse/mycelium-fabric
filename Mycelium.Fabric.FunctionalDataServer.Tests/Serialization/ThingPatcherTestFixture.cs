// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingPatcherTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Serialization
{
    using System;
    using System.Text.Json.Nodes;

    using ErrorOr;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class ThingPatcherTestFixture
    {
        private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid PolicyId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-444444444444");

        private ThingPatcher patcher;

        private Organization stored;

        [SetUp]
        public void SetUp()
        {
            this.patcher = new ThingPatcher(new Serializer(), new DeSerializer());

            this.stored = new Organization
            {
                Id = OrganizationId,
                Name = "before",
                Description = "the stored organization",
                Policy = PolicyId,
                Projects = [ProjectId],
                CreatedOn = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                UpdatedOn = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)
            };
        }

        [Test]
        public void VerifyConstructor()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => new ThingPatcher(null, new DeSerializer()), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ThingPatcher(new Serializer(), null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => new ThingPatch<Organization>(null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        [Test]
        public void VerifyApply()
        {
            var patched = this.patcher.Apply(this.stored, Patch("""{"name":"after"}"""));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(patched.IsError, Is.False);
                Assert.That(patched.Value, Is.Not.SameAs(this.stored));
                Assert.That(patched.Value.Id, Is.EqualTo(OrganizationId));
                Assert.That(patched.Value.Name, Is.EqualTo("after"));
                Assert.That(patched.Value.Description, Is.EqualTo("the stored organization"));
                Assert.That(patched.Value.Policy, Is.EqualTo(PolicyId));
                Assert.That(patched.Value.Projects, Is.EqualTo([ProjectId]));
                Assert.That(patched.Value.CreatedOn, Is.EqualTo(this.stored.CreatedOn));
                Assert.That(this.stored.Name, Is.EqualTo("before"));
            }

            // A patch may repeat the identifier and the type of the object it updates.
            var repeated = this.patcher.Apply(this.stored, Patch($$"""{"@type":"Organization","@id":"{{OrganizationId}}","projects":[]}"""));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(repeated.IsError, Is.False);
                Assert.That(repeated.Value.Projects, Is.Empty);
                Assert.That(repeated.Value.Name, Is.EqualTo("before"));
            }

            AssertError(this.patcher.Apply(this.stored, Patch($$"""{"@id":"{{PolicyId}}"}""")), RequestBodyErrors.PatchIdMismatchCode, $"\"{PolicyId}\"");
            AssertError(this.patcher.Apply(this.stored, Patch("""{"@id":42}""")), RequestBodyErrors.PatchIdMismatchCode, "42");
            AssertError(this.patcher.Apply(this.stored, Patch("""{"@id":null}""")), RequestBodyErrors.PatchIdMismatchCode, "null");
            AssertError(this.patcher.Apply(this.stored, Patch("""{"@type":"OrganizationPolicy"}""")), RequestBodyErrors.PatchTypeMismatchCode, "\"OrganizationPolicy\"");
            AssertError(this.patcher.Apply(this.stored, Patch("""{"name":5}""")), RequestBodyErrors.PatchInvalidCode, $"Organization {OrganizationId}");
            AssertError(this.patcher.Apply(this.stored, Patch("""{"policy":"not-a-guid"}""")), RequestBodyErrors.PatchInvalidCode, "'not-a-guid' is not a valid Guid value.");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => this.patcher.Apply(null, Patch("{}")), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => this.patcher.Apply(this.stored, null), Throws.TypeOf<ArgumentNullException>());
            }
        }

        private static ThingPatch<Organization> Patch(string json)
        {
            return new ThingPatch<Organization>(JsonNode.Parse(json).AsObject());
        }

        private static void AssertError(ErrorOr<Organization> result, string code, string mention)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.IsError, Is.True);
                Assert.That(result.FirstError.Type, Is.EqualTo(ErrorType.Validation));
                Assert.That(result.FirstError.Code, Is.EqualTo(code));
                Assert.That(result.FirstError.Description, Does.Contain(mention));
            }
        }
    }
}
