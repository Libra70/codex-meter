param([string]$DeviceId = '', [string]$AdbPath = '')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
# The default check never starts ADB, opens an app, pairs Bluetooth, or requests system permissions.
$devices = @(Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue)
$phones = @($devices | Where-Object { $_.FriendlyName -match 'Android|ADB|MTP|Xiaomi|Smart.?Band|小米|手环' } | Select-Object Class,FriendlyName,Status)
$result = [ordered]@{ checkedAtUtc = [DateTime]::UtcNow.ToString('o'); connectedPhoneOrBandCandidates = $phones; realBandVerified = $false }
if ($DeviceId) {
    if ($DeviceId -notmatch '^[a-zA-Z0-9.:_-]+$') { throw 'Invalid device identifier' }
    if (-not $AdbPath) { $AdbPath = Join-Path $projectRoot '.tools/platform-tools/platform-tools/adb.exe' }
    if (-not (Test-Path -LiteralPath $AdbPath)) { throw 'ADB not found; specify -AdbPath' }
    $state = & $AdbPath -s $DeviceId get-state 2>&1
    $result.adbState = [string]($state -join "`n")
    if ($LASTEXITCODE -eq 0 -and $state -contains 'device') {
        $result.manufacturer = [string](& $AdbPath -s $DeviceId shell getprop ro.product.manufacturer)
        $result.model = [string](& $AdbPath -s $DeviceId shell getprop ro.product.model)
        $result.miFitnessPackages = @(& $AdbPath -s $DeviceId shell pm list packages com.mi.health; & $AdbPath -s $DeviceId shell pm list packages com.xiaomi.wearable)
    }
}
$result | ConvertTo-Json -Depth 5
