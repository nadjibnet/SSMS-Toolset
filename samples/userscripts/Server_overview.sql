-- One-screen summary of the instance you are connected to.
SELECT
    @@SERVERNAME                                                   AS [server],
    SERVERPROPERTY('ProductVersion')                               AS version,
    SERVERPROPERTY('ProductLevel')                                 AS product_level,
    SERVERPROPERTY('Edition')                                      AS edition,
    DB_NAME()                                                      AS current_database,
    SUSER_SNAME()                                                  AS login,
    si.cpu_count                                                   AS cpus,
    CAST(si.physical_memory_kb / 1048576.0 AS DECIMAL(18, 1))      AS physical_memory_gb,
    si.sqlserver_start_time,
    DATEDIFF(DAY, si.sqlserver_start_time, SYSDATETIME())          AS uptime_days
FROM sys.dm_os_sys_info AS si;
