<#
.SYNOPSIS
Tests a backup, or puts it back.

.DESCRIPTION
Without -Replace it only tests: it restores the database under another name, checks it, looks for the photos, and removes it.
With -Replace the site goes back to the day of the backup. What was entered after it is lost, so a backup of today is made first.

.PARAMETER Backup
The folder of the backup, for example C:\HRMS\backups\2026-12-28_020000. Without it, the newest one.
#>
param(
    [string]$Backup,
    [switch]$Replace,
    [string]$Root = 'C:\HRMS'
)

. "$PSScriptRoot/Common.ps1"

$settings = Get-SiteSettings $Root
$connection = $settings.ConnectionString
$name = $settings.Database

if (-not $Backup) {
    $newest = Get-Backups $Root | Select-Object -Last 1
    if (-not $newest) {
        throw 'There are no backups yet.'
    }

    $Backup = $newest.Path
}

$file = Join-Path $Backup 'database.bak'
if (-not (Test-Path $file)) {
    throw "$file does not exist."
}

function Restore-Database([string]$As) {
    $folder = (Invoke-Sql $connection "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(260)) AS Folder" -OnMaster).Folder
    $moves = foreach ($part in Invoke-Sql $connection "RESTORE FILELISTONLY FROM DISK = N'$file'" -OnMaster) {
        $extension = if ($part.Type -eq 'L') { '_log.ldf' } else { '.mdf' }
        "MOVE N'$($part.LogicalName)' TO N'$folder$As$extension'"
    }

    Invoke-Sql $connection "RESTORE DATABASE [$As] FROM DISK = N'$file' WITH REPLACE, CHECKSUM, $($moves -join ', ')" -OnMaster
}

if (-not $Replace) {
    $test = "${name}_RestoreTest"
    Write-Step "Testing $Backup"
    try {
        Restore-Database $test
        Invoke-Sql $connection "DBCC CHECKDB ([$test]) WITH NO_INFOMSGS" -OnMaster
        $counts = Invoke-Sql $connection "SELECT (SELECT COUNT(*) FROM [$test].dbo.Employees) AS Employees, (SELECT COUNT(*) FROM [$test].dbo.AuditLogs) AS AuditLogs" -OnMaster
        $photos = @(Invoke-Sql $connection "SELECT PhotoPath AS Name FROM [$test].dbo.Employees WHERE PhotoPath IS NOT NULL" -OnMaster)
        $missing = @($photos | Where-Object { -not (Test-Path (Join-Path $Backup "photos/$($_.Name)")) })
    }
    finally {
        Invoke-Sql $connection "DROP DATABASE IF EXISTS [$test]" -OnMaster
    }

    Write-Step "The backup is good: $($counts.Employees) employees, $($counts.AuditLogs) audit entries, $($photos.Count) photos ($($missing.Count) missing)"
    return
}

$answer = Read-Host "This replaces the data of the site with the backup $(Split-Path $Backup -Leaf). Type $name to continue"
if ($answer -ne $name) {
    Write-Step 'Nothing was changed.'
    return
}

if (Test-Database $connection $name) {
    & "$PSScriptRoot/Backup-Site.ps1" -Root $Root -KeepDays 36500 # Deletes nothing, so the chosen backup stays too.
}

Stop-Site
if (Test-Database $connection $name) {
    Invoke-Sql $connection "ALTER DATABASE [$name] SET SINGLE_USER WITH ROLLBACK IMMEDIATE" -OnMaster
}

Restore-Database $name
Invoke-Sql $connection "ALTER DATABASE [$name] SET MULTI_USER" -OnMaster
Copy-Folder (Join-Path $Backup 'photos') $settings.PhotoFolder
Start-Site $settings.HostName
Write-Step 'Done'
