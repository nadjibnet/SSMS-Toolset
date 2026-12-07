-- Row count of every table, without scanning them. Handy first look at a database.
SELECT
    SCHEMA_NAME(t.schema_id)  AS [schema],
    t.name                    AS [table],
    SUM(p.row_count)          AS [rows]
FROM sys.tables                AS t
JOIN sys.dm_db_partition_stats AS p ON p.object_id = t.object_id
WHERE p.index_id < 2           -- heap or clustered index only
GROUP BY t.schema_id, t.name
ORDER BY [rows] DESC;
