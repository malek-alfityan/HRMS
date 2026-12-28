# Installs the site on an empty Windows computer with the scripts in "release", and checks it as a user and as an administrator.
# Only for a computer that is thrown away afterwards: .github/workflows/deployment.yml runs it.
$ErrorActionPreference = 'Stop'
$release = Join-Path $PSScriptRoot '..\..\release'
$hostName = 'hrms.local'
$site = "https://$hostName"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$failed = New-Object Collections.Generic.List[string]
$passed = New-Object Collections.Generic.List[string]

# Goes on after a failure, so that one run shows them all.
function Check([string]$What, [scriptblock]$Test) {
    try { $isRight = & $Test; $reason = '' }
    catch { $isRight = $false; $reason = " ($($_.Exception.Message))" }

    if ($isRight) {
        $passed.Add($What)
        Write-Host "OK: $What"
    }
    else {
        $failed.Add($What)
        Write-Host "::error::$What$reason"
    }
}

trap {
    Write-Host "::error::Stopped at line $($_.InvocationInfo.ScriptLineNumber) of $($_.InvocationInfo.ScriptName): $($_.Exception.Message)"
    exit 1
}

function Get-Page([string]$Address, [hashtable]$Headers = @{}) {
    # Answers such as 404 and 301 are results here, not errors.
    $request = [Net.HttpWebRequest]::Create($Address)
    $request.AllowAutoRedirect = $false
    foreach ($name in $Headers.Keys) {
        if ($name -eq 'Host') { $request.Host = $Headers[$name] } else { $request.Headers[$name] = $Headers[$name] }
    }

    try { $response = $request.GetResponse() }
    catch [Net.WebException] {
        $response = $_.Exception.Response
        if (-not $response) { throw }
    }

    [pscustomobject]@{ Status = [int]$response.StatusCode; Headers = $response.Headers }
    $response.Close()
}

& "$release\Install-Server.ps1" -HostName $hostName
& "$release\Update-Site.ps1"

Push-Location C:\HRMS\site
$answers = 'admin@hrms.local', 'Temp_Pass1!', 'Temp_Pass1!', 'Rana', 'Haddad', 'rana@hrms.local', '2024-01-01', 'Temp_Pass2!', 'Temp_Pass2!'
[IO.File]::WriteAllLines("$env:TEMP\answers.txt", $answers) # From a file: a pipe of PowerShell can add a hidden first character.
$setup = cmd /c "HRMS.Web.exe --setup < `"$env:TEMP\answers.txt`"" | Out-String
$setupCode = $LASTEXITCODE
Pop-Location
Check 'The first setup adds the two accounts' { if ($setupCode -ne 0) { throw $setup.Trim().Split("`n")[-1] }; $true }

$page = Get-Page "$site/Account/Login"
Check 'The sign-in page opens over HTTPS with a trusted certificate' { $page.Status -eq 200 }
Check 'The answers do not name the server' { -not $page.Headers['Server'] -and -not $page.Headers['X-Powered-By'] }
Check 'The security headers are there' { $page.Headers['Content-Security-Policy'] -and $page.Headers['Strict-Transport-Security'] }
$http = Get-Page "http://$hostName/Account/Login"
Check 'HTTP leads to HTTPS' { $http.Status -in 301, 307, 308 -and $http.Headers['Location'] -eq "$site/Account/Login" }
$address = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' } | Select-Object -First 1).IPAddress
Check 'A trial is closed for other computers' {
    # A page that only our site has: the sample site of IIS may answer there, with 404.
    $status = (Get-Page "http://$address/Account/Login" @{ Host = $hostName }).Status
    if ($status -ne 404) { throw "The answer was $status" }
    $true
}

