// ------------------------------------------------------------------------------------------------
//  <copyright file="SearchFilterExtensions.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Sql
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    using ErrorOr;

    using Mycelium.Fabric.ConcurrentServer.Persistence.Filters;

    using Npgsql;

    using NpgsqlTypes;

    using SysML2.NET.PIM;

    using ConstraintValue = SysML2.NET.PSM.DTO.ConstraintValue;

    /// <summary>
    /// Translates a <see cref="SearchFilter"/> into a SQL condition over the columns its properties are stored in.
    /// </summary>
    public static class SearchFilterExtensions
    {
        /// <param name="filter">The <see cref="SearchFilter"/> that is translated.</param>
        extension(SearchFilter filter)
        {
            /// <summary>
            /// Translates the filter into a SQL condition, adding the parameters it refers to.
            /// </summary>
            /// <param name="columns">The column of each property that can be filtered on, by property name.</param>
            /// <param name="parameters">The parameters of the query, which the values of the filter are added to.</param>
            /// <returns>
            /// The SQL condition, or <see cref="ErrorType.Validation"/> when the filter names a property, an operator or a value the columns do not support.
            /// </returns>
            /// <exception cref="ArgumentNullException">The filter, <paramref name="columns"/> or <paramref name="parameters"/> is <c>null</c>.</exception>
            /// <exception cref="NotSupportedException">The filter is of a kind that has no SQL translation.</exception>
            /// <remarks>
            /// An inverse condition holds wherever the condition does not, including where the column is <c>NULL</c>.
            /// </remarks>
            public ErrorOr<string> ToSql(IReadOnlyDictionary<string, FilterColumn> columns, ICollection<NpgsqlParameter> parameters)
            {
                ArgumentNullException.ThrowIfNull(filter);
                ArgumentNullException.ThrowIfNull(columns);
                ArgumentNullException.ThrowIfNull(parameters);

                return filter switch
                {
                    PrimitiveSearchFilter primitive => TranslatePrimitive(primitive, columns, parameters),
                    CompositeSearchFilter composite => TranslateComposite(composite, columns, parameters),
                    _ => throw new NotSupportedException($"A {filter.GetType().Name} has no SQL translation.")
                };
            }
        }

        /// <summary>
        /// Translates the conditions of a composite filter and joins them.
        /// </summary>
        /// <param name="composite">The <see cref="CompositeSearchFilter"/>.</param>
        /// <param name="columns">The column of each property that can be filtered on.</param>
        /// <param name="parameters">The parameters of the query.</param>
        /// <returns>The joined SQL condition, or the errors of a condition.</returns>
        private static ErrorOr<string> TranslateComposite(CompositeSearchFilter composite, IReadOnlyDictionary<string, FilterColumn> columns,
            ICollection<NpgsqlParameter> parameters)
        {
            List<string> conditions = [];

            foreach (var condition in composite.Filters.Select(nested => nested.ToSql(columns, parameters)))
            {
                if (condition.IsError)
                {
                    return condition.Errors;
                }

                conditions.Add(condition.Value);
            }

            return $"({string.Join(composite.Operator == JoinOperator.AND ? " AND " : " OR ", conditions)})";
        }

        /// <summary>
        /// Translates the condition of a primitive filter on one column.
        /// </summary>
        /// <param name="primitive">The <see cref="PrimitiveSearchFilter"/>.</param>
        /// <param name="columns">The column of each property that can be filtered on.</param>
        /// <param name="parameters">The parameters of the query.</param>
        /// <returns>The SQL condition, or the validation error of the filter.</returns>
        private static ErrorOr<string> TranslatePrimitive(PrimitiveSearchFilter primitive, IReadOnlyDictionary<string, FilterColumn> columns,
            ICollection<NpgsqlParameter> parameters)
        {
            if (primitive.Property is null || !columns.TryGetValue(primitive.Property, out var column))
            {
                return Error.Validation("filter.property.unsupported", $"The property '{primitive.Property}' cannot be filtered on.");
            }

            List<object> values = [];

            foreach (var value in primitive.Value.Where(value => !value.IsNull))
            {
                var converted = ToColumnValue(value, column.Type);

                if (converted is null)
                {
                    return Error.Validation("filter.value.invalid", $"The value '{value}' is not a value of the property '{primitive.Property}'.");
                }

                values.Add(converted);
            }

            var parameterName = $"filter_{parameters.Count}";

            var comparison = primitive.Operator switch
            {
                Operator.equalto when values.Count == 0 => $"{column.Sql} IS NULL",
                Operator.equalto => Compare(column, "=", values[0], parameterName, parameters),
                Operator.lessthan when values.Count > 0 => Compare(column, "<", values[0], parameterName, parameters),
                Operator.lessthanorequalto when values.Count > 0 => Compare(column, "<=", values[0], parameterName, parameters),
                Operator.greaterthan when values.Count > 0 => Compare(column, ">", values[0], parameterName, parameters),
                Operator.greaterthanorequalto when values.Count > 0 => Compare(column, ">=", values[0], parameterName, parameters),
                Operator.@in => Contain(column, values, parameterName, parameters),
                _ => null
            };

            if (comparison is null)
            {
                return Error.Validation("filter.operator.unsupported", $"The operator {primitive.Operator} cannot filter the property '{primitive.Property}' by the given values.");
            }

            return primitive.Inverse ? $"({comparison}) IS NOT TRUE" : comparison;
        }

        /// <summary>
        /// Writes the comparison of a column with one value.
        /// </summary>
        /// <param name="column">The <see cref="FilterColumn"/>.</param>
        /// <param name="comparisonOperator">The SQL comparison operator.</param>
        /// <param name="value">The value, of the type of the column.</param>
        /// <param name="parameterName">The name of the parameter that carries the value.</param>
        /// <param name="parameters">The parameters of the query.</param>
        /// <returns>The SQL comparison.</returns>
        private static string Compare(FilterColumn column, string comparisonOperator, object value, string parameterName, ICollection<NpgsqlParameter> parameters)
        {
            parameters.Add(new NpgsqlParameter(parameterName, column.Type) { Value = value });

            return $"{column.Sql} {comparisonOperator} @{parameterName}";
        }

        /// <summary>
        /// Writes the membership of a column in a set of values.
        /// </summary>
        /// <param name="column">The <see cref="FilterColumn"/>.</param>
        /// <param name="values">The values, of the type of the column.</param>
        /// <param name="parameterName">The name of the parameter that carries the values.</param>
        /// <param name="parameters">The parameters of the query.</param>
        /// <returns>The SQL membership condition.</returns>
        private static string Contain(FilterColumn column, List<object> values, string parameterName, ICollection<NpgsqlParameter> parameters)
        {
            NpgsqlParameter parameter = column.Type == NpgsqlDbType.Uuid
                ? new NpgsqlParameter<Guid[]>(parameterName, [.. values.Cast<Guid>()])
                : new NpgsqlParameter<string[]>(parameterName, [.. values.Cast<string>()]);

            parameters.Add(parameter);

            return $"{column.Sql} = ANY(@{parameterName})";
        }

        /// <summary>
        /// Converts a value of a filter to the type of a column.
        /// </summary>
        /// <param name="value">The <see cref="ConstraintValue"/>, which is not <see cref="ConstraintValue.Null"/>.</param>
        /// <param name="type">The <see cref="NpgsqlDbType"/> of the column.</param>
        /// <returns>The converted value, or <c>null</c> when the value is not of the type of the column.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is neither <see cref="NpgsqlDbType.Uuid"/> nor <see cref="NpgsqlDbType.Text"/>.</exception>
        private static object ToColumnValue(ConstraintValue value, NpgsqlDbType type)
        {
            return type switch
            {
                NpgsqlDbType.Uuid when value.TryGetGuid(out var identifier) => identifier,
                NpgsqlDbType.Uuid when value.TryGetString(out var text) && Guid.TryParse(text, out var parsed) => parsed,
                NpgsqlDbType.Uuid => null,
                NpgsqlDbType.Text when value.TryGetString(out var text) => text,
                NpgsqlDbType.Text => null,
                _ => throw new ArgumentOutOfRangeException(nameof(type), type, "A filtered column is a uuid or a text column.")
            };
        }
    }
}
