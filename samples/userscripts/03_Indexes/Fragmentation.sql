-- Fragmented indexes worth looking at: at least 1 MB and 10% fragmentation.
DECLARE @MinPages        INT = 128;   -- 128 pages = 1 MB
DECLARE @MinFragPercent  INT = 10;

SELECT
    SCHEMA_NAME(o.schema_id)                             AS [schema],
    o.name                                               AS [table],
    i.name                                               AS [index],
    i.type_desc                                          AS index_type,
    CAST(ips.avg_fragmentation_in_percent AS DECIMAL(5, 1)) AS fragmentation_pct,
    ips.page_count,
    CAST(ips.page_count * 8.0 / 1024 AS DECIMAL(18, 2))  AS size_mb
FROM sys.dm_db_index_physical_stats(DB_ID(), NULL, NULL, NULL, 'LIMITED') AS ips
JOIN sys.indexes AS i ON i.object_id = ips.object_id AND i.index_id = ips.index_id
JOIN sys.objects AS o ON o.object_id = ips.object_id
WHERE o.is_ms_shipped = 0
  AND i.name IS NOT NULL
  AND ips.page_count >= @MinPages
  AND ips.avg_fragmentation_in_percent >= @MinFragPercent
ORDER BY ips.avg_fragmentation_in_percent DESC;
