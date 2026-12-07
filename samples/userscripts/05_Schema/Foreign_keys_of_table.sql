-- Foreign keys pointing at, and out of, one table. Edit @Table, then run.
DECLARE @Table SYSNAME = N'dbo.YourTable';

SELECT
    fk.name                                                                   AS foreign_key,
    OBJECT_SCHEMA_NAME(fk.parent_object_id) + '.' + OBJECT_NAME(fk.parent_object_id)         AS from_table,
    pc.name                                                                   AS from_column,
    OBJECT_SCHEMA_NAME(fk.referenced_object_id) + '.' + OBJECT_NAME(fk.referenced_object_id) AS to_table,
    rc.name                                                                   AS to_column,
    fk.delete_referential_action_desc                                         AS on_delete,
    fk.update_referential_action_desc                                         AS on_update,
    fk.is_disabled,
    fk.is_not_trusted
FROM sys.foreign_keys            AS fk
JOIN sys.foreign_key_columns     AS fkc ON fkc.constraint_object_id = fk.object_id
JOIN sys.columns                 AS pc  ON pc.object_id = fkc.parent_object_id     AND pc.column_id = fkc.parent_column_id
JOIN sys.columns                 AS rc  ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
WHERE fk.parent_object_id     = OBJECT_ID(@Table)
   OR fk.referenced_object_id = OBJECT_ID(@Table)
ORDER BY from_table, fk.name, fkc.constraint_column_id;
