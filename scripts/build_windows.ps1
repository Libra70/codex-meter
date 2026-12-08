$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $projectRoot
try {
    & python scripts\versioning.py --check
    if ($LASTEXITCODE -ne 0) { throw 'Release versions do not match.' }
    [xml]$props = Get-Content -LiteralPath 'Directory.Build.props' -Raw
    $version = [string]$props.Project.PropertyGroup.Version
    dotnet publish src\Quota.Desktop\Quota.Desktop.csproj -c Release -r win-x64 --self-contained true -o "dist\构建文件\windows-v$version" --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Windows build failed' }
} finally { Pop-Location }
