// ------------------------------------------------------------------------------------------------
//  <copyright file="KeysetPageTestFixture.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Tests.Persistence.Sql
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using Npgsql;

    using SysML2.NET.PSM;

    [TestFixture]
    public class KeysetPageTestFixture
    {
        private static readonly DateTime Created = new(2026, 11, 25, 10, 30, 15, DateTimeKind.Utc);

        private static readonly (DateTime Created, Guid Id)[] Rows =
        [
            (Created.AddTicks(10), Guid.Parse("00000000-0000-0000-0000-000000000001")),
            (Created.AddTicks(20), Guid.Parse("00000000-0000-0000-0000-000000000002")),
            (Created.AddTicks(30), Guid.Parse("00000000-0000-0000-0000-000000000003"))
        ];

        [Test]
        public void VerifyFrom()
        {
            var cursor = Page.FromCursor((Rows[0].Created.Ticks - DateTime.UnixEpoch.Ticks) / 10, Rows[0].Id);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => KeysetPage.From(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(KeysetPage.From(new QueryParameters()).Value.Size, Is.Zero);
                Assert.That(KeysetPage.From(new QueryParameters { PageSize = -1 }).Value.Size, Is.Zero);
                Assert.That(KeysetPage.From(new QueryParameters { PageSize = 3, PageAfter = cursor }).Value.Size, Is.EqualTo(3));
                Assert.That(KeysetPage.From(new QueryParameters { PageAfter = new Page("not a cursor") }).FirstError.Code, Is.EqualTo("page.cursor.invalid"));
                Assert.That(KeysetPage.From(new QueryParameters { PageBefore = Page.FromCursor(long.MaxValue, Guid.NewGuid()) }).FirstError.Code,
                    Is.EqualTo("page.cursor.invalid"));
            }
        }

        [Test]
        public void VerifyCondition()
        {
            var cursor = Page.FromCursor((Rows[1].Created.Ticks - DateTime.UnixEpoch.Ticks) / 10, Rows[1].Id);
            List<NpgsqlParameter> noParameters = [];
            List<NpgsqlParameter> rangeParameters = [];

            var unbounded = KeysetPage.From(new QueryParameters()).Value.Condition("created", "id", noParameters);
            var range = KeysetPage.From(new QueryParameters { PageAfter = cursor, PageBefore = cursor }).Value.Condition("created", "id", rangeParameters);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => KeysetPage.From(new QueryParameters()).Value.Condition("created", "id", null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(unbounded, Is.EqualTo("TRUE"));
                Assert.That(noParameters, Is.Empty);
                Assert.That(range, Is.EqualTo("(created, id) > (@page_after_created, @page_after_id) AND (created, id) < (@page_before_created, @page_before_id)"));
                Assert.That(rangeParameters.Single(parameter => parameter.ParameterName == "page_after_created").Value, Is.EqualTo(Rows[1].Created));
                Assert.That(rangeParameters.Single(parameter => parameter.ParameterName == "page_before_id").Value, Is.EqualTo(Rows[1].Id));
            }
        }

        [Test]
        public void VerifyOrderAndLimit()
        {
            var cursor = Page.FromCursor(0, Guid.NewGuid());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(KeysetPage.From(new QueryParameters { PageSize = 2 }).Value.OrderAndLimit("created", "id"), Is.EqualTo("ORDER BY created, id LIMIT 3"));
                Assert.That(KeysetPage.From(new QueryParameters { PageSize = 2, PageBefore = cursor }).Value.OrderAndLimit("created", "id"),
                    Is.EqualTo("ORDER BY created DESC, id DESC LIMIT 3"));
                Assert.That(KeysetPage.From(new QueryParameters { PageSize = 2, PageAfter = cursor, PageBefore = cursor }).Value.OrderAndLimit("created", "id"),
                    Is.EqualTo("ORDER BY created, id LIMIT 3"));
                Assert.That(KeysetPage.From(new QueryParameters()).Value.OrderAndLimit("created", "id"), Is.EqualTo("ORDER BY created, id"));
                Assert.That(KeysetPage.From(new QueryParameters { PageSize = int.MaxValue }).Value.OrderAndLimit("created", "id"),
                    Is.EqualTo("ORDER BY created, id LIMIT 2147483648"));
                Assert.That(KeysetPage.From(new QueryParameters { PageBefore = cursor }).Value.OrderAndLimit("created", "id"), Is.EqualTo("ORDER BY created DESC, id DESC"));
            }
        }

        [Test]
        public void VerifySelect()
        {
            Guid[] keys = [Rows[2].Id, Rows[0].Id, Rows[1].Id, Rows[0].Id];

            var first = KeysetPage.From(new QueryParameters { PageSize = 2 }).Value.Select(keys);
            var last = KeysetPage.From(new QueryParameters { PageSize = 2, PageAfter = first.Next }).Value.Select(keys);
            var back = KeysetPage.From(new QueryParameters { PageSize = 2, PageBefore = last.Previous }).Value.Select(keys);
            var every = KeysetPage.From(new QueryParameters()).Value.Select(keys);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => KeysetPage.From(new QueryParameters()).Value.Select(null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(first.Records, Is.EqualTo([Rows[0].Id, Rows[1].Id]));
                Assert.That(first.Previous, Is.Null);
                Assert.That(last.Records, Is.EqualTo([Rows[2].Id]));
                Assert.That(last.Next, Is.Null);
                Assert.That(back.Records, Is.EqualTo([Rows[0].Id, Rows[1].Id]));
                Assert.That(back.Next, Is.EqualTo(first.Next));
                Assert.That(every.Records, Is.EqualTo(Rows.Select(row => row.Id)));
                Assert.That(KeysetPage.From(new QueryParameters { PageSize = 2 }).Value.Select([]).Records, Is.Empty);
            }
        }

        [Test]
        public void VerifyToResult()
        {
            var first = KeysetPage.From(new QueryParameters { PageSize = 2 }).Value;
            var firstPage = first.ToResult(Rows, row => row);

            var afterFirst = KeysetPage.From(new QueryParameters { PageSize = 2, PageAfter = firstPage.Next }).Value;
            var lastPage = afterFirst.ToResult([Rows[2]], row => row);

            var beforeLast = KeysetPage.From(new QueryParameters { PageSize = 2, PageBefore = lastPage.Previous }).Value;
            var backPage = beforeLast.ToResult([Rows[1], Rows[0]], row => row);
            var partialBackPage = KeysetPage.From(new QueryParameters { PageSize = 1, PageBefore = lastPage.Previous }).Value.ToResult([Rows[1], Rows[0]], row => row);

            var everyRow = KeysetPage.From(new QueryParameters()).Value.ToResult(Rows, row => row);
            var everyRowAfterFirst = KeysetPage.From(new QueryParameters { PageAfter = firstPage.Next }).Value.ToResult([Rows[2]], row => row);

            var afterCondition = new List<NpgsqlParameter>();
            afterFirst.Condition("created", "id", afterCondition);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => first.ToResult<(DateTime, Guid)>(null, row => row), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => first.ToResult(Rows, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(firstPage.Records, Is.EqualTo(Rows[..2]));
                Assert.That(firstPage.Previous, Is.Null);
                Assert.That(firstPage.Next, Is.Not.Null);
                Assert.That(afterCondition.Single(parameter => parameter.ParameterName == "page_after_created").Value, Is.EqualTo(Rows[1].Created));
                Assert.That(afterCondition.Single(parameter => parameter.ParameterName == "page_after_id").Value, Is.EqualTo(Rows[1].Id));
                Assert.That(lastPage.Records, Is.EqualTo([Rows[2]]));
                Assert.That(lastPage.Next, Is.Null);
                Assert.That(lastPage.Previous, Is.Not.Null);
                Assert.That(backPage.Records, Is.EqualTo(Rows[..2]));
                Assert.That(backPage.Previous, Is.Null);
                Assert.That(backPage.Next, Is.EqualTo(firstPage.Next));
                Assert.That(partialBackPage.Records, Is.EqualTo([Rows[1]]));
                Assert.That(partialBackPage.Previous, Is.Not.Null);
                Assert.That(KeysetPage.From(new QueryParameters()).Value.ToResult(Array.Empty<(DateTime, Guid)>(), row => row).Next, Is.Null);
                Assert.That(everyRow.Records, Is.EqualTo(Rows));
                Assert.That(everyRow.Next, Is.Null);
                Assert.That(everyRow.Previous, Is.Null);
                Assert.That(everyRowAfterFirst.Records, Is.EqualTo([Rows[2]]));
                Assert.That(everyRowAfterFirst.Next, Is.Null);
                Assert.That(everyRowAfterFirst.Previous, Is.Not.Null);
            }
        }
    }
}
