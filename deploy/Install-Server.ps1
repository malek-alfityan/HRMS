<#
.SYNOPSIS
Prepares a Windows computer for the site: IIS, folders, settings, certificate and the daily backup.
It can run again without harm: it adds only what is missing.

.PARAMETER HostName
The name in the address, for example hrms.company.com.

.PARAMETER CertificateThumbprint
The certificate of that name, already in the store "Personal" of the computer. Without it the script makes one that only
this computer trusts, and the site opens only on this computer: for a trial.
#>
#Requires -RunAsAdministrator
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9.-]+$')][string]$HostName,
    [string]$CertificateThumbprint,
    [string]$SqlServer = '.\SQLEXPRESS',
    [string]$Database = 'HrmsProd',
    [string]$Root = 'C:\HRMS'
)

. "$PSScriptRoot\Common.ps1"

$isTrial = -not $CertificateThumbprint
$account = "IIS AppPool\$SiteName"
$administrators = '*S-1-5-32-544' # By number, because the names depend on the language of Windows.
$system = '*S-1-5-18'

function Grant-Access([string]$Folder, [string[]]$Rights) {
    icacls $Folder /grant:r @Rights | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Setting the permissions of $Folder failed."
    }
}

Write-Step 'IIS'
$isNewIis = -not (Get-Service W3SVC -ErrorAction SilentlyContinue)
$features = 'IIS-WebServer', 'IIS-ApplicationInit', 'IIS-RequestFiltering', 'IIS-ManagementConsole', 'IIS-ManagementScriptingTools'
foreach ($feature in $features) {
    if ((Get-WindowsOptionalFeature -Online -FeatureName $feature).State -ne 'Enabled') {
        Enable-WindowsOptionalFeature -Online -FeatureName $feature -All -NoRestart | Out-Null
    }
}

if (-not (Test-Path "$env:ProgramFiles\IIS\Asp.Net Core Module\V2\aspnetcorev2.dll")) {
    throw 'Install the ".NET 10 Hosting Bundle" from https://dotnet.microsoft.com/download/dotnet/10.0 and run this script again. If it was installed before IIS, run its installer again and choose Repair.'
}

Write-Step 'SQL Server'
$connection = "Server=$SqlServer;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True"
try {
    Invoke-Sql $connection 'SELECT 1 AS Ok' -OnMaster | Out-Null
}
catch {
    throw "SQL Server does not answer at $SqlServer. Install SQL Server Express, or give another name with -SqlServer. $($_.Exception.Message)"
}

Import-Module WebAdministration

Write-Step 'The site in IIS'
if (-not (Test-Path "IIS:\AppPools\$SiteName")) {
    New-WebAppPool $SiteName | Out-Null
}

$pool = "IIS:\AppPools\$SiteName"
Set-ItemProperty $pool managedRuntimeVersion ''
Set-ItemProperty $pool startMode AlwaysRunning # The notifications come from work inside the site, also when nobody opens it.
Set-ItemProperty $pool processModel.idleTimeout ([TimeSpan]::Zero)
Set-ItemProperty $pool recycling.periodicRestart.time ([TimeSpan]::Zero)
Set-ItemProperty $pool processModel.loadUserProfile $true # Keeps the keys of the sign-in cookies, so a restart signs nobody out.
Set-ItemProperty $pool processModel.setProfileEnvironment $true

Write-Step "The folder $Root"
foreach ($folder in 'site', 'photos', 'backups', 'scripts') {
    New-Item (Join-Path $Root $folder) -ItemType Directory -Force | Out-Null
}

