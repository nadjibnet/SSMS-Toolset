using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SsmsToolset.Data
{
    /// <summary>
    /// Turns a <see cref="SelectQuery"/> design into T-SQL. Pure string logic, no
    /// WPF and no database round-trip, so it can be unit tested on its own.
    /// </summary>
    public static class SelectQueryBuilder
    {
        /// <summary>
        /// Operators a filter may start with. Anything else is treated as a value,
        /// so typing "42" in the grid means "= 42" — as the Visual Studio designer does.
        /// </summary>
        private static readonly string[] FilterOperators =
        {
            ">=", "<=", "<>", "!=", "=", ">", "<",
            "LIKE", "NOT LIKE", "IN", "NOT IN", "IS", "BETWEEN", "NOT BETWEEN"
        };

        public static string Build(SelectQuery query)
        {
            if (query == null || query.IsEmpty)
            {
                return "-- Add a table to the diagram to start building a query.";
            }

            var sql = new StringBuilder();

            AppendSelect(sql, query);
            AppendFrom(sql, query);
            AppendWhere(sql, query);
            AppendOrderBy(sql, query);

            return sql.ToString().TrimEnd() + ";";
        }

        public static string Quote(string identifier)
            => "[" + (identifier ?? string.Empty).Replace("]", "]]") + "]";

        /// <summary>Qualified column reference, e.g. <c>c.[Name]</c>.</summary>
        public static string Reference(BuilderColumn column)
            => column.Table.Alias + "." + Quote(column.Column);

        private static void AppendSelect(StringBuilder sql, SelectQuery query)
        {
            sql.Append("SELECT ");

            if (query.Distinct)
            {
                sql.Append("DISTINCT ");
            }

            if (query.Top > 0)
            {
                sql.Append("TOP (").Append(query.Top).Append(") ");
            }

            List<BuilderColumn> output = query.Columns.Where(c => c.Output).ToList();
            if (output.Count == 0)
            {
                // Nothing ticked yet: every column of the first table, so the query still runs.
                sql.AppendLine(query.Tables[0].Alias + ".*");
                return;
            }

            for (int i = 0; i < output.Count; i++)
            {
                BuilderColumn column = output[i];
                sql.Append(i == 0 ? string.Empty : "       ");
                sql.Append(Reference(column));

                if (!string.IsNullOrWhiteSpace(column.Alias))
                {
                    sql.Append(" AS ").Append(Quote(column.Alias.Trim()));
                }

                sql.AppendLine(i == output.Count - 1 ? string.Empty : ",");
            }
        }

        private static void AppendFrom(StringBuilder sql, SelectQuery query)
        {
            BuilderTable first = query.Tables[0];
            sql.Append("FROM ").Append(Qualified(first)).AppendLine();

            var placed = new List<BuilderTable> { first };
            var used = new HashSet<BuilderJoin>();

            for (int i = 1; i < query.Tables.Count; i++)
            {
                BuilderTable table = query.Tables[i];

                // Every join that ties this table to one already in the FROM clause.
                List<BuilderJoin> joins = query.Joins
                    .Where(j => !used.Contains(j)
                                && ((j.Left == table && placed.Contains(j.Right))
                                    || (j.Right == table && placed.Contains(j.Left))))
                    .ToList();

                if (joins.Count == 0)
                {
                    sql.AppendLine("-- WARNING: " + table.FullName
                        + " has no join to the other tables; this is a cross join.");
                    sql.Append("CROSS JOIN ").Append(Qualified(table)).AppendLine();
                }
                else
                {
                    BuilderJoin primary = joins[0];
                    used.Add(primary);

                    sql.Append(primary.KindKeyword).Append(" ").Append(Qualified(table))
                       .Append(" ON ").Append(Condition(primary));

                    // Extra relations to already-placed tables ride along in the same ON.
                    foreach (BuilderJoin extra in joins.Skip(1))
                    {
                        used.Add(extra);
                        sql.Append(Environment.NewLine).Append("    AND ").Append(Condition(extra));
                    }

                    sql.AppendLine();
                }

                placed.Add(table);
            }
        }

        private static void AppendWhere(StringBuilder sql, SelectQuery query)
        {
            var predicates = new List<string>();

            foreach (BuilderColumn column in query.Columns)
            {
                string first = Predicate(column, column.Filter);
                string second = Predicate(column, column.OrFilter);

                if (first != null && second != null)
                {
                    predicates.Add("(" + first + " OR " + second + ")");
                }
                else if (first != null)
                {
                    predicates.Add(first);
                }
                else if (second != null)
                {
                    predicates.Add(second);
                }
            }

            if (predicates.Count == 0)
            {
                return;
            }

            sql.Append("WHERE ").AppendLine(predicates[0]);
            foreach (string predicate in predicates.Skip(1))
            {
                sql.Append("  AND ").AppendLine(predicate);
            }
        }

        private static void AppendOrderBy(StringBuilder sql, SelectQuery query)
        {
            List<BuilderColumn> sorted = query.Columns
                .Where(IsSorted)
                .OrderBy(c => c.SortOrder == 0 ? int.MaxValue : c.SortOrder)
                .ThenBy(c => query.Columns.IndexOf(c))
                .ToList();

            if (sorted.Count == 0)
            {
                return;
            }

            sql.Append("ORDER BY ");
            for (int i = 0; i < sorted.Count; i++)
            {
                sql.Append(Reference(sorted[i]))
                   .Append(sorted[i].Sort.Trim().StartsWith("D", StringComparison.OrdinalIgnoreCase) ? " DESC" : " ASC");

                if (i < sorted.Count - 1)
                {
                    sql.Append(", ");
                }
            }

            sql.AppendLine();
        }

        private static bool IsSorted(BuilderColumn column)
            => !string.IsNullOrWhiteSpace(column.Sort)
               && !column.Sort.Trim().Equals("None", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Builds one predicate from a grid filter. A filter that already starts with
        /// an operator is used as typed; a bare value becomes an equality test.
        /// </summary>
        private static string Predicate(BuilderColumn column, string filter)
        {
            if (string.IsNullOrWhiteSpace(filter))
            {
                return null;
            }

            string text = filter.Trim();
            bool hasOperator = FilterOperators.Any(
                op => text.StartsWith(op, StringComparison.OrdinalIgnoreCase));

            if (hasOperator)
            {
                return Reference(column) + " " + text;
            }

            // A bare value means equality. "NULL" becomes IS NULL, numbers and
            // anything already written as a literal/expression are used as typed,
            // and plain text is quoted so the generated SQL is valid as it stands.
            if (text.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                return Reference(column) + " IS NULL";
            }

            return Reference(column) + " = " + Literal(text);
        }

        /// <summary>Leaves an explicit literal or expression alone; quotes plain text.</summary>
        private static string Literal(string text)
        {
            if (decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal _))
            {
                return text;
            }

            char first = text[0];
            bool alreadyWritten = first == '\'' || first == '(' || first == '@'
                || ((first == 'N' || first == 'n') && text.Length > 1 && text[1] == '\'')
                || text.EndsWith(")", StringComparison.Ordinal);   // a function call such as GETDATE()

            return alreadyWritten ? text : "'" + text.Replace("'", "''") + "'";
        }

        private static string Condition(BuilderJoin join)
        {
            var parts = join.Columns
                .Select(pair => join.Left.Alias + "." + Quote(pair.LeftColumn)
                                + " = " + join.Right.Alias + "." + Quote(pair.RightColumn))
                .ToList();

            return parts.Count == 0
                ? "1 = 1 /* no columns */"
                : string.Join(" AND ", parts);
        }

        private static string Qualified(BuilderTable table)
            => Quote(table.Source.Schema) + "." + Quote(table.Source.Name) + " AS " + table.Alias;
    }
}
