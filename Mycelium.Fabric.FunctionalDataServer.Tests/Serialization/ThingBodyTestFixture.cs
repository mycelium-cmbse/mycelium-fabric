// ------------------------------------------------------------------------------------------------
//  <copyright file="ThingBodyTestFixture.cs" company="Starion Group S.A.">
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

    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.DependencyInjection;

    using Mycelium.Fabric.FunctionalDataServer.Serialization;
    using Mycelium.Fabric.FunctionalDataServer.Tests.TestHelpers;
    using Mycelium.SDK.DTO;
    using Mycelium.SDK.Serializer.Json;

    using NUnit.Framework;

    // Covers the three request body binders, ThingBody, ThingsBody and ThingPatchBody, which differ only by the read they delegate to.
    [TestFixture]
    public class ThingBodyTestFixture
    {
        private static readonly Guid MemberId = Guid.Parse("33333333-3333-3333-3333-333333333333");

        private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        [Test]
        public async Task VerifyThingBodyBindAsync()
        {
            var bound = await ThingBody<OrganizationMember>.BindAsync(CreateContext(EndpointInvocation.ThingJson("OrganizationMember", MemberId)), null);
            var missing = await ThingBody<OrganizationMember>.BindAsync(CreateContext(null), null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bound.Content.IsError, Is.False);
                Assert.That(bound.Content.Value.Id, Is.EqualTo(MemberId));
                Assert.That(missing.Content.IsError, Is.True);
                Assert.That(missing.Content.FirstError.Code, Is.EqualTo(RequestBodyErrors.BodyMissingCode));
            }

            await Assert.ThatAsync(async () => await ThingBody<OrganizationMember>.BindAsync(null, null), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyThingsBodyBindAsync()
        {
            var body = $"[{EndpointInvocation.ThingJson("Organization", OrganizationId)},{EndpointInvocation.ThingJson("OrganizationMember", MemberId)}]";

            var bound = await ThingsBody<IThing>.BindAsync(CreateContext(body), null);
            var rejected = await ThingsBody<Organization>.BindAsync(CreateContext(body), null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bound.Content.IsError, Is.False);
                Assert.That(bound.Content.Value, Has.Count.EqualTo(2));
                Assert.That(bound.Content.Value[0].Id, Is.EqualTo(OrganizationId));
                Assert.That(bound.Content.Value[1].Id, Is.EqualTo(MemberId));
                Assert.That(rejected.Content.IsError, Is.True);
                Assert.That(rejected.Content.FirstError.Code, Is.EqualTo(RequestBodyErrors.BodyInvalidCode));
            }

            await Assert.ThatAsync(async () => await ThingsBody<IThing>.BindAsync(null, null), Throws.TypeOf<ArgumentNullException>());
        }

        [Test]
        public async Task VerifyThingPatchBodyBindAsync()
        {
            var bound = await ThingPatchBody<Organization>.BindAsync(CreateContext("""{"name":"renamed"}"""), null);
            var rejected = await ThingPatchBody<Organization>.BindAsync(CreateContext("[]"), null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bound.Content.IsError, Is.False);
                Assert.That((string)bound.Content.Value.Members["name"], Is.EqualTo("renamed"));
                Assert.That(rejected.Content.IsError, Is.True);
                Assert.That(rejected.Content.FirstError.Code, Is.EqualTo(RequestBodyErrors.BodyInvalidCode));
            }

            await Assert.ThatAsync(async () => await ThingPatchBody<Organization>.BindAsync(null, null), Throws.TypeOf<ArgumentNullException>());
        }

        private static HttpContext CreateContext(string body)
        {
            var context = EndpointInvocation.JsonRequest(body).HttpContext;

            context.RequestServices = new ServiceCollection().AddSingleton<IRequestBodyReader>(new RequestBodyReader(new DeSerializer())).BuildServiceProvider();

            return context;
        }
    }
}
