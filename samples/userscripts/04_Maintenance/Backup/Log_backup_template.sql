-- TEMPLATE — review the path and database, then run.
-- Only valid for databases in FULL or BULK_LOGGED recovery that already have a full backup.
DECLARE @Database   SYSNAME       = DB_NAME();
DECLARE @BackupRoot NVARCHAR(260) = N'D:\Backups\';
DECLARE @File       NVARCHAR(520) =
        @BackupRoot + @Database + N'_LOG_' + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmmss') + N'.trn';

IF (SELECT recovery_model_desc FROM sys.databases WHERE name = @Database) = 'SIMPLE'
BEGIN
    RAISERROR('Database is in SIMPLE recovery - log backups do not apply.', 16, 1);
    RETURN;
END

BACKUP LOG @Database
TO DISK = @File
WITH CHECKSUM, COMPRESSION, STATS = 10,
     NAME = N'Log backup from SSMS Toolset';

PRINT 'Backed up to ' + @File;
