-- Generates (does NOT run) ALTER INDEX statements for fragmented indexes:
-- REORGANIZE between 10-30%, REBUILD above 30%.
-- Read the output, then copy the statements you actually want into a new query.
DECLARE @MinPages INT = 128;   -- 128 pages = 1 MB

SELECT
    CAST(ips.avg_fragmentation_in_percent AS DECIMAL(5, 1)) AS fragmentation_pct,
    ips.page_count,
    'ALTER INDEX ' + QUOTENAME(i.name)
        + ' ON ' + QUOTENAME(SCHEMA_NAME(o.schema_id)) + '.' + QUOTENAME(o.name)
        + CASE WHEN ips.avg_fragmentation_in_percent > 30
               THEN ' REBUILD WITH (ONLINE = OFF, SORT_IN_TEMPDB = ON);'
               ELSE ' REORGANIZE;'
          END AS command
FROM sys.dm_db_index_physical_stats(DB_ID(), NULL, NULL, NULL, 'LIMITED') AS ips
JOIN sys.indexes AS i ON i.object_id = ips.object_id AND i.index_id = ips.index_id
JOIN sys.objects AS o ON o.object_id = ips.object_id
WHERE o.is_ms_shipped = 0
  AND i.name IS NOT NULL
  AND ips.page_count >= @MinPages
  AND ips.avg_fragmentation_in_percent >= 10
ORDER BY ips.avg_fragmentation_in_percent DESC;
