# 功能点闭环设计深度评测

日期：2026-12-21
范围：`src/WinGate.Web`（API/服务/前端）、`src/WinGate.Gateway`、`src/WinGate.Server`、`src/WinGate.Shared`、CI/CD
判定标准：一个功能点需同时具备 ①入口 ②执行 ③持久化 ④状态回写 ⑤用户反馈 ⑥异常路径，缺任一环即为「半闭环/断链」。

## 1. 结论

在梳理的 **22 个功能点**中：

- **完整闭环 14 个**（登录、锁定、TOTP/Email 2FA 登录、改密码、用户管理全套、服务器/农场 CRUD、应用 CRUD、审计、通知、系统健康等）
- **半闭环/断链 8 个**，其中 **P0 三个、P1 三个、P2 两个**。

最需要重视的三处：
1. **会话结束只改数据库，不通知真实 RDS**（`EndSessionAsync` 不调用 `RdsManager.LogoffSession`），且会话列表不过滤状态，历史会话永久堆积；
2. **打印通知组件是死代码**（`PrintDialog.tsx` 的 `printJobReceived` 无任何调用点），网关票据非一次性（2 分钟内可重放）；
3. **`/metrics` 无认证暴露**，`GetLaunchableAppsAsync` / `CreateSessionAsync` 为死代码，CI 测试门禁因 InMemory provider 失败而失效。

---

## 2. 功能点闭环矩阵

| # | 功能点 | 入口 | 执行 | 持久化 | 状态回写 | 反馈 | 异常路径 | 结论 |
|---|---|---|---|---|---|---|---|---|
| 1 | 密码登录 | Login.tsx | LoginAsync | 失败计数/LastLoginAt | token+localStorage | 跳转/错误 | 锁定/禁用/429 | ✅ 闭环 |
| 2 | 账户锁定与告警 | LoginAsync | 5 次失败锁定 | LockoutEnd | 429+提示 | 飞书告警 | 15 分钟自动解锁 | ✅ 闭环 |
| 3 | IP 自动封禁 | Login 失败 | CheckAndAutoBlock | IpBlacklists | 403 | 管理端黑名单 | 过期清理+白名单移除 | ✅ 闭环 |
| 4 | Email 2FA 登录 | Login→登录端点发码 | VerifyTwoFactor | OTP 内存+LastLoginAt | token | 提示 | 过期/错误码 | ⚠️ 多实例断链(P1-2) |
| 5 | TOTP 2FA 登录 | VerifyTwoFactor | VerifyTotp | LastLoginAt | token | 提示 | 时间窗 ±30s | ✅ 闭环 |
| 6 | 2FA 启用/禁用 | Profile.tsx | AuthController | User 字段 | 页面提示 | 审计 | 验证码错误 | ✅ 闭环 |
| 7 | 改密码 | Profile.tsx | ChangePasswordAsync | PasswordHash | toast | 审计 | 强度/原密码校验 | ✅ 闭环 |
| 8 | 用户 CRUD + 角色/状态/会话上限/重置 | Users.tsx | UsersController | Users 表 | 列表刷新 | 审计全覆盖 | 自操作拦截 | ✅ 闭环 |
| 9 | 服务器 CRUD + 心跳 | Servers.tsx | ServersController | Servers 表 | 列表刷新 | toast | 404 | ✅ 闭环 |
| 10 | 农场 CRUD + 分配 | Farms.tsx | FarmService | ServerFarms | 列表刷新 | toast | 404 | ✅ 闭环 |
| 11 | 应用 CRUD + 发布/启停 | Apps.tsx | AppsController | PublishedApps | 列表刷新 | 审计 | 404/有会话禁删 | ✅ 闭环 |
| 12 | RemoteApp 启动 | Apps.tsx | RemoteAppService | launchId 缓存+Session | location.state | 错误提示 | 凭据失效/无服务器 | ⚠️ 会话状态泄漏(P1-3) |
| 13 | 远程桌面连接 | RemoteDesktop.tsx | GuacController→Gateway→guacd | Session 建档 | 断开回写 | 状态栏/错误 | 服务器校验/票据/限额 | ✅ 闭环 |
| 14 | 会话结束 | Dashboard.tsx | EndSessionAsync | State=LoggedOff | 列表刷新 | toast | 归属校验 | ❌ 未触达真实 RDS(P0-1) |
| 15 | 会话列表 | Dashboard.tsx | GetUserSessionsAsync | — | 10s 刷新 | 表格 | — | ❌ 历史会话堆积(P0-2) |
| 16 | 远程打印 | 打印键/onprint | Guac 流 | 无 | 下载 | 无通知 | 静默 | ⚠️ 通知组件死代码(P1-1) |
| 17 | 网关 WS 隧道 | useGuacSession | GuacTunnel | 无 | 双向 relay | 状态 | 401/429/502 | ✅ 闭环（票据非一次性 P2-1） |
| 18 | 心跳监控 | 后台服务 | ServerHeartbeatMonitor | Status=Offline | 态势图 | 飞书告警 | 静默异常 | ✅ 闭环 |
| 19 | 通知中心 | Layout 铃铛 | NotificationsController | 复用审计 | 展开拉取 | 列表 | 空态 | ✅ 闭环 |
| 20 | 审计日志 | AuditLog.tsx | AuditController | ConnectionLogs | 分页刷新 | 表格 | 过滤 | ✅ 闭环 |
| 21 | Prometheus 指标 | /metrics | MetricsService | — | — | 文本 | — | ⚠️ 无认证暴露(P2-2) |
| 22 | CI/CD 发布 | .github/workflows/ci.yml | build-test / frontend / publish / docker | 产物 tar.gz | artifacts | 构建日志 | 测试门禁 | ✅ 闭环 |

