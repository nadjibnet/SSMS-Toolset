-- Where does a column name appear? Edit @Search, then run.
DECLARE @Search SYSNAME = N'%id%';

SELECT
    SCHEMA_NAME(o.schema_id)        AS [schema],
    o.name                          AS [object],
    o.type_desc                     AS object_type,
    c.name                          AS [column],
    TYPE_NAME(c.user_type_id)
        + CASE
              WHEN TYPE_NAME(c.user_type_id) IN ('varchar', 'char', 'varbinary', 'binary')
                   THEN '(' + CASE WHEN c.max_length = -1 THEN 'max'
                                   ELSE CONVERT(VARCHAR(10), c.max_length) END + ')'
              WHEN TYPE_NAME(c.user_type_id) IN ('nvarchar', 'nchar')
                   THEN '(' + CASE WHEN c.max_length = -1 THEN 'max'
                                   ELSE CONVERT(VARCHAR(10), c.max_length / 2) END + ')'
              WHEN TYPE_NAME(c.user_type_id) IN ('decimal', 'numeric')
                   THEN '(' + CONVERT(VARCHAR(10), c.precision) + ',' + CONVERT(VARCHAR(10), c.scale) + ')'
              ELSE ''
          END                       AS data_type,
    c.is_nullable,
    c.is_identity
FROM sys.columns AS c
JOIN sys.objects AS o ON o.object_id = c.object_id
WHERE o.is_ms_shipped = 0
  AND o.type IN ('U', 'V')
  AND c.name LIKE @Search
ORDER BY [schema], [object], c.column_id;
