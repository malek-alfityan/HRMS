<#
.SYNOPSIS
Builds the folder "release", with everything that a server needs. Needs the .NET SDK, so it runs on a developer machine.
#>
. "$PSScriptRoot/Common.ps1"

$repository = Split-Path $PSScriptRoot
$release = Join-Path $repository 'release'
$web = Join-Path $repository 'src/HRMS.Web'

if (Test-Path $release) {
    Remove-Item $release -Recurse
}

Push-Location $repository
try {
    Write-Step 'Building the site'
    dotnet publish $web -c Release -o "$release/site" -v quiet --nologo
    if ($LASTEXITCODE -ne 0) {
        throw 'The build failed.'
    }

    Remove-Item "$release/site/appsettings.Development.json"

    Copy-Item "$PSScriptRoot/*" $release -Exclude 'Build-Release.ps1'
}
finally {
    Pop-Location
}

Write-Step "Done: $release"
