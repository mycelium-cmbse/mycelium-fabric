// ------------------------------------------------------------------------------------------------
//  <copyright file="RequestBodyReaderTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.FunctionalDataServer.Tests.Serialization
{
    using System;
    using System.Threading.Tasks;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    [TestFixture]
    public class RequestBodyReaderTestFixture
    {
        private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static readonly Guid PolicyId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        private static readonly string Organization = EndpointInvocation.ThingJson("Organization", OrganizationId);

        private static readonly Guid Policy2Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        private static readonly string Policy = EndpointInvocation.ThingJson("OrganizationPolicy", PolicyId);

        private static readonly string Policy2 = EndpointInvocation.ThingJson("OrganizationPolicy", Policy2Id);

        private RequestBodyReader reader;

        [SetUp]
        public void SetUp()
        {
            this.reader = new RequestBodyReader(new DeSerializer());
        }

        [Test]
        public void VerifyConstructor()
        {
            Assert.That(() => new RequestBodyReader(null), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyReadThingAsync()
        {
            var organization = await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest(Organization));
            var fromArray = await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest($"[{Organization}]"));
            var anyThing = await this.reader.ReadThingAsync<IThing>(EndpointInvocation.JsonRequest(Policy));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(organization.IsError, Is.False);
                Assert.That(organization.Value.Id, Is.EqualTo(OrganizationId));
                Assert.That(fromArray.Value.Id, Is.EqualTo(OrganizationId));
                Assert.That(anyThing.Value, Is.TypeOf<OrganizationPolicy>());
            }

            AssertError((await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest(null))).FirstError, RequestBodyErrors.BodyMissingCode,
                "The request carries no body");

            AssertError((await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest($"[{Organization},{Organization}]"))).FirstError, RequestBodyErrors.BodyInvalidCode,
                "it carries 2 objects, where one is expected");

            AssertError((await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest("[]"))).FirstError, RequestBodyErrors.BodyInvalidCode,
                "it carries 0 objects, where one is expected");

            AssertError((await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest(Policy))).FirstError, RequestBodyErrors.BodyInvalidCode,
                $"the objects {PolicyId} are not of the class the route expects");

            AssertError((await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest("{\"@type\":"))).FirstError, RequestBodyErrors.BodyInvalidCode, "");

            AssertError((await this.reader.ReadThingAsync<Organization>(EndpointInvocation.JsonRequest(EndpointInvocation.ThingJson("Unknown", OrganizationId)))).FirstError,
                RequestBodyErrors.BodyInvalidCode, "");

            await Assert.ThatAsync(() => this.reader.ReadThingAsync<Organization>(null), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyReadThingsAsync()
        {
            var things = await this.reader.ReadThingsAsync<IThing>(EndpointInvocation.JsonRequest($"[{Organization},{Policy}]"));
            var single = await this.reader.ReadThingsAsync<Organization>(EndpointInvocation.JsonRequest(Organization));
            var none = await this.reader.ReadThingsAsync<Organization>(EndpointInvocation.JsonRequest("[]"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(things.IsError, Is.False);
                Assert.That(things.Value, Has.Count.EqualTo(2));
                Assert.That(things.Value[0], Is.TypeOf<Organization>());
                Assert.That(things.Value[1], Is.TypeOf<OrganizationPolicy>());
                Assert.That(single.Value, Has.Count.EqualTo(1));
                Assert.That(single.Value[0].Id, Is.EqualTo(OrganizationId));
                Assert.That(none.Value, Is.Empty);
            }

            AssertError((await this.reader.ReadThingsAsync<Organization>(EndpointInvocation.JsonRequest(""))).FirstError, RequestBodyErrors.BodyMissingCode,
                "The request carries no body");

            AssertError((await this.reader.ReadThingsAsync<Organization>(EndpointInvocation.JsonRequest($"[{Policy},{Organization},{Policy2}]"))).FirstError,
                RequestBodyErrors.BodyInvalidCode, $"the objects {PolicyId}, {Policy2Id} are not of the class the route expects");

            AssertError((await this.reader.ReadThingsAsync<Organization>(EndpointInvocation.JsonRequest("[1]"))).FirstError, RequestBodyErrors.BodyInvalidCode,
                "Every JSON payload array element must be an object.");

            AssertError((await this.reader.ReadThingsAsync<Organization>(EndpointInvocation.JsonRequest("not json"))).FirstError, RequestBodyErrors.BodyInvalidCode, "");

            await Assert.ThatAsync(() => this.reader.ReadThingsAsync<Organization>(null), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyReadPatchAsync()
        {
            var patch = await this.reader.ReadPatchAsync<Organization>(EndpointInvocation.JsonRequest("""{"name":"renamed","description":null}"""));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(patch.IsError, Is.False);
                Assert.That(patch.Value.Members, Has.Count.EqualTo(2));
                Assert.That((string)patch.Value.Members["name"], Is.EqualTo("renamed"));
                Assert.That(patch.Value.Members["description"], Is.Null);
            }

            AssertError((await this.reader.ReadPatchAsync<Organization>(EndpointInvocation.JsonRequest(null))).FirstError, RequestBodyErrors.BodyMissingCode,
                "The request carries no body");

            AssertError((await this.reader.ReadPatchAsync<Organization>(EndpointInvocation.JsonRequest($"[{Organization}]"))).FirstError, RequestBodyErrors.BodyInvalidCode,
                "the patch must be a JSON object");

            AssertError((await this.reader.ReadPatchAsync<Organization>(EndpointInvocation.JsonRequest("null"))).FirstError, RequestBodyErrors.BodyInvalidCode,
                "the patch must be a JSON object");

            AssertError((await this.reader.ReadPatchAsync<Organization>(EndpointInvocation.JsonRequest("{\"name\":"))).FirstError, RequestBodyErrors.BodyInvalidCode, "");

            // A repeated member is refused when the body is read, at every level, not when the patch is applied.
            AssertError((await this.reader.ReadPatchAsync<Organization>(EndpointInvocation.JsonRequest("""{"name":"first","name":"second"}"""))).FirstError,
                RequestBodyErrors.BodyInvalidCode, "");

            AssertError((await this.reader.ReadPatchAsync<Organization>(EndpointInvocation.JsonRequest("""{"name":{"text":"first","text":"second"}}"""))).FirstError,
                RequestBodyErrors.BodyInvalidCode, "");

            await Assert.ThatAsync(() => this.reader.ReadPatchAsync<Organization>(null), Throws.TypeOf<ArgumentNullException>());
        }

        private static void AssertError(ErrorOr.Error error, string code, string detail)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(error.Type, Is.EqualTo(ErrorOr.ErrorType.Validation));
                Assert.That(error.Code, Is.EqualTo(code));
                Assert.That(error.Description, Does.EndWith(detail));
            }
        }
    }
}
