<#
.SYNOPSIS
Saves the database, the photos and the settings in a new folder under "backups", then deletes the backups older than KeepDays.
Runs every day by itself. A failure is written in the Event Log.
#>
param(
    [string]$Root = 'C:\HRMS',
    [int]$KeepDays = 14
)

. "$PSScriptRoot/Common.ps1"

$folder = Join-Path $Root "backups/$([DateTime]::Now.ToString($BackupName, [Globalization.CultureInfo]::InvariantCulture))"

try {
    $settings = Get-SiteSettings $Root
    New-Item $folder -ItemType Directory | Out-Null

    $file = Join-Path $folder 'database.bak'
    Invoke-Sql $settings.ConnectionString "BACKUP DATABASE [$($settings.Database)] TO DISK = N'$file' WITH INIT, CHECKSUM"

    # After the database: a photo added meanwhile is an extra file, not a missing one.
    Copy-Item $settings.PhotoFolder (Join-Path $folder 'photos') -Recurse
    Copy-Item $settings.Path $folder
}
catch {
    if (Test-Path $folder) {
        Remove-Item $folder -Recurse # Half a backup is worse than none.
    }

    if (Get-Command Write-EventLog -ErrorAction SilentlyContinue) {
        Write-EventLog -LogName Application -Source $SiteName -EntryType Error -EventId 1 -Message "The backup failed. $($_.Exception.Message)"
    }

    throw
}

Get-Backups $Root | Where-Object Made -LT ([DateTime]::Now.AddDays(-$KeepDays)) | ForEach-Object { Remove-Item $_.Path -Recurse }

Write-Step "Backup: $folder"
