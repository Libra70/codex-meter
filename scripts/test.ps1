param([string]$AppPath = '', [switch]$WorkBuddyLive)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $projectRoot
try {
    $testArgs = @('run','--project','tests\Quota.Tests','-c','Release','--','--live')
    if ($WorkBuddyLive) { $testArgs += '--workbuddy-live' }
    & dotnet $testArgs
    if ($LASTEXITCODE -ne 0) { throw 'Core tests failed' }
    [xml]$props = Get-Content -LiteralPath 'Directory.Build.props' -Raw
    $version = [string]$props.Project.PropertyGroup.Version
    $appFile = if ($AppPath) { (Resolve-Path -LiteralPath $AppPath).Path } else { Join-Path $projectRoot "dist\构建文件\windows-v$version\CodexMeter.exe" }
    $resultFile = Join-Path (Split-Path -Parent $appFile) 'smoke-result.json'
    if (Test-Path -LiteralPath $resultFile) { Remove-Item -LiteralPath $resultFile }
    $testProcess = Start-Process -FilePath $appFile -ArgumentList '--smoke-test' -PassThru -WindowStyle Hidden
    if (-not $testProcess.WaitForExit(55000)) { throw 'Smoke test timed out' }
    if (-not (Test-Path -LiteralPath $resultFile)) { throw 'No smoke-test result; close existing meter before testing' }
    $result = Get-Content -LiteralPath $resultFile -Raw | ConvertFrom-Json
    $required = 'readSucceeded','unauthenticatedRejected','wrongTokenRejected','noWriteRoute','unknownRouteRejected','mobileReadSucceeded','noCredentialsInResponse','workBuddyHiddenOutsideWindow','workBuddyVisibleWhenDue','workBuddyHiddenWhenSpent'
    foreach ($checkName in $required) {
        if ($result.$checkName -ne $true) { throw "Smoke-test failed: $checkName" }
        Write-Output "PASS: $checkName"
    }
    if ($WorkBuddyLive -and $result.workBuddyReadSucceeded -ne $true) { throw 'WorkBuddy desktop integration failed' }
    if ($result.progressBarWidth -ne 126) { throw 'Unexpected progress bar width' }
} finally { Pop-Location }
