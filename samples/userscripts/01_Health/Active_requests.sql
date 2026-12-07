-- Everything user sessions are executing at this instant, longest running first.
SELECT
    r.session_id,
    r.status,
    r.command,
    DB_NAME(r.database_id)                                  AS [database],
    r.cpu_time                                              AS cpu_ms,
    CAST(r.total_elapsed_time / 1000.0 AS DECIMAL(18, 1))   AS elapsed_seconds,
    r.logical_reads,
    r.writes,
    r.percent_complete,
    s.login_name,
    s.host_name,
    s.program_name,
    SUBSTRING(
        t.text,
        (r.statement_start_offset / 2) + 1,
        ((CASE r.statement_end_offset
              WHEN -1 THEN DATALENGTH(t.text)
              ELSE r.statement_end_offset
          END - r.statement_start_offset) / 2) + 1)         AS current_statement
FROM sys.dm_exec_requests AS r
JOIN sys.dm_exec_sessions AS s ON s.session_id = r.session_id
OUTER APPLY sys.dm_exec_sql_text(r.sql_handle) AS t
WHERE r.session_id <> @@SPID
  AND s.is_user_process = 1
ORDER BY r.total_elapsed_time DESC;