---

## 3. 断链清单（按严重级别）

### P0

**P0-1 会话结束未触达真实 RDS**
- 证据：`SessionService.cs:74-84` 的 `EndSessionAsync` 仅把 `State` 改为 `LoggedOff` 并记 `DisconnectedAt`；`WinGate.Server/RdsManager.cs:73` 有 `LogoffSession(int sessionId)`、`:49` 有 `DisconnectSession`，但全仓无调用点（SessionService 未注入 RdsManager）。Dashboard 的确认文案写「该操作会立即断开用户的远程连接」（`Dashboard.tsx:225-230`），实际不会断开。
- 影响：管理员点「结束会话」后，用户 RDP 连接仍存活，安全处置失效；前端反馈与真实状态不一致。
- 修复：`EndSessionAsync` 在 `RdsSessionId > 0` 时注入并调用 `RdsManager.LogoffSession`，记录调用结果；失败时保留数据库状态并写审计告警，返回明确错误而非静默成功。

**P0-2 会话列表不过滤状态，历史会话永久堆积**
- 证据：`SessionService.cs:13-21` 的 `GetUserSessionsAsync` 查询 `Where(s => s.UserId == userId)`，无 `State` 过滤；对比 `GetAllActiveSessionsAsync`（`:23-31`）过滤 Active/Disconnected。前端 `Dashboard.tsx:91-92` 统计按 state 计数，但表格（`:211-237`）渲染全部返回行。
- 影响：所有结束过的会话都留在列表；数据库无归档/清理任务，随时间线性增长；普通用户的「活跃会话」数字与列表行数长期不符。
- 修复：`GetUserSessionsAsync` 增加 `State == "Active" || State == "Disconnected"` 过滤；另提供管理员「历史会话」查询（可按时间归档/清理），避免直接删除数据。

**P0-3 浏览器崩溃/网络中断时会话永远 Active**
- 证据：`useGuacSession.ts:75-78` 的 `onDisconnected` 只在 Guacamole 客户端收到状态变更时触发；`RemoteDesktop.tsx:63` 与 `RemoteApp.tsx` 的回写依赖该回调。Gateway 的 `GuacTunnel.cs:108-128` 关闭隧道后无任何回调 Web API 的机制（Gateway 是独立进程，无 webhook/共享总线）。
- 影响：非正常断开（浏览器崩溃、断网、杀进程）时数据库会话卡在 Active，占用 `MaxSessions` 配额（Gateway `:147-157` 按 userId 计数是内存态，重启即清零，与 DB 状态不一致）。
- 修复：Gateway 连接关闭时以短期服务票据回调 Web API 的 `POST /api/sessions/internal/end`（服务间认证），或在 Web 侧加会话租约（heartbeat + 超时回收后台服务）。

### P1

