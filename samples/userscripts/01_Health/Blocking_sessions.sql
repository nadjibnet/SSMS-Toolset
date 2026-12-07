-- Who is blocking whom right now, slowest waiter first.
SELECT
    r.session_id,
    r.blocking_session_id,
    r.wait_type,
    CAST(r.wait_time / 1000.0 AS DECIMAL(18, 1)) AS wait_seconds,
    r.status,
    DB_NAME(r.database_id)                       AS [database],
    s.login_name,
    s.host_name,
    s.program_name,
    t.text                                       AS running_sql
FROM sys.dm_exec_requests  AS r
JOIN sys.dm_exec_sessions  AS s ON s.session_id = r.session_id
OUTER APPLY sys.dm_exec_sql_text(r.sql_handle) AS t
WHERE r.blocking_session_id <> 0
ORDER BY r.wait_time DESC;
