-- Largest tables in this database by reserved space.
SELECT
    SCHEMA_NAME(t.schema_id)                                               AS [schema],
    t.name                                                                 AS [table],
    SUM(CASE WHEN p.index_id < 2 THEN p.row_count ELSE 0 END)              AS [rows],
    CAST(SUM(p.reserved_page_count) * 8.0 / 1024 AS DECIMAL(18, 2))        AS reserved_mb,
    CAST(SUM(p.used_page_count)     * 8.0 / 1024 AS DECIMAL(18, 2))        AS used_mb,
    CAST((SUM(p.reserved_page_count) - SUM(p.used_page_count)) * 8.0 / 1024 AS DECIMAL(18, 2)) AS unused_mb
FROM sys.tables                   AS t
JOIN sys.dm_db_partition_stats    AS p ON p.object_id = t.object_id
GROUP BY t.schema_id, t.name
ORDER BY reserved_mb DESC;