**P1-1 远程打印通知组件是死代码**
- 证据：`PrintDialog.tsx:12-22` 的 `printJobReceived` 全仓无调用（grep 确认）；`useGuacSession.ts:93-99` 收到流后直接 `config.onPrint`，`RemoteDesktop.tsx:77` 绑定 `downloadPrintJob`，直接下载，无通知 UI。
- 影响：打印任务无集中记录/提醒；用户不知道打印是否成功；`sessionStorage.printJobs` 只写不读。
- 修复：在 `onPrint` 回调中调用 `printJobReceived` 并在 UI 展示最近打印任务；或删除死代码，明确「打印即下载」语义。

**P1-2 Email 2FA OTP 进程内存储，多实例部署断链**
- 证据：`EmailService.cs:10` 使用 `ConcurrentDictionary<Guid, (string Code, DateTime ExpiresAt)>` 存 OTP；`Program.cs:60` 注册为 Singleton（仅进程内单例）。登录端点发码（`AuthController.cs:63`）与校验（`:147`）若落到不同实例，验证码必然失败。
- 影响：横向扩展/多副本部署下 Email 2FA 随机失效；且 OTP 明文存内存，重启即丢失。
- 修复：改用分布式缓存（Redis）或数据库表存 OTP，设置 TTL；单实例部署需在文档明确限制。

**P1-3 RemoteApp 启动的会话缺少 ServerId 关联**
- 证据：`RemoteAppService.cs:76-85` 建档时设置了 `PublishedAppId` 但**未设置 `ServerId`**；桌面会话 `SessionService.CreateDesktopSessionAsync`（`:52-69`）把目标主机写入 `ClientHostname`，`ServerId` 同样为空。
- 影响：会话无法按服务器聚合，服务器详情/农场负载统计只能依赖心跳写入的 `CurrentSessions`，与实际会话表脱节；`LoadBalancerService.PickLeastSessions`（`:72-77`）依赖 `CurrentSessions`，选路数据可能失真。
- 修复：建档时传入并设置 `ServerId`；心跳统计改为从 Sessions 表按 ServerId 实时聚合（Active/Disconnected）。

### P2

**P2-1 网关票据非一次性，2 分钟内可重放**
- 证据：`ConnectionTicketService.cs:44-69` 签发的票据只有 2 分钟有效期 + purpose claim，无 jti 撤销表；Gateway `Program.cs:103-139` 仅验签，不消费 jti。同一票据可在有效期内多次握手（受 maxSessions 限制）。
- 影响：票据泄漏窗口内可被重放；与「single-use」设计意图不符。
- 修复：Gateway 维护已消费 jti 的短期集合（TTL 2 分钟），或改为服务端一次性票据存储。

**P2-2 `/metrics` 无认证暴露**
- 证据：`Program.cs:172-176` 的 `app.MapGet("/metrics", ...)` 无 `[Authorize]`、无 IP 限制，位于 `UseAuthentication/UseAuthorization` 之后但未加策略。
- 影响：任何人可获取用户数、会话数、应用数、进程内存/CPU/运行时间，泄露内部规模信息。
- 修复：加 `RequireAuthorization("Admin")` 或限定内网/监控网段可达。

**P2-3 CI 测试门禁失效**
- 证据：`.github/workflows/ci.yml` 执行 `dotnet test`；历史验证记录显示 23/25 集成测试失败，根因是 `TestWebApplicationFactory` 用 InMemory provider 而 `IpSecurityService` 的 `ExecuteDeleteAsync` 无法翻译（测试工厂已改 SQLite，CI 全绿）。
- 影响：流水线永远红灯，`publish` job 依赖 `backend:build`，正常合并发布受阻；团队会逐渐忽略红灯。
- 修复：测试工厂改用 SQLite 内存库（与生产一致），或为 InMemory 提供兼容实现；确保 CI 全绿后再作为门禁。

---

## 4. 其他观察（2026-12-24 更新）

- ~~死代码~~：`CreateSessionAsync`、`GetLaunchableAppsAsync` 已删除。
- ~~流量统计~~：`BytesSent/BytesReceived` 已由 Gateway 在心跳/关闭回调中上报累计值；`BytesSent`=服务端→浏览器，`BytesReceived`=浏览器→服务端。
- `FeishuNotificationService` 的告警仍是 `fire-and-forget`（`_ = SendAlertAsync`），无投递状态记录，告警丢失不可追溯。
- 会话状态机现已支持 `Active → Disconnected`（隧道关闭回调）与 `Active/Disconnected → LoggedOff`（显式结束/租约超时回收）。

---

## 5. 建议修复顺序

