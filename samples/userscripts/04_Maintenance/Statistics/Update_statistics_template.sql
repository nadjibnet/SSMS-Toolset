-- Generates (does NOT run) UPDATE STATISTICS statements for the tables
-- with the most modifications since their last statistics update.
SELECT DISTINCT
    'UPDATE STATISTICS ' + QUOTENAME(SCHEMA_NAME(o.schema_id)) + '.' + QUOTENAME(o.name)
        + ' WITH FULLSCAN;' AS command
FROM sys.stats AS s
JOIN sys.objects AS o ON o.object_id = s.object_id
CROSS APPLY sys.dm_db_stats_properties(s.object_id, s.stats_id) AS sp
WHERE o.is_ms_shipped = 0
  AND sp.modification_counter > 1000;
