-- Indexes SQL Server wished it had, ranked by estimated benefit.
-- Treat as a hint, not a prescription: validate before creating anything.
SELECT TOP (25)
    CAST(s.avg_total_user_cost * s.avg_user_impact * (s.user_seeks + s.user_scans) AS DECIMAL(18, 2)) AS improvement_measure,
    DB_NAME(d.database_id)        AS [database],
    OBJECT_SCHEMA_NAME(d.object_id, d.database_id) + '.' + OBJECT_NAME(d.object_id, d.database_id) AS [table],
    d.equality_columns,
    d.inequality_columns,
    d.included_columns,
    s.user_seeks,
    s.user_scans,
    CAST(s.avg_user_impact AS DECIMAL(5, 1)) AS avg_impact_pct,
    s.last_user_seek
FROM sys.dm_db_missing_index_groups        AS g
JOIN sys.dm_db_missing_index_group_stats   AS s ON s.group_handle = g.index_group_handle
JOIN sys.dm_db_missing_index_details       AS d ON d.index_handle = g.index_handle
WHERE d.database_id = DB_ID()
ORDER BY improvement_measure DESC;
