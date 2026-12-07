using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SsmsToolset.Data
{
    public enum JoinKind
    {
        Inner,
        Left,
        Right,
        Full
    }

    /// <summary>One table or view on the builder diagram, with its canvas position.</summary>
    public sealed class BuilderTable
    {
        public BuilderTable(DatabaseObject source, string alias)
        {
            Source = source;
            Alias = alias;
        }

        public DatabaseObject Source { get; }

        /// <summary>Short alias used in the generated SQL; unique within the query.</summary>
        public string Alias { get; }

        /// <summary>Columns of the table, loaded when it is added to the diagram.</summary>
        public List<ColumnToken> Columns { get; set; } = new List<ColumnToken>();

        public double X { get; set; }

        public double Y { get; set; }

        public string FullName => Source.FullName;

        public override string ToString() => $"{FullName} ({Alias})";
    }

    /// <summary>A join between two diagram tables: from a foreign key, or added by hand.</summary>
    public sealed class BuilderJoin
    {
        public BuilderTable Left { get; set; }

        public BuilderTable Right { get; set; }

        public JoinKind Kind { get; set; } = JoinKind.Inner;

        /// <summary>Foreign key name, or null when the user added the join manually.</summary>
        public string ForeignKeyName { get; set; }

        public List<JoinColumnPair> Columns { get; } = new List<JoinColumnPair>();

        public bool Connects(BuilderTable a, BuilderTable b)
            => (Left == a && Right == b) || (Left == b && Right == a);

        public string KindKeyword
        {
            get
            {
                switch (Kind)
                {
                    case JoinKind.Left: return "LEFT JOIN";
                    case JoinKind.Right: return "RIGHT JOIN";
                    case JoinKind.Full: return "FULL JOIN";
                    default: return "INNER JOIN";
                }
            }
        }
    }

    public sealed class JoinColumnPair
    {
        public string LeftColumn { get; set; }

        public string RightColumn { get; set; }
    }

    /// <summary>
    /// One row of the builder grid: a column of a diagram table, with its output
    /// flag, alias, sorting and filters. Raises change notifications so the SQL
    /// pane can regenerate as the user edits.
    /// </summary>
    public sealed class BuilderColumn : INotifyPropertyChanged
    {
        private string _alias;
        private bool _output = true;
        private string _sort = string.Empty;
        private int _sortOrder;
        private string _filter;
        private string _orFilter;

        public BuilderColumn(BuilderTable table, string column)
        {
            Table = table;
            Column = column;
        }

        public BuilderTable Table { get; }

        public string Column { get; }

        public string Display => $"{Table.Alias}.{Column}";

        public string Alias
        {
            get => _alias;
            set => Set(ref _alias, value);
        }

        /// <summary>Whether the column appears in the SELECT list (a filter-only column does not).</summary>
        public bool Output
        {
            get => _output;
            set => Set(ref _output, value);
        }

        /// <summary>Empty, "Asc" or "Desc".</summary>
        public string Sort
        {
            get => _sort;
            set => Set(ref _sort, value);
        }

        /// <summary>Position in ORDER BY; 0 means "use grid order".</summary>
        public int SortOrder
        {
            get => _sortOrder;
            set => Set(ref _sortOrder, value);
        }

        /// <summary>Predicate for this column, e.g. "&gt; 1000" or "LIKE 'A%'".</summary>
        public string Filter
        {
            get => _filter;
            set => Set(ref _filter, value);
        }

        /// <summary>Alternative predicate, ORed with <see cref="Filter"/>.</summary>
        public string OrFilter
        {
            get => _orFilter;
            set => Set(ref _orFilter, value);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value))
            {
                return;
            }

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>The whole design: tables, joins, grid rows and the query-level options.</summary>
    public sealed class SelectQuery
    {
        public List<BuilderTable> Tables { get; } = new List<BuilderTable>();

        public List<BuilderJoin> Joins { get; } = new List<BuilderJoin>();

        public List<BuilderColumn> Columns { get; } = new List<BuilderColumn>();

        public bool Distinct { get; set; }

        /// <summary>TOP (n); 0 means no TOP clause.</summary>
        public int Top { get; set; }

        public bool IsEmpty => Tables.Count == 0;

        public void Clear()
        {
            Tables.Clear();
            Joins.Clear();
            Columns.Clear();
            Distinct = false;
            Top = 0;
        }

        /// <summary>A unique, readable alias for a table about to be added (c, c2, …).</summary>
        public string NextAlias(string tableName)
        {
            string seed = string.Empty;
            foreach (char c in tableName)
            {
                if (char.IsLetter(c))
                {
                    seed = char.ToLowerInvariant(c).ToString();
                    break;
                }
            }

            if (seed.Length == 0)
            {
                seed = "t";
            }

            string candidate = seed;
            int suffix = 1;
            while (Tables.Exists(t => t.Alias == candidate))
            {
                suffix++;
                candidate = seed + suffix;
            }

            return candidate;
        }
    }
}
