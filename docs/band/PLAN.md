# 小米手环额度显示：实施与验收计划

目标：调研第三方写入方式，设计电脑—手机—手环同步，交付可部署软件，分轮审查并验证实际效果。没有真机证据前，不把构建成功当成手环落地完成。

## 已确认的路径

1. **独立 Vela 快应用（主方案）**：支持该能力的手环安装 RPK，安卓使用官方 XMS Wearable SDK，通过 `system.interconnect` 同步。包名和证书必须一致。表盘不被替换，手环应用中显示额度和重置时间。
2. **手机通知转发（兼容方案）**：手机生成额度通知，小米运动健康/Zepp Life 按用户设备现有绑定转发。通知历史并非实时仪表盘，更新、覆盖及振动行为需真机验证。
3. **自定义表盘**：适合作为静态展示，不把频繁整包刷写当作实时数据通道；是否有可用动态第三方字段取决于设备和 SDK，不作通用承诺。
4. **直接 BLE / Gadgetbridge**：不同代际需专用鉴权密钥和协议，且通常改变现有绑定方式。调研并记录，不自动解绑、重置、刷固件，也不编造通用 GATT 写入 API。

## 主方案设计

```text
Codex app-server → Windows 悬浮窗的只读 TLS 接口
                → 安卓额度 App（证书指纹 + 配对密钥）
                → 小米运动健康的 XMS Wearable 服务
                → 手环 Vela 额度 App（同包名、同证书）
```

账号凭据只留在电脑；手环只接收两种剩余百分比、两种重置时刻、来源时间与新旧状态。维持现有 Windows 小窗和 WorkBuddy 规则。

前台手机/常驻同步服务以约一分钟为目标；手环打开时请求立即同步。消息不超过 1 KB，包含协议版本、会话、序号及来源时间；端到端 ACK 才算送达手环。重传、去重、防乱序、断连、旧数据、未知数值、跨重置时刻均需处理。手环隐藏后不保证后台常驻或持续亮屏；缓存仅供查看，必须标识来源时间。

## 工作项与验收证据

| 项目 | 完成依据 | 当前状态 |
| --- | --- | --- |
| 官方资料与代际差异 | RESEARCH.md 的官方资料与原项目链接 | 已完成调研，具体型号能力待实测 |
| APK + RPK 同签名 | 实际签名、摘要、证书 SHA-256 与包名检查 | 已验证 |
| 手机原生桥接与权限 | 官方 SDK 编译、默认关闭、明确按钮授权、ACK 状态 | 已实现，Android 系统行为待真机 |
| 手环额度页 | 官方 Vela 5.0 模拟器 192×490 与 336×480 截图 | 已验证两种比例 |
| 同步可靠性 | 35 项 Java、12 组 JS、跨语言与随机乱序检查 | 软件协议已验证，真实传输待验收 |
| 通知兼容模式 | 独立通知通道、节流、来源时间、停用撤销代码与策略测试 | 已实现，绑定 App 转发待真机 |
| 部署工具与文档 | build/test/deploy/doctor 脚本、使用说明、校验记录 | 已实现 |
| 多轮审查 | REVIEW.md 的三轮问题、修复与证据 | 已完成软件审查 |
| 实机安装与联通 | 已连接手机和手环的型号/固件/安装/收发/断线恢复证据 | 暂无设备 |

## 当前外部条件

2026-11-01 只读检查 Windows 设备枚举：没有已连接的 Android/ADB/MTP 手机调试设备。电脑不需要直接连接手环；手环继续与手机连接。当前缺的是可操作的手机安装/调试通道及手机到实体手环的收取证据，不能据此确认型号、固件能力或真实蓝牙传输。系统授权与设备安装在具备条件后执行，不能用软件权限代替实体设备证据。

## 主要原始资料

- [小米 Vela interconnect 官方接口](https://iot.mi.com/vela/quickapp/zh/features/network/interconnect.html)
- [官方 interconnect 开发示例及 XMS SDK 1.4](https://cdn.cnbj3-fusion.fds.api.mi-img.com/quickapp-vela/interconnect_dev_test_demo.zip)
- [Vela manifest 与能力声明](https://iot.mi.com/vela/quickapp/zh/guide/framework/manifest.html)
- [官方构建与打包流程](https://iot.mi.com/vela/quickapp/zh/guide/start/use-ide.html)
- [小米手环 9 第三方消息排查](https://www.mi.com/global/support/faq/details/KA-229909/)
- [Gadgetbridge 的 Xiaomi 设备支持矩阵](https://gadgetbridge.org/gadgets/wearables/xiaomi/)

官方示例 ZIP SHA-256：`8e3d74eebda558e2bef45e32f0965c5b77ef939a06cdc55136929f9427a95ca7`。SDK 仅从上述官方包获取，不从第三方 APK 中提取。
