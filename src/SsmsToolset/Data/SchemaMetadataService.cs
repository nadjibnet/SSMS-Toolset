using System.Collections.Generic;
using System.Data.SqlClient;

namespace SsmsToolset.Data
{
    /// <summary>One column pair of a foreign key (a key can span several columns).</summary>
    public sealed class ForeignKeyColumnPair
    {
        public string ParentColumn { get; set; }

        public string ReferencedColumn { get; set; }
    }

    /// <summary>
    /// A foreign key between two tables, used by the query builder to propose a
    /// JOIN as soon as both ends are on the diagram.
    /// </summary>
    public sealed class ForeignKeyRelation
    {
        public string Name { get; set; }

        public int ParentObjectId { get; set; }

        public string ParentTable { get; set; }

        public int ReferencedObjectId { get; set; }

        public string ReferencedTable { get; set; }

        public List<ForeignKeyColumnPair> Columns { get; } = new List<ForeignKeyColumnPair>();
    }

    /// <summary>
    /// Schema details the object inventory does not carry: the columns of one
    /// table/view, and the foreign keys of the database.
    /// </summary>
    public static class SchemaMetadataService
    {
        /// <summary>
        /// Columns of one table or view, in ordinal order, flagged as primary and/or
        /// foreign key — the same markers the Objects grid shows.
        /// </summary>
        public static List<ColumnToken> LoadColumns(string connectionString, int objectId)
        {
            const string query = @"
SELECT c.name,
       CASE WHEN EXISTS (
            SELECT 1 FROM sys.index_columns AS ic
            JOIN sys.indexes AS i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            WHERE ic.object_id = c.object_id AND ic.column_id = c.column_id AND i.is_primary_key = 1)
            THEN 1 ELSE 0 END AS IsPrimaryKey,
       CASE WHEN EXISTS (
            SELECT 1 FROM sys.foreign_key_columns AS fkc
            WHERE fkc.parent_object_id = c.object_id AND fkc.parent_column_id = c.column_id)
            THEN 1 ELSE 0 END AS IsForeignKey
FROM sys.columns AS c
WHERE c.object_id = @ObjectId
ORDER BY c.column_id;";

            var columns = new List<ColumnToken>();

            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(query, connection))
            {
                command.Parameters.AddWithValue("@ObjectId", objectId);
                connection.Open();

                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        columns.Add(new ColumnToken
                        {
                            Name = reader.GetString(0),
                            IsPrimaryKey = reader.GetInt32(1) == 1,
                            IsForeignKey = reader.GetInt32(2) == 1
                        });
                    }
                }
            }

            return columns;
        }

        /// <summary>
        /// Every foreign key of the database, with its column pairs. Loaded once and
        /// reused: a database has far fewer keys than the builder would ask for
        /// table by table.
        /// </summary>
        public static List<ForeignKeyRelation> LoadForeignKeys(string connectionString)
        {
            const string query = @"
SELECT fk.name                                            AS KeyName,
       fk.parent_object_id                                AS ParentObjectId,
       SCHEMA_NAME(pt.schema_id) + '.' + pt.name          AS ParentTable,
       fk.referenced_object_id                            AS ReferencedObjectId,
       SCHEMA_NAME(rt.schema_id) + '.' + rt.name          AS ReferencedTable,
       pc.name                                            AS ParentColumn,
       rc.name                                            AS ReferencedColumn
FROM sys.foreign_keys        AS fk
JOIN sys.tables              AS pt  ON pt.object_id = fk.parent_object_id
JOIN sys.tables              AS rt  ON rt.object_id = fk.referenced_object_id
JOIN sys.foreign_key_columns AS fkc ON fkc.constraint_object_id = fk.object_id
JOIN sys.columns             AS pc  ON pc.object_id = fkc.parent_object_id     AND pc.column_id = fkc.parent_column_id
JOIN sys.columns             AS rc  ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
ORDER BY fk.name, fkc.constraint_column_id;";

            var relations = new List<ForeignKeyRelation>();
            var byName = new Dictionary<string, ForeignKeyRelation>();

            using (var connection = new SqlConnection(connectionString))
            using (var command = new SqlCommand(query, connection))
            {
                connection.Open();

                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string name = reader.GetString(0);
                        if (!byName.TryGetValue(name, out ForeignKeyRelation relation))
                        {
                            relation = new ForeignKeyRelation
                            {
                                Name = name,
                                ParentObjectId = reader.GetInt32(1),
                                ParentTable = reader.GetString(2),
                                ReferencedObjectId = reader.GetInt32(3),
                                ReferencedTable = reader.GetString(4)
                            };
                            byName[name] = relation;
                            relations.Add(relation);
                        }

                        relation.Columns.Add(new ForeignKeyColumnPair
                        {
                            ParentColumn = reader.GetString(5),
                            ReferencedColumn = reader.GetString(6)
                        });
                    }
                }
            }

            return relations;
        }
    }
}
