# What the other scripts share. For Windows PowerShell 5.1, which every Windows has.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$SiteName = 'HRMS' # The site and its application pool in IIS, and the source in the Event Log.

$BackupName = 'yyyy-MM-dd_HHmmss'

function Write-Step([string]$Text) {
    Write-Host "- $Text"
}

# The settings of the installed site: the one place that knows the database, the photo folder and the host name.
function Get-SiteSettings([string]$Root) {
    $path = Join-Path $Root 'site/appsettings.Production.json'
    if (-not (Test-Path $path)) {
        throw "$path is missing. Run Install-Server.ps1 first."
    }

    $settings = Get-Content $path -Raw | ConvertFrom-Json
    $connection = New-Object System.Data.SqlClient.SqlConnectionStringBuilder $settings.ConnectionStrings.Hrms
    [pscustomobject]@{
        Path             = $path
        HostName         = $settings.AllowedHosts.Split(';')[0]
        ConnectionString = $settings.ConnectionStrings.Hrms
        Database         = $connection.InitialCatalog
        PhotoFolder      = $settings.Hrms.PhotoFolder
    }
}

# Runs SQL on one connection and returns the rows. "GO" on its own line separates batches, as in sqlcmd.
function Invoke-Sql([string]$ConnectionString, [string]$Sql, [switch]$OnMaster) {
    $builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder $ConnectionString
    if ($OnMaster) {
        $builder['Initial Catalog'] = 'master'
    }

    $builder['Pooling'] = $false # A kept connection would block a restore.
    $connection = New-Object System.Data.SqlClient.SqlConnection $builder.ConnectionString
    $connection.Open()
    try {
        foreach ($batch in [regex]::Split($Sql, '(?im)^\s*GO\s*$')) {
            if ($batch.Trim()) {
                $command = $connection.CreateCommand()
                $command.CommandText = $batch
                $command.CommandTimeout = 0
                $table = New-Object System.Data.DataTable
                (New-Object System.Data.SqlClient.SqlDataAdapter $command).Fill($table) | Out-Null
                $table.Rows
            }
        }
    }
    finally {
        $connection.Dispose()
    }
}

# From the oldest to the newest. A folder with another name is not ours.
function Get-Backups([string]$Root) {
    $culture = [Globalization.CultureInfo]::InvariantCulture # Always the same calendar and digits.
    foreach ($folder in Get-ChildItem (Join-Path $Root 'backups') -Directory | Sort-Object Name) {
        $made = [DateTime]::MinValue
        if ([DateTime]::TryParseExact($folder.Name, $BackupName, $culture, 'None', [ref]$made)) {
            [pscustomobject]@{ Path = $folder.FullName; Made = $made }
        }
    }
}

function Test-Database([string]$ConnectionString, [string]$Database) {
    $row = Invoke-Sql $ConnectionString "SELECT DB_ID(N'$Database') AS Id" -OnMaster
    $row.Id -isnot [DBNull]
}

# Copies a folder and removes what is not in the source any more, except the files in $Keep.
function Copy-Folder([string]$From, [string]$To, [string[]]$Keep = @()) {
    $options = @('/MIR', '/R:5', '/W:2', '/NFL', '/NDL', '/NJH', '/NJS', '/NP')
    if ($Keep) {
        $options += @('/XF') + $Keep
    }

    robocopy $From $To @options | Out-Null
    if ($LASTEXITCODE -ge 8) { # Below 8 is success.
        throw "Copying $From to $To failed (robocopy $LASTEXITCODE)."
    }

    $global:LASTEXITCODE = 0
}

function Stop-Site {
    Import-Module WebAdministration
    if ((Get-WebAppPoolState $SiteName).Value -ne 'Stopped') {
        Stop-WebAppPool $SiteName
    }

    for ($i = 0; (Get-WebAppPoolState $SiteName).Value -ne 'Stopped'; $i++) {
        if ($i -eq 60) {
            throw 'The site did not stop within a minute.'
        }

        Start-Sleep -Seconds 1
    }
}

function Start-Site([string]$HostName) {
    Import-Module WebAdministration
    Start-WebAppPool $SiteName

    # The first answer takes a few seconds. An error page counts as a problem.
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $address = "https://$HostName/Account/Login"
    for ($i = 1; ; $i++) {
        try {
            Invoke-WebRequest $address -UseBasicParsing -TimeoutSec 30 | Out-Null
            Write-Step "The site answers at $address"
            return
        }
        catch {
            if ($i -eq 10) {
                throw "The site does not answer at ${address}: $($_.Exception.Message) The reason is in the Event Log (Windows Logs > Application)."
            }

            Start-Sleep -Seconds 3
        }
    }
}