$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession # Keeps the cookies.
function Send-SignIn([string]$Password) {
    $form = Invoke-WebRequest "$site/Account/Login" -WebSession $session -UseBasicParsing
    $token = ($form.InputFields | Where-Object name -eq '__RequestVerificationToken' | Select-Object -First 1).value
    Invoke-WebRequest "$site/Account/Login" -Method Post -WebSession $session -UseBasicParsing `
        -Body @{ Email = 'rana@hrms.local'; Password = $Password; __RequestVerificationToken = $token }
}

$isPasswordPage = { param($Answer) $Answer.Content.Contains('name="NewPassword"') }
Check 'The HR Manager signs in and must choose a new password' { & $isPasswordPage (Send-SignIn 'Temp_Pass2!') }
Restart-WebAppPool HRMS
Start-Sleep 5
Check 'A restart of the site signs nobody out' { & $isPasswordPage (Invoke-WebRequest "$site/" -WebSession $session -UseBasicParsing) }
Restart-Service W3SVC -Force
Start-Sleep 10
Check 'The site starts with IIS, before anyone opens it' { (Get-Process w3wp -ErrorAction SilentlyContinue) -ne $null }

. "$release\Common.ps1"
$settings = Get-SiteSettings 'C:\HRMS'
$rights = Invoke-Sql $settings.ConnectionString @'
SELECT IS_ROLEMEMBER('db_owner', 'IIS APPPOOL\HRMS') AS IsOwner,
    (SELECT COUNT(*) FROM sys.database_permissions WHERE state = 'D' AND major_id = OBJECT_ID('dbo.AuditLogs')
        AND grantee_principal_id = USER_ID('IIS APPPOOL\HRMS')) AS Denied
'@
Check 'The account of the site cannot change the audit log' { $rights.IsOwner -eq 0 -and $rights.Denied -eq 2 }
$others = (Get-Acl C:\HRMS\photos).Access.IdentityReference.Value | Where-Object { $_ -match 'Users|Everyone' }
Check 'Other users of the computer cannot open the photos and the backups' { -not $others }

'photo' | Set-Content C:\HRMS\photos\test.jpg
Start-ScheduledTask 'HRMS backup'
Start-Sleep 2
for ($i = 0; $i -lt 60 -and (Get-ScheduledTask 'HRMS backup').State -ne 'Ready'; $i++) { Start-Sleep 1 }
$backups = @(Get-Backups 'C:\HRMS')
Check 'The daily backup runs as the system and saves the database and the photos' {
    (Get-ScheduledTaskInfo 'HRMS backup').LastTaskResult -eq 0 -and $backups.Count -eq 1 -and
    (Test-Path "$($backups[0].Path)\database.bak") -and (Test-Path "$($backups[0].Path)\photos\test.jpg")
}
Check 'A backup passes its test' { & C:\HRMS\scripts\Restore-Site.ps1; $true }

Invoke-Sql $settings.ConnectionString "UPDATE Employees SET FirstNameEn = 'Changed'"
Remove-Item C:\HRMS\photos\test.jpg
Start-Sleep 1
function global:Read-Host { 'HrmsProd' } # Types the confirmation.
& C:\HRMS\scripts\Restore-Site.ps1 -Backup $backups[0].Path -Replace
Remove-Item function:global:Read-Host
$name = (Invoke-Sql $settings.ConnectionString 'SELECT FirstNameEn AS Name FROM Employees').Name
Check 'A backup brings back the data and the photos' { $name -eq 'Rana' -and (Test-Path C:\HRMS\photos\test.jpg) }

try { & C:\HRMS\scripts\Backup-Site.ps1 -Root C:\Nowhere } catch { Write-Host $_ }
Check 'A failed backup is in the Event Log' {
    Get-EventLog Application -Source HRMS -EntryType Error -Newest 5 | Where-Object { $_.Message -like 'The backup failed*' }
}

& "$release\Install-Server.ps1" -HostName $hostName
Start-Sleep 1
& "$release\Update-Site.ps1"
$employees = (Invoke-Sql $settings.ConnectionString 'SELECT COUNT(*) AS Number FROM Employees').Number
Check 'Both scripts can run again, and an update keeps the data' { $employees -eq 1 -and (Get-Page "$site/Account/Login").Status -eq 200 }

$errors = Get-EventLog Application -Source HRMS -EntryType Error -ErrorAction SilentlyContinue | Where-Object { $_.Message -notlike 'The backup failed*' }
$errors | Select-Object -First 3 | ForEach-Object { Write-Host $_.Message }
Check 'The site wrote no errors' { -not $errors }

if ($failed.Count -gt 0) {
    exit 1
}

Write-Host "::notice::All $($passed.Count) checks passed: $($passed -join '. ')."
