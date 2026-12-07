-- TEMPLATE — review the path and database, then run.
-- Takes a compressed, checksummed FULL backup with a timestamped file name.
DECLARE @Database   SYSNAME       = DB_NAME();
DECLARE @BackupRoot NVARCHAR(260) = N'D:\Backups\';   -- must exist and be writable by the SQL Server service
DECLARE @File       NVARCHAR(520) =
        @BackupRoot + @Database + N'_FULL_' + FORMAT(SYSDATETIME(), 'yyyyMMdd_HHmmss') + N'.bak';

BACKUP DATABASE @Database
TO DISK = @File
WITH INIT, CHECKSUM, COMPRESSION, STATS = 10,
     NAME = N'Full backup from SSMS Toolset';

PRINT 'Backed up to ' + @File;
