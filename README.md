# 额度 · Codex Meter

额度是一款 Codex 用量查看工具，适合搭配桌搭小米手环来显示。Windows 桌面悬浮窗显示五小时和每周剩余额度及重置时间，还可以同步到安卓 App、桌面小组件和兼容的小米手环。当前源码版本见 [版本配置](Directory.Build.props)。

> **手环界面按小米手环 11 NFC 设计。** 弧线、文字和间距根据这块屏幕的轮廓、比例与固定像素坐标绘制。其他手环即使能安装 RPK，也可能因屏幕形状、比例或分辨率不同而出现错位、变形或裁切。

## 下载 v0.4.3 预览版

| 平台 | 下载 | 使用条件 |
| --- | --- | --- |
| Windows | [便携 ZIP](https://github.com/Libra70/codex-meter/releases/download/v0.4.3/CodexMeter-Windows-x64-v0.4.3.zip) | Windows 10 / 11 x64，已登录 Codex |
| 安卓 | [APK](https://github.com/Libra70/codex-meter/releases/download/v0.4.3/CodexMeter-Android-v0.4.3.apk) | Android 8.0 或更新版本，通过电脑同步 |
| 小米手环 | [RPK](https://github.com/Libra70/codex-meter/releases/download/v0.4.3/CodexMeter-Band-v0.4.3.rpk) | 以小米手环 11 NFC 为适配目标，搭配同一发布的安卓 APK |

v0.4.2 已在小米手环 11 NFC 上验证同步和显示，v0.4.3 新增界面和前台常亮仍待真机验证。详见 [GitHub Release 与校验文件](https://github.com/Libra70/codex-meter/releases/tag/v0.4.3) 和 [v0.4.3 更新说明](docs/band/v0.4.3更新说明.md)。

## 直接使用

### Windows

下载上面的 Windows 便携 ZIP，完整解压后双击 `CodexMeter.exe`。本机需要已经安装并使用 ChatGPT 账号登录 Codex 桌面版或 CLI，无需另外安装 .NET。

- 极简小窗宽 168 像素，进度条、重置时间与窗口边缘一起收紧，仅保留两行额度、重置时间和重置卡入口。
- 两条进度条宽 126 像素，百分比保留原字号，并留足一位小数的空间。
- 显示五小时、周额度的**剩余百分比**和下次重置时间；鼠标停在时间上可看完整日期和倒计时。
- 每 30 秒读取服务数据，倒计时提示每秒更新。读额度不会创建模型对话。
- 点击「重置卡」展开每张卡的到期时间；没有使用或兑换功能。
- 拖动顶部移动窗口；右上角「···」提供刷新、设置、收起到托盘和退出，双击托盘图标可恢复。
- 设置中可调整置顶、开机启动、手机同步。
- 窗口位置自动保存。首次运行默认置顶，不自动开机启动，手机同步默认关闭。
- 无法读取时保留最后一次成功数据并提示异常；未知额度显示「—」。到重置时间后等待服务确认，不自行推算成 100%。

### WorkBuddy 临期提醒

保持较新版本 WorkBuddy 已运行并登录，收进系统托盘也可以。已在本机 5.9.3 验证。默认开启，每 5 分钟通过带认证的本机管道检查，查询失败后每分钟重试；菜单「立即刷新」也会检查 WorkBuddy。

平时不展示积分，不占悬浮窗空间。仅当**有余额且未过期的积分包，将在未来 72 小时内到期**时，多显示一行 `WB · 积分数 · 到期时间`。显示的是最近到期那批积分，不是总余额。悬停可看临期包的数量与到期时间。已用完、退款、已过期、余额或到期未知的积分包不会触发提醒。

进入 72 小时范围会自动显示，到期后自动移除；余额被消耗后，下次成功查询会移除提醒。按周期发放的积分使用当前周期/分片结束时间。服务返回的毫秒时间戳保留其绝对时间，无时区的账务日期按北京时间解析，再按电脑时区显示。

WorkBuddy 未运行、未登录或查询失败时，原因可在「··· → 设置 → WorkBuddy 临期提醒」查看。已有临期信息但查询失败时会注明「待更新」，不把缓存当成最新余额。提醒不抢占键盘焦点；窗口被手动收起时可从托盘恢复。设置中可以关闭此功能。

本功能不复制、解密或导出 WorkBuddy 登录令牌；使用客户端已有的 WBIPC 管道，双方以本机票据校验身份，仅调用积分汇总和两类积分包查询。不执行签到、领取、兑换或积分消费。启用手机同步时，WorkBuddy 总余额和最近到期时间会通过加密连接发往手机，并可在手环详情页查看。

### 分享给朋友

把 [GitHub Release](https://github.com/Libra70/codex-meter/releases/tag/v0.4.3) 发给朋友。朋友需要在自己的电脑安装较新的 Codex，并用自己的 ChatGPT 账号登录。使用自定义 Codex 安装位置时，需要把 `codex.exe` 加入 PATH。

Windows 便携 ZIP 包含程序、使用说明和校验文件。

### 安卓

1. 下载上面的安卓 APK，在手机上安装。这是个人签名的 APK，支持 Android 8.0 及以上。
2. 电脑悬浮窗 → 右上角「···」→ 设置 / 手机同步 → 勾选「启用加密手机同步」。地址选择手机能访问的电脑 IP，点击「复制配对码」。
3. 把完整配对码发到自己的手机，打开「额度」App →「与电脑配对」→ 粘贴 → 连接。
4. App 中选择「添加桌面小组件」。支持**竖向 1×2**和**横向 2×1**；也可以长按手机桌面空白处，从小组件列表选择「额度」。实际占格由手机桌面网格和系统字体决定，支持拉伸。

电脑与手机需要能互相访问：同一 Wi-Fi，或已配置好的私人 VPN。电脑必须保持开机，悬浮窗程序保持运行（可收进托盘）。本版手机从电脑同步，不单独登录 Codex。

如 Windows 弹出防火墙询问，只需允许专用网络。程序不会自行修改防火墙。手机无法连接时，先确认电脑已启用同步、IP 正确、两端不在访客 Wi-Fi、Windows 防火墙允许程序在专用网络监听 TCP 28443。VPN 用户可在地址框手动输入电脑的 VPN 地址，再复制配对码。

配对码包含个人只读访问密钥，请只发到自己的设备。设置里的「撤销旧配对」会让所有旧配对立即失效，之后需在手机重新粘贴新的配对码。

## 小米手环扩展

电脑无需直接连接手环。链路为电脑 → Wi-Fi / 私人 VPN → 安卓手机 → 小米运动健康 → 蓝牙 → 手环。已实现独立 Vela 额度页和通知转发两种模式；前者要求设备提供 RPK 安装能力及 interconnect，不能仅凭型号代数承诺兼容。

APK 与 RPK 使用同一包名、同一证书；手环接收额度、重置时间、来源时间以及详情页所需的 WorkBuddy 和重置卡数据。手机收到对应 ACK 才报告送达，断线、旧数据、未知值、重传和乱序均有处理。没有电脑到手环的直接 BLE 写入或自动更改绑定。

手环安装、通知转发和故障排查见 [手环使用说明](docs/band/使用说明.md)。协议与签名验证、消息格式和同步流程见 [同步设计](docs/band/DESIGN.md)。

## 刷新频率

| 场景 | 行为 |
| --- | --- |
| Windows 悬浮窗 | 每 30 秒向 Codex 读取；可在 ··· 菜单立即刷新 |
| 安卓 App 在前台 | 每 30 秒从电脑同步；可手动刷新 |
| 安卓小组件默认模式 | 安排约每 15 分钟后台任务，系统也约每 30 分钟请求小组件更新；均可能被省电机制推迟 |
| 开启「小组件每分钟同步」 | 用户主动开启前台服务，显示常驻通知，每分钟尝试同步；通知有停止按钮 |
| 小组件 ↻ | 向系统提交一次立即同步任务，执行时间仍由系统调度 |

小组件始终显示来源时间。超过三分钟的数据会在下一次重绘时标记为「旧」；另有不精确计时器尝试在数据过期时重绘，深度休眠时也可能延后。旧数值不等于仍然有效。安卓不能保证锁屏后持续秒级实时刷新，部分品牌还需允许后台运行。手机显示的数值以电脑最近成功读取的数据为准。

开机自启仅指 Windows。安卓重启后恢复普通后台任务；每分钟模式需重新打开 App 并确认开关。时间分别按电脑和手机的系统时区显示。

## 数据与安全设计

- Codex 数据通过官方 app-server 的 `account/rateLimits/read` 读取；只发送初始化和额度读取请求。
- 优先使用 `rateLimitsByLimitId.codex`，按 300 / 10080 分钟识别两种窗口；不把其他额度桶误标为 Codex。
- 服务返回的是已用比例，显示值为 `100 - usedPercent`。
- 重置卡支持「数量已知、明细未知」「没有卡」「到期时间未知」「明细只有部分」等返回情况。
- 不读取、复制或向手机发送 Codex 登录令牌。
- 手机同步为 TLS 加密连接；手机按配对码中的证书 SHA-256 指纹验证电脑，并用独立的随机密钥读取。
- 对外只开放一个只读地址 `GET /v1/usage`；不支持重置、兑换或创建对话。默认不启用监听。
- Windows 配置、额度缓存、配对密钥及证书位于 `%LOCALAPPDATA%/CodexMeter`，目录权限限当前用户及 SYSTEM。
- 手机配对信息与缓存保存在 App 私有数据目录，禁用系统备份。
- 未搭建云服务器。离开同一网络时，需使用自己的私人 VPN；本项目不提供公网中转。

## 验证情况

2026-11-01 已完成：

- 26 项数据处理及真实 Codex / WorkBuddy 接口检查，包括缺失字段、窗口识别、临期边界、周期积分、过期数据和连续读取。
- Windows 自包含程序构建、真实数据 UI 渲染及本机 TLS 同步测试。
- 接口鉴权、错误密钥、未知地址、写操作拒绝、响应不含登录/配对密钥检查。
- WorkBuddy 临期显示、非临期隐藏、用完隐藏，以及缩短的进度条尺寸检查；从分享 ZIP 解压后运行验证。
- 安卓原生 Java 编译、DEX 和资源打包、APK v2/v3 签名及 manifest 检查。

当前没有连接安卓真机，因此手机安装、小组件实际网格、品牌后台限制、真实 Wi-Fi 和防火墙环境尚未完成真机验收。

## 项目结构与构建

```text
src/Quota.Core          Codex 只读 RPC 与数据模型
src/Quota.Desktop       WPF 悬浮窗、托盘、设置、TLS 同步
android/java            原生安卓 App、两种小组件、后台任务
android/res             安卓界面资源与小组件布局
wearable/vela           小米手环 Vela 扩展
tests/                  Windows、安卓和手环测试
scripts/                工具准备、构建、测试和打包
docs/                   安装说明、同步设计和第三方组件来源
```

Windows 使用 .NET SDK 9：

```powershell
.\scripts\build_windows.ps1
.\scripts\package_windows.ps1
.\scripts\test.ps1
```

需要验证本机 WorkBuddy 连接时，使用 `.\scripts\test.ps1 -WorkBuddyLive`。

测试前先从托盘退出正在运行的悬浮窗，避免单实例限制影响验证。

安卓构建使用 Python 下载到项目 `.tools/` 的 Google SDK 构建工具、Android 35 平台和 Microsoft OpenJDK 17，不修改系统 PATH：

```powershell
python scripts/prepare_android.py
python scripts/prepare_xiaomi.py
python scripts/build_android.py
```

安卓无需 Gradle，使用 aapt2 / javac / D8 / zipalign / apksigner 和小米官方 XMS Wearable SDK 构建。首次请先执行 `python scripts/prepare_xiaomi.py` 准备该 SDK，再执行 `build_android.py`。个人签名密钥保存在 `.keys/`，后续升级必须保留这个目录，才能覆盖安装而不清除配对信息。不要把签名目录加入 Git。

## 版本管理

电脑、手机、手环和分享包共享 `Directory.Build.props` 的 `Version`。发布新版本时修改该值，运行 `python scripts/versioning.py --sync`，再重新构建各端并打包。安卓和手环的内部版本代码自动由版本号计算，构建时会检查版本一致性并拒绝降级。发布包放在 `dist/发布包`，构建中间文件放在 `dist/构建文件`。

同时构建手机与手环：

```powershell
python scripts/build_band.py
python scripts/test_band.py
python scripts/package_band.py
```

`build_band.py` 复用同一个密钥生成两端产物。首次执行前需先准备安卓工具，Python 需安装 `cryptography`，Node 需能运行 npm。手环构建工具使用锁定版本的 `aiot-toolkit`，弧线图片与字形资源在构建时自动生成。

WorkBuddy 已完成真实只读接入，详见 `docs/WorkBuddy可行性.md`。

参考：[Codex app-server](https://learn.chatgpt.com/docs/app-server)、[安卓小组件刷新规则](https://developer.android.com/develop/ui/views/appwidgets/advanced)、[安卓小组件尺寸规则](https://developer.android.com/develop/ui/views/appwidgets/layouts)。
