-- The database account of the site: it reads and writes the data, but cannot change or delete audit entries,
-- and cannot change the tables. Migrations are applied with another account, such as the one that runs this script.
-- Update-Site.ps1 runs it after the migrations. By hand, as an administrator of the database:
--
--   sqlcmd -S <server> -d <database> -E -b -v SiteAccount="IIS APPPOOL\HRMS" -i database-account.sql
--
-- SiteAccount is the Windows account that runs the site. It must not be an owner of the database (db_owner or sysadmin),
-- because an owner can take these limits away.

IF USER_ID(N'$(SiteAccount)') IS NULL
BEGIN
    IF SUSER_ID(N'$(SiteAccount)') IS NULL
        CREATE LOGIN [$(SiteAccount)] FROM WINDOWS;

    CREATE USER [$(SiteAccount)] FOR LOGIN [$(SiteAccount)];
END;

ALTER ROLE db_datareader ADD MEMBER [$(SiteAccount)];
ALTER ROLE db_datawriter ADD MEMBER [$(SiteAccount)];

-- A DENY wins over the role above.
DENY UPDATE, DELETE ON OBJECT::dbo.AuditLogs TO [$(SiteAccount)];
