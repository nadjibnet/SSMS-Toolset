-- Indexes that cost writes but serve no reads since the last restart.
-- Check uptime first: a short uptime makes this list misleading.
SELECT
    SCHEMA_NAME(o.schema_id)                       AS [schema],
    o.name                                         AS [table],
    i.name                                         AS [index],
    i.type_desc                                    AS index_type,
    u.user_seeks + u.user_scans + u.user_lookups   AS reads,
    u.user_updates                                 AS writes,
    u.last_user_update,
    CAST(SUM(p.used_page_count) * 8.0 / 1024 AS DECIMAL(18, 2)) AS size_mb
FROM sys.indexes                  AS i
JOIN sys.objects                  AS o ON o.object_id = i.object_id
JOIN sys.dm_db_partition_stats    AS p ON p.object_id = i.object_id AND p.index_id = i.index_id
LEFT JOIN sys.dm_db_index_usage_stats AS u
       ON u.object_id = i.object_id AND u.index_id = i.index_id AND u.database_id = DB_ID()
WHERE o.is_ms_shipped = 0
  AND i.is_primary_key = 0
  AND i.is_unique_constraint = 0
  AND i.type_desc = 'NONCLUSTERED'
  AND ISNULL(u.user_seeks + u.user_scans + u.user_lookups, 0) = 0
GROUP BY SCHEMA_NAME(o.schema_id), o.name, i.name, i.type_desc,
         u.user_seeks, u.user_scans, u.user_lookups, u.user_updates, u.last_user_update
ORDER BY u.user_updates DESC;

-- Instance uptime, for context:
SELECT sqlserver_start_time FROM sys.dm_os_sys_info;
