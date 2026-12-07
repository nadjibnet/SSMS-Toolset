-- What does this object depend on, and what depends on it? Edit @Object, then run.
DECLARE @Object SYSNAME = N'dbo.YourProcedure';

SELECT
    'depends on'                                                              AS direction,
    OBJECT_SCHEMA_NAME(d.referencing_id) + '.' + OBJECT_NAME(d.referencing_id) AS [object],
    ISNULL(d.referenced_schema_name, 'dbo') + '.' + d.referenced_entity_name   AS other_object,
    o.type_desc                                                               AS other_type
FROM sys.sql_expression_dependencies AS d
LEFT JOIN sys.objects AS o
       ON o.object_id = OBJECT_ID(ISNULL(d.referenced_schema_name, 'dbo') + '.' + d.referenced_entity_name)
WHERE d.referencing_id = OBJECT_ID(@Object)

UNION ALL

SELECT
    'used by',
    ISNULL(d.referenced_schema_name, 'dbo') + '.' + d.referenced_entity_name,
    OBJECT_SCHEMA_NAME(d.referencing_id) + '.' + OBJECT_NAME(d.referencing_id),
    o.type_desc
FROM sys.sql_expression_dependencies AS d
LEFT JOIN sys.objects AS o ON o.object_id = d.referencing_id
WHERE d.referenced_id = OBJECT_ID(@Object)
ORDER BY direction, other_object;
