<#
.SYNOPSIS
Creates the database when it is missing, applies the new migrations, and limits the account of the site. Used by Update-Site.ps1.
#>
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][string]$SiteAccount
)

. "$PSScriptRoot/Common.ps1"

$settings = Get-SiteSettings $Root
$connection = $settings.ConnectionString
$name = $settings.Database

if (-not (Test-Database $connection $name)) {
    # The same order of letters as in development, whatever the language of Windows.
    Invoke-Sql $connection "CREATE DATABASE [$name] COLLATE SQL_Latin1_General_CP1_CI_AS" -OnMaster
    Invoke-Sql $connection "ALTER DATABASE [$name] SET RECOVERY SIMPLE" -OnMaster # The daily backup is a full one.
}

$env:ConnectionStrings__Hrms = $connection # The new version runs from the release, which has no settings of its own.
Push-Location "$PSScriptRoot/site"
try {
    & ./HRMS.Web.exe --update-database
    if ($LASTEXITCODE -ne 0) {
        throw 'The migrations failed. The message is above.'
    }
}
finally {
    Pop-Location
    Remove-Item Env:ConnectionStrings__Hrms
}

Invoke-Sql $connection (Get-Content "$PSScriptRoot/database-account.sql" -Raw).Replace('$(SiteAccount)', $SiteAccount)

# The scheduled backup runs as the system, by number because its name depends on the language of Windows.
Invoke-Sql $connection @'
DECLARE @system sysname = SUSER_SNAME(0x010100000000000512000000), @sql nvarchar(max);
IF @system IS NOT NULL
BEGIN
    IF SUSER_ID(@system) IS NULL
    BEGIN
        SET @sql = N'CREATE LOGIN ' + QUOTENAME(@system) + N' FROM WINDOWS';
        EXEC (@sql);
    END;
    IF USER_ID(@system) IS NULL
    BEGIN
        SET @sql = N'CREATE USER ' + QUOTENAME(@system) + N' FOR LOGIN ' + QUOTENAME(@system);
        EXEC (@sql);
    END;
    SET @sql = N'ALTER ROLE db_backupoperator ADD MEMBER ' + QUOTENAME(@system);
    EXEC (@sql);
END;
'@