# Personal data, and scripts that run as the system: nobody else may open the folder.
icacls $Root /inheritance:r | Out-Null
Grant-Access $Root "${administrators}:(OI)(CI)F", "${system}:(OI)(CI)F"
Grant-Access "$Root\site" "${account}:(OI)(CI)RX"
Grant-Access "$Root\photos" "${account}:(OI)(CI)M"
$instance = if ($SqlServer.Contains('\')) { 'MSSQL$' + $SqlServer.Split('\')[1] } else { 'MSSQLSERVER' }
Grant-Access "$Root\backups" "NT SERVICE\${instance}:(OI)(CI)M" # SQL Server writes the backup file itself.

$settingsPath = "$Root\site\appsettings.Production.json"
if (-not (Test-Path $settingsPath)) {
    $settings = Get-Content "$PSScriptRoot\appsettings.Production.example.json" -Raw | ConvertFrom-Json
    $settings.AllowedHosts = $HostName
    $settings.ConnectionStrings.Hrms = $connection
    $settings.Hrms.PhotoFolder = "$Root\photos"
    [IO.File]::WriteAllText($settingsPath, ($settings | ConvertTo-Json -Depth 5))
}

if ($isTrial) {
    Write-Step 'A certificate for this computer only'
    $friendlyName = "$SiteName trial ($HostName)"
    $certificate = Get-ChildItem Cert:\LocalMachine\My |
        Where-Object { $_.FriendlyName -eq $friendlyName -and $_.NotAfter -gt (Get-Date).AddDays(30) } | Select-Object -First 1
    if (-not $certificate) {
        $certificate = New-SelfSignedCertificate -DnsName $HostName -FriendlyName $friendlyName -Type SSLServerAuthentication `
            -CertStoreLocation Cert:\LocalMachine\My -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(2)
        $trusted = New-Object System.Security.Cryptography.X509Certificates.X509Store 'Root', 'LocalMachine'
        $trusted.Open('ReadWrite')
        $trusted.Add((New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 (, $certificate.RawData))) # Without the private key.
        $trusted.Close()
    }

    $CertificateThumbprint = $certificate.Thumbprint

    $hosts = "$env:SystemRoot\System32\drivers\etc\hosts"
    if (-not (Select-String -Path $hosts -Pattern "^\s*127\.0\.0\.1\s+$([regex]::Escape($HostName))\s*$" -Quiet)) {
        Add-Content $hosts "`r`n127.0.0.1 $HostName"
    }
}

$address = if ($isTrial) { '127.0.0.1' } else { '*' } # 127.0.0.1: other computers cannot reach it.
if (-not (Get-Website | Where-Object Name -eq $SiteName)) {
    New-Website $SiteName -PhysicalPath "$Root\site" -ApplicationPool $SiteName `
        -IPAddress $address -Port 443 -HostHeader $HostName -Ssl -SslFlags 1 | Out-Null
    New-WebBinding $SiteName -Protocol http -IPAddress $address -Port 80 -HostHeader $HostName # Only to send the user to https.
}

(Get-WebBinding $SiteName -Protocol https).AddSslCertificate($CertificateThumbprint, 'My')
Set-ItemProperty "IIS:\Sites\$SiteName" applicationDefaults.preloadEnabled $true
Set-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Location $SiteName `
    -Filter 'system.webServer/security/authentication/anonymousAuthentication' -Name userName -Value '' # Files are read as the site's account.

if ($isNewIis -and (Get-Website | Where-Object Name -eq 'Default Web Site')) {
    Stop-Website 'Default Web Site' # The sample page of IIS.
    Set-ItemProperty 'IIS:\Sites\Default Web Site' serverAutoStart $false
}

Write-Step 'The Event Log'
if (-not [Diagnostics.EventLog]::SourceExists($SiteName)) {
    New-EventLog -LogName Application -Source $SiteName
}

Write-Step 'The backup, every day at 2:00'
Copy-Item "$PSScriptRoot\Common.ps1", "$PSScriptRoot\Backup-Site.ps1", "$PSScriptRoot\Restore-Site.ps1" "$Root\scripts"
$action = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$Root\scripts\Backup-Site.ps1`" -Root `"$Root`""
$options = New-ScheduledTaskSettingsSet -StartWhenAvailable # When the computer was off at 2:00.
Register-ScheduledTask "$SiteName backup" -Action $action -Trigger (New-ScheduledTaskTrigger -Daily -At '02:00') -Settings $options `
    -Principal (New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -RunLevel Highest) -Force | Out-Null

Write-Step 'Done. Next: Update-Site.ps1'
