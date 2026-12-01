// ------------------------------------------------------------------------------------------------
//  <copyright file="SearchFilterExtensionsTestFixture.cs" company="Starion Group S.A.">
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

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;
    using Mycelium.Fabric.ConcurrentServer.Persistence.Sql;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.PIM;

    using ConstraintValue = SysML2.NET.PSM.DTO.ConstraintValue;

    [TestFixture]
    public class SearchFilterExtensionsTestFixture
    {
        private static readonly string[] Names = ["a", "b"];

        private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");

        private static readonly Dictionary<string, FilterColumn> Columns = new()
        {
            ["owningProject"] = new("branch.project_id", NpgsqlDbType.Uuid),
            ["name"] = new("branch.name", NpgsqlDbType.Text)
        };

        [Test]
        public void VerifyToSql()
        {
            List<NpgsqlParameter> parameters = [];

            var composite = SearchFilter.And(SearchFilter.EqualTo("owningProject", ProjectId), SearchFilter.Or(SearchFilter.EqualTo("name", "main"),
                SearchFilter.In("name", "a", "b").Negate())).ToSql(Columns, parameters);

            List<NpgsqlParameter> textParameters = [];
            var parsedIdentifier = SearchFilter.EqualTo("owningProject", ProjectId.ToString()).ToSql(Columns, textParameters);

            var unnamed = new PrimitiveSearchFilter { Property = "name", Operator = Operator.equalto, Value = [ConstraintValue.Null] }.ToSql(Columns, []);
            var ordered = new PrimitiveSearchFilter { Property = "name", Operator = Operator.greaterthanorequalto, Value = ["m"] }.ToSql(Columns, []);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => ((SearchFilter)null).ToSql(Columns, parameters), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => SearchFilter.EqualTo("name", "main").ToSql(null, parameters), Throws.TypeOf<ArgumentNullException>());
                Assert.That(() => SearchFilter.EqualTo("name", "main").ToSql(Columns, null), Throws.TypeOf<ArgumentNullException>());
                Assert.That(composite.Value,
                    Is.EqualTo("(branch.project_id = @filter_0 AND (branch.name = @filter_1 OR (branch.name = ANY(@filter_2)) IS NOT TRUE))"));
                Assert.That(parameters[0].Value, Is.EqualTo(ProjectId));
                Assert.That(parameters[2], Is.TypeOf<NpgsqlParameter<string[]>>().With.Property(nameof(NpgsqlParameter<string[]>.TypedValue)).EqualTo(Names));
                Assert.That(textParameters[0].Value, Is.EqualTo(ProjectId));
                Assert.That(parsedIdentifier.Value, Is.EqualTo("branch.project_id = @filter_0"));
                Assert.That(unnamed.Value, Is.EqualTo("branch.name IS NULL"));
                Assert.That(ordered.Value, Is.EqualTo("branch.name >= @filter_0"));
                Assert.That(SearchFilter.EqualTo("created", "now").ToSql(Columns, []).FirstError.Code, Is.EqualTo("filter.property.unsupported"));
                Assert.That(SearchFilter.EqualTo("owningProject", "not an identifier").ToSql(Columns, []).FirstError.Code, Is.EqualTo("filter.value.invalid"));
                Assert.That(SearchFilter.EqualTo("name", ProjectId).ToSql(Columns, []).FirstError.Code, Is.EqualTo("filter.value.invalid"));
                Assert.That(new PrimitiveSearchFilter { Property = "name", Operator = Operator.instanceOf, Value = ["x"] }.ToSql(Columns, []).FirstError.Code,
                    Is.EqualTo("filter.operator.unsupported"));
                Assert.That(new PrimitiveSearchFilter { Property = "name", Operator = Operator.lessthan, Value = [ConstraintValue.Null] }.ToSql(Columns, []).FirstError.Code,
                    Is.EqualTo("filter.operator.unsupported"));
                Assert.That(SearchFilter.And(SearchFilter.EqualTo("name", "main"), SearchFilter.EqualTo("created", "now")).ToSql(Columns, []).FirstError.Code,
                    Is.EqualTo("filter.property.unsupported"));
            }
        }
    }
}
