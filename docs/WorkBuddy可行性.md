# WorkBuddy 接入与临期提醒

实现版本：桌面版 0.3.0。已在本机 WorkBuddy 5.9.3 完成真实查询。

## 当前行为

平时隐藏积分。只有仍有余额且在未来 72 小时内到期的积分包，才会在小窗显示提醒。主行显示最近到期一批的积分数及时间；悬停展示临期明细。已过期、已用完、退款，以及余额或到期时间未知的积分包不触发提醒。

每 5 分钟只读检查一次，查询失败时每分钟重试；手动刷新同时检查 Codex 和 WorkBuddy。跨入 72 小时范围或跨过到期时刻时，界面自动重新判断。余额被消耗后，下次成功查询更新。没有临期积分时，布局不预留空白。

WorkBuddy 需要保持运行并登录，收进托盘也可以。查询异常可在设置中查看，不在主窗口显示总余额或错误横幅。已有临期信息变旧时标明待更新；不把旧数值当成当前余额。用户可以关闭提醒。

## 读取方式

之前调查发现登录文件使用 `$wbEncrypted` 包装；本版通过客户端已有的本机 WBIPC 通道解决，无需读取或解密登录令牌。

1. 从当前用户 `.workbuddy/wbipc/endpoint.json` 或 `.workbuddy-ai/wbipc/endpoint.json` 发现本机管道，也支持 `WORKBUDDY_CONFIG_DIR`。
2. 校验只能连接本机 `wbipc-` 命名管道，使用票据与随机数执行双向 HMAC-SHA256 身份验证。
3. 通过 `wb.request/http.fetch` 让 WorkBuddy 自己完成服务端认证，只查询下面三个账务地址。
4. 分页读取、按资源 ID 去重，过滤无效状态，并解析剩余积分及到期时间。

| 地址 | 用途 |
| --- | --- |
| `/billing/meter/get-user-resource-summary` | 汇总及积分包类型 |
| `/billing/meter/get-user-resource-paid-packages` | 付费积分包明细 |
| `/billing/meter/get-user-resource-free-packages` | 免费及活动积分包明细 |

以上请求使用 POST，代码用固定地址白名单限制为积分查询。开启手机同步后，WorkBuddy 总余额及最近到期时间可通过加密连接发送到安卓，并在手环详情页显示。登录令牌、本机票据及积分包明细留在各自的本地查询流程中。

对整数毫秒时间戳保留绝对时间。对无时区的账务日期按北京时间解析。周期/分片积分采用当前周期/分片结束时间，避免把长期套餐终止日误当成当期积分到期日。

## 验证与限制

已验证真实本机管道认证、服务查询、分页和积分包解析，并覆盖 72 小时边界、已经过期、余额为零、无效状态、重复资源、未知到期、周期与分片日期、数据过期状态等检查。Windows 界面另验证临期显示、非临期隐藏和用完隐藏。

本机接口及数据结构来自当前官方客户端实现，不是公开 API 的稳定承诺；未来客户端修改接口时，程序应保留错误状态，等待适配。旧版本 WorkBuddy 若没有 WBIPC 接口，需升级客户端。

官方规则参考：[Buddy One 积分说明](https://www.workbuddy.cn/docs/workbuddy/Buddy-One/Credits)、[套餐与用量](https://www.workbuddy.cn/docs/workbuddy/Usage)。官方公开 [Open API 文档](https://open.workbuddy.cn/docs/openapi) 当前未列出积分包余额与到期查询，本版使用客户端本机通道。
