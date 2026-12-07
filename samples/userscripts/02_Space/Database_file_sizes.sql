-- Data and log files of the current database: allocated, used, free and growth.
SELECT
    f.name                                                                   AS logical_name,
    f.type_desc,
    f.physical_name,
    CAST(f.size * 8.0 / 1024 AS DECIMAL(18, 2))                              AS size_mb,
    CAST(FILEPROPERTY(f.name, 'SpaceUsed') * 8.0 / 1024 AS DECIMAL(18, 2))   AS used_mb,
    CAST((f.size - FILEPROPERTY(f.name, 'SpaceUsed')) * 8.0 / 1024 AS DECIMAL(18, 2)) AS free_mb,
    CASE f.max_size
        WHEN -1 THEN 'unlimited'
        WHEN  0 THEN 'no growth'
        ELSE CONVERT(VARCHAR(20), CAST(f.max_size * 8.0 / 1024 AS DECIMAL(18, 2))) + ' MB'
    END                                                                      AS max_size,
    CASE
        WHEN f.is_percent_growth = 1 THEN CONVERT(VARCHAR(10), f.growth) + ' %'
        ELSE CONVERT(VARCHAR(20), CAST(f.growth * 8.0 / 1024 AS DECIMAL(18, 2))) + ' MB'
    END                                                                      AS growth
FROM sys.database_files AS f
ORDER BY f.type_desc, f.name;
