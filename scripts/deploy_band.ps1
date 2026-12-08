param([string]$DeviceId = '', [string]$AdbPath = '')
$ErrorActionPreference = 'Stop'
if (-not $DeviceId) {
    Write-Output 'No device was changed. Run with -DeviceId <already-authorized Android device serial>.'
    Write-Output 'This installs the phone APK and copies the RPK to Downloads. Installing onto the band still requires its supported installer.'
    exit 0
}
if ($DeviceId -notmatch '^[a-zA-Z0-9.:_-]+$') { throw 'Invalid device identifier' }
$projectRoot = Split-Path -Parent $PSScriptRoot
$artifacts = if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'CodexMeter-Android.apk')) { $PSScriptRoot } else { Join-Path $projectRoot 'dist\构建文件' }
if (-not $AdbPath) {
    $localAdb = Join-Path $projectRoot '.tools/platform-tools/platform-tools/adb.exe'
    $AdbPath = if (Test-Path -LiteralPath $localAdb) { $localAdb } else { (Get-Command adb.exe -ErrorAction Stop).Source }
}
$validation = Get-Content -LiteralPath (Join-Path $artifacts 'band-validation.json') -Raw | ConvertFrom-Json
$apk = Join-Path $artifacts 'CodexMeter-Android.apk'
$rpk = Join-Path $artifacts 'CodexMeter-Band.rpk'
if ((Get-FileHash -LiteralPath $apk).Hash.ToLowerInvariant() -ne $validation.apk -or (Get-FileHash -LiteralPath $rpk).Hash.ToLowerInvariant() -ne $validation.rpk) { throw 'Artifact hashes do not match the validated release' }
$state = & $AdbPath -s $DeviceId get-state 2>&1
if ($LASTEXITCODE -ne 0 -or $state -notcontains 'device') { throw 'The chosen device is not connected and authorized. No installation was attempted.' }
$isEmulator = [string](& $AdbPath -s $DeviceId shell getprop ro.kernel.qemu)
if ($isEmulator.Trim() -eq '1') { throw 'Choose a physical Android phone for this deployment helper' }
& $AdbPath -s $DeviceId install -r $apk
if ($LASTEXITCODE -ne 0) { throw 'Phone APK install failed; existing app was not uninstalled' }
& $AdbPath -s $DeviceId push $rpk /sdcard/Download/CodexMeter-Band.rpk
if ($LASTEXITCODE -ne 0) { throw 'Phone APK is installed, but RPK copy failed' }
Write-Output 'Phone APK installed. RPK copied to Download/CodexMeter-Band.rpk.'
Write-Output 'Band installation is NOT yet confirmed. Install the RPK through the supported Mi Fitness developer installer, then check receipt in the phone app.'
