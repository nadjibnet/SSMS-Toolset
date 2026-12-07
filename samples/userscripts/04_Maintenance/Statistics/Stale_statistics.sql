-- Statistics that have not been updated recently or have seen many modifications.
SELECT
    SCHEMA_NAME(o.schema_id)                AS [schema],
    o.name                                  AS [table],
    s.name                                  AS [statistic],
    sp.last_updated,
    sp.rows,
    sp.rows_sampled,
    sp.modification_counter,
    CASE WHEN sp.rows > 0
         THEN CAST(100.0 * sp.modification_counter / sp.rows AS DECIMAL(5, 1))
    END                                     AS modified_pct
FROM sys.stats AS s
JOIN sys.objects AS o ON o.object_id = s.object_id
CROSS APPLY sys.dm_db_stats_properties(s.object_id, s.stats_id) AS sp
WHERE o.is_ms_shipped = 0
  AND sp.rows > 0
ORDER BY sp.modification_counter DESC;
