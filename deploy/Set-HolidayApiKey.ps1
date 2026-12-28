<#
.SYNOPSIS
Saves the key of Calendarific for the suggested holidays. Optional: without a key the rest of the site works.
The key is kept in the settings of IIS, which only administrators can read, and is not shown while typing.
#>
#Requires -RunAsAdministrator
. "$PSScriptRoot\Common.ps1"
Import-Module WebAdministration

$typed = Read-Host 'API key (not shown)' -AsSecureString
$key = (New-Object Net.NetworkCredential '', $typed).Password
if (-not $key) {
    throw 'Nothing was typed.'
}

$name = 'Hrms__HolidayApi__ApiKey'
$at = @{
    PSPath = 'MACHINE/WEBROOT/APPHOST'
    Filter = "system.applicationHost/applicationPools/add[@name='$SiteName']/environmentVariables"
}
Remove-WebConfigurationProperty @at -Name . -AtElement @{ name = $name } -ErrorAction SilentlyContinue
Add-WebConfigurationProperty @at -Name . -Value @{ name = $name; value = $key }
Restart-WebAppPool $SiteName
Write-Step 'Saved.'
