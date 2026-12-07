-- Top cumulative waits since the last service restart, benign waits filtered out.
SELECT TOP (20)
    w.wait_type,
    w.waiting_tasks_count,
    CAST(w.wait_time_ms / 1000.0 AS DECIMAL(18, 1))                        AS wait_seconds,
    CAST((w.wait_time_ms - w.signal_wait_time_ms) / 1000.0 AS DECIMAL(18, 1)) AS resource_seconds,
    CAST(w.signal_wait_time_ms / 1000.0 AS DECIMAL(18, 1))                 AS signal_seconds,
    CAST(w.max_wait_time_ms / 1000.0 AS DECIMAL(18, 1))                    AS max_wait_seconds
FROM sys.dm_os_wait_stats AS w
WHERE w.waiting_tasks_count > 0
  AND w.wait_type NOT IN (
        'CLR_SEMAPHORE', 'LAZYWRITER_SLEEP', 'RESOURCE_QUEUE', 'SLEEP_TASK',
        'SLEEP_SYSTEMTASK', 'SQLTRACE_BUFFER_FLUSH', 'WAITFOR', 'LOGMGR_QUEUE',
        'CHECKPOINT_QUEUE', 'REQUEST_FOR_DEADLOCK_SEARCH', 'XE_TIMER_EVENT',
        'BROKER_TO_FLUSH', 'BROKER_TASK_STOP', 'CLR_MANUAL_EVENT', 'CLR_AUTO_EVENT',
        'DISPATCHER_QUEUE_SEMAPHORE', 'FT_IFTS_SCHEDULER_IDLE_WAIT', 'XE_DISPATCHER_WAIT',
        'XE_DISPATCHER_JOIN', 'SQLTRACE_INCREMENTAL_FLUSH_SLEEP', 'DIRTY_PAGE_POLL',
        'HADR_FILESTREAM_IOMGR_IOCOMPLETION', 'SP_SERVER_DIAGNOSTICS_SLEEP')
ORDER BY w.wait_time_ms DESC;