`P0-1 → P0-2 → P0-3 → P1-1 → P1-2 → P1-3 → P2-1 → P2-2 → P2-3`

## 6. 验证清单

1. 管理员结束会话后，WMI 查询确认真实 RDS 会话已注销；失败时返回明确错误。
2. 普通用户会话列表只显示 Active/Disconnected；历史会话可从管理员页查询。
3. 浏览器进程被杀后 90 秒内，会话自动回收为 LoggedOff。
4. 远程打印触发后，前端打印任务列表可见记录。
5. 两个 Web 实例部署下，Email 2FA 验证码可跨实例校验。
6. 同一网关票据重放第二次被拒绝。
7. 匿名访问 `/metrics` 返回 401/403。
8. CI `dotnet test` 全绿，publish job 可正常触发。

---

## 7. 修复状态（2026-12-21）

按 `P0-1 → P0-2 → P0-3 → P1-1 → P1-2 → P1-3 → P2-1 → P2-2 → P2-3` 全部完成。改动已于 2026-12-24 提交并推送（commit `7df1fca`），GitHub Actions CI 通过。

| 项 | 落地方式 |
|---|---|
| **P0-1** | `SessionService.EndSessionAsync` 三层闭环：WMI session &gt;0 调 `RdsManager.LogoffSession`；按 `ConnectionId` 调 Gateway `/internal/close/{id}` 强制关闭 WebSocket+guacd；状态落库 `LoggedOff`。任一步失败在返回 message 中显式暴露，不再静默成功。 |
| **P0-2** | `GetUserSessionsAsync` 只返回 Active/Disconnected；新增 `GET /api/sessions/history`（Admin）与 Dashboard「查看历史会话」切换；历史记录不显示结束按钮。 |
| **P0-3** | Gateway 隧道关闭回调 Web `POST /api/internal/sessions/end`（X-Internal-ApiKey 服务间认证）；每 30s 心跳刷新 `LastSeenAt`；Web `SessionLeaseMonitor` 每 30s 扫描超过 90s 无心跳的会话并回收为 LoggedOff。 |
| **P1-1** | `PrintDialog.tsx` 改为真实通知中心（事件 + 最近 3 条），`useGuacSession.onPrint` 先记录任务再下载；RemoteDesktop / RemoteApp 会话页挂载通知。 |
| **P1-2** | 新增 `EmailVerificationCode` 表与迁移 016；OTP 仅存 SHA256 哈希、5 分钟 TTL、错误 5 次作废、一次性消费；`EmailService` 改 Scoped，发码/校验跨实例可用。 |
| **P1-3** | 桌面会话建档写入 `ServerId` 与 `ConnectionId`；RemoteApp 凭据携带 sessionId，connect-app 回写连接 id；`LoadBalancerService.PickLeastSessionsAsync` 改从 Sessions 表按 ServerId 实时聚合。 |
| **P2-1** | Gateway 校验 ticket 后消费 `jti`（3 分钟 TTL 集合），同一票据第二次握手返回 401。 |
| **P2-2** | `/metrics` 增加 `RequireRole("Admin")`，匿名 401、普通用户 403。 |
| **P2-3** | 测试工厂改 SQLite 共享缓存内存库 + 统一走带锁 `DbMigrationService.Apply`；修复迁移脚本旧表名 `RdsServers/RdsSessions` 与当前 `Servers/Sessions` 不一致导致的启动失败；NUGet 浮动版本改固定版本。 |

### 验证结果

- `tsc -b`：**0 error** ✅
- `vite build`：**成功**，路由分包正常 ✅
- Web `dotnet build`：**0 Warning / 0 Error** ✅
- Gateway `dotnet build`：**0 Warning / 0 Error** ✅
- `dotnet test`：**25/25 Passed**（原 23/25 失败）✅

### 仍需真实环境验证

1. WMI 注销需 Windows RDS 主机；非 Windows 环境 `RdsManager` 安全降级，返回告警文案。
2. 票据重放、网关强制关闭、跨实例 Email 2FA 需 Web + Gateway + guacd 同时运行。
3. Docker Compose 现要求 `.env` 提供 `WINGATE_INTERNAL_KEY`，否则容器启动失败（防止默认共享密钥上线）。

### 附带修复

`DbMigrationService` 的表名归一化同时修复了**生产全新库启动失败**的隐藏问题：迁移脚本硬编码旧表名，而当前 EF 模型创建的是 `Servers`/`Sessions`。
