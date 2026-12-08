param([string]$PublishDir = '')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
[xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot 'Directory.Build.props') -Raw
$version = [string]$project.Project.PropertyGroup.Version
if (-not $PublishDir) { $PublishDir = "dist\构建文件\windows-v$version" }
& python (Join-Path $projectRoot 'scripts\versioning.py') --check
if ($LASTEXITCODE -ne 0) { throw 'Release versions do not match.' }
$releaseName = "CodexMeter-Windows-x64-v$version"
$exe = Join-Path $projectRoot (Join-Path $PublishDir 'CodexMeter.exe')
if (-not (Test-Path -LiteralPath $exe)) { throw 'Run build_windows.ps1 first' }
if (-not ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion.StartsWith($version))) { throw 'Build version does not match source version' }

# Explicit allowlist: never copy user settings, caches, signing keys or phone pairing data.
$stage = Join-Path $projectRoot "dist\构建文件\portable\$releaseName"
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item -LiteralPath $exe -Destination (Join-Path $stage 'CodexMeter.exe') -Force
$readme = @'
额度 · Codex Meter {VERSION} — Windows 便携版

使用条件
Windows 10 / 11，64 位 x64 电脑。
请先在自己的电脑上安装 Codex，并用自己的 ChatGPT 账号登录。
支持自动查找 Windows Codex 桌面版，或 PATH 中的 codex.exe。
需要较新的 Codex 版本提供额度读取接口；API Key 登录不提供订阅额度。
不需要安装 Python、Node.js 或 .NET，也不需要管理员权限。

开始使用
1. 先完整解压这个 ZIP 到固定文件夹，不要直接在压缩包里运行。
2. 双击 CodexMeter.exe，等待首次读取额度。
3. 拖动顶部移动窗口。右上角 ··· 可刷新、设置、收起到托盘或退出。

极简小窗
5h：五小时剩余百分比；周：周剩余百分比。
右侧为下次重置时间；鼠标停在时间上可看完整日期和倒计时。
点击「重置卡」可展开每张卡的到期时间，仅供查看。
每 30 秒自动刷新。橙色状态点或「旧数据」表示需要检查登录/网络，
鼠标停在状态文字上可查看原因。
双击系统托盘图标可重新显示小窗。

WorkBuddy 临期提醒
支持较新版本 WorkBuddy 的本机通信接口，已验证 5.9.3。
保持 WorkBuddy 已启动并登录（可以收在托盘），悬浮窗每 5 分钟只读检查一次。
平时完全隐藏积分；仅当有余额的积分包将在未来 72 小时内到期时，
才多显示一行 WB 提醒，展示最近一批将过期的积分和时间。
鼠标悬停可查看临期积分明细；用完或到期后不再显示。
未运行、未登录、接口不可用时，可在 ··· → 设置中查看原因。
默认开启，可在设置中关闭。无需复制登录令牌，不执行签到、领取或兑换。

关于账号和隐私
程序读取本机 Codex 的当前登录账号，不会登录分享者的账号。
这个压缩包不包含分享者的登录信息、额度记录、配对码或证书。
只读取额度，不创建模型任务，也不兑换重置卡。
WorkBuddy 通过带身份验证的本机管道查询，连接凭据不会打包或传到手机。
个人设置和缓存保存在你自己的 %LOCALAPPDATA%\CodexMeter。
手机同步默认关闭，可以在设置中按需启用。

如果未能显示额度
请先打开 Codex 确认已使用 ChatGPT 登录并且网络正常，然后点 ··· → 立即刷新。
如果提示找不到 Codex，请确认使用桌面版，或把 codex.exe 加入 PATH 后重启本程序。

升级与移除
升级前先从 ··· 或托盘菜单退出，再用新版 EXE 替换旧版。
如设置了开机启动，请保持程序位置固定；更换位置后重新设置开机启动。
移除前先在设置中关闭开机启动并退出，然后删除解压目录即可。
'@
[IO.File]::WriteAllText((Join-Path $stage '使用说明.txt'), $readme.Replace('{VERSION}', $version), [Text.UTF8Encoding]::new($true))
$exeHash = (Get-FileHash -LiteralPath (Join-Path $stage 'CodexMeter.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $stage 'SHA256.txt'), "$exeHash  CodexMeter.exe`r`n", [Text.UTF8Encoding]::new($false))

$zip = Join-Path $projectRoot "dist\构建文件\$releaseName.zip"
$files = 'CodexMeter.exe','使用说明.txt','SHA256.txt' | ForEach-Object { Join-Path $stage $_ }
Compress-Archive -LiteralPath $files -DestinationPath $zip -CompressionLevel Optimal -Force

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $actual = @($archive.Entries | ForEach-Object FullName | Sort-Object)
    $expected = @('CodexMeter.exe','使用说明.txt','SHA256.txt' | Sort-Object)
    if (@(Compare-Object $actual $expected).Length -ne 0) { throw 'Unexpected archive contents' }
} finally { $archive.Dispose() }
$zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$zip.sha256.txt", "$zipHash  $releaseName.zip`r`n", [Text.UTF8Encoding]::new($false))
Write-Output "Portable ZIP ready: $zip"
Write-Output ('Size: {0:N1} MB; contents: EXE, usage guide, checksum only' -f ((Get-Item -LiteralPath $zip).Length / 1MB))
