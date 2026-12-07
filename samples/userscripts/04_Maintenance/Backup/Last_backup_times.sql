-- When was each database last backed up, and how big was that backup.
SELECT
    d.name                                           AS [database],
    d.recovery_model_desc,
    MAX(CASE WHEN b.type = 'D' THEN b.backup_finish_date END) AS last_full,
    MAX(CASE WHEN b.type = 'I' THEN b.backup_finish_date END) AS last_differential,
    MAX(CASE WHEN b.type = 'L' THEN b.backup_finish_date END) AS last_log,
    CAST(MAX(CASE WHEN b.type = 'D' THEN b.backup_size END) / 1048576.0 AS DECIMAL(18, 2)) AS last_full_mb
FROM sys.databases          AS d
LEFT JOIN msdb.dbo.backupset AS b ON b.database_name = d.name
WHERE d.database_id <> 2            -- skip tempdb
GROUP BY d.name, d.recovery_model_desc
ORDER BY last_full;
