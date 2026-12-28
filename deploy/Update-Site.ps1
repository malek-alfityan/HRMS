<#
.SYNOPSIS
Puts this release on the server: the first time and for every new version. It makes a backup first, updates the database,
then the files. The settings and the photos stay as they are.
#>
#Requires -RunAsAdministrator
param([string]$Root = 'C:\HRMS')

. "$PSScriptRoot\Common.ps1"

$settings = Get-SiteSettings $Root
$isNew = -not (Test-Database $settings.ConnectionString $settings.Database)

if (-not $isNew) {
    & "$PSScriptRoot\Backup-Site.ps1" -Root $Root
}

Write-Step 'Stopping the site'
Stop-Site

try {
    Write-Step 'Updating the database'
    & "$PSScriptRoot\Update-Database.ps1" -Root $Root -SiteAccount "IIS APPPOOL\$SiteName"
}
catch {
    if (-not $isNew) {
        Start-Site $settings.HostName # The files are still the old ones, so the old version goes on.
    }

    throw
}

Write-Step 'Copying the files'
Copy-Folder "$PSScriptRoot\site" "$Root\site" -Keep 'appsettings.Production.json'
Copy-Item "$PSScriptRoot\Common.ps1", "$PSScriptRoot\Backup-Site.ps1", "$PSScriptRoot\Restore-Site.ps1" "$Root\scripts"

Write-Step 'Starting the site'
Start-Site $settings.HostName

if ($isNew) {
    Write-Step "Next, add the first accounts: cd $Root\site; .\HRMS.Web.exe --setup"
}
