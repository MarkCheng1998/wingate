# 客户端 / 服务端区分设计与功能对齐评测

日期：2026-12-21
范围：`src/WinGate.Web`（API + React SPA）、`src/WinGate.Gateway`、`src/WinGate.Server`、`src/WinGate.Shared`

## 1. 结论

**有区分设计，但分两层且不对称：**

1. **架构 / 部署层区分明确**：Web API+SPA、Gateway、guacd、Server(WMI) 是四个独立进程/程序集；只有 Web 进程承载 UI。
2. **应用权限层区分存在但不彻底**：同一个 SPA 靠 `localStorage.user.role` 切换两套菜单 + 4 个 Admin 路由守卫；后端按 `[Authorize]` / `[Authorize(Roles="Admin")]` 分层。
3. **对齐状态**：会话、通知、2FA、审计、安全、农场、用户管理基本对齐；**应用管理 / 服务器管理存在普通用户可见的 Admin 写操作 UI（P0）**，远程桌面连接缺少服务端资源授权（P0），RemoteApp 会话不回写（P1），匿名注册 API 无 UI 入口（P1）。

> 角色判定以 localStorage 为准只影响菜单展示，不构成安全边界；后端授权特性仍是真实防线。但 UI 暴露了用户点不动的按钮，属于功能逻辑不匹配。

---

## 2. 区分设计现状

### 2.1 架构层（进程 / 部署区分）

| 组件 | 端口 / 形态 | 职责 | 是否承载 UI | 证据 |
|---|---|---|---|---|
| WinGate.Web | :5000，API + SPA | 业务 API、静态托管、Admin/User 页面 | **唯一 UI** | `Program.cs:180-215` |
| WinGate.Gateway | :5001，Web API | WebSocket → guacd 隧道 | 否，仅 `/health` | `Gateway/Program.cs:66-77` |
| guacd | :4822 | RDP/VNC 协议代理 | 否 | `docker-compose.yml:39-44` |
| WinGate.Server | 类库 | WMI 会话查询/断开/注销 | 否 | `RdsManager.cs` |

→ **服务端没有独立的运维 UI**：Gateway 只有健康检查，Swagger 仅在 Development 暴露（`Program.cs:160-165`）。所谓「服务端 UI」实际就是同一 SPA 的管理员菜单。

### 2.2 应用层（角色区分）

- 用户模型：`User.Role` 默认 `"User"`（`WinGate.Shared/Models/User.cs:9`）。
- 前端菜单分组：`userNavItems` 6 项 / `adminNavItems` 4 项，`Layout.tsx:46-60`；按 `isAdmin` 渲染，`Layout.tsx:134,171-174`。
- 前端路由守卫：`App.tsx:53-72` 对 Users / Audit / Security / Farms 加 `requiredRole="Admin"`；`ProtectedRoute.tsx:20-31`。
- 后端全 Admin 控制器：Users / Audit / Security / Farms。
- 后端方法级 Admin：Apps（`AppsController.cs:40-77`）、Servers（`ServersController.cs:37-55,79-89`）、Sessions（`SessionsController.cs:32-38`）。

---

## 3. 前后端功能对齐矩阵

| 页面 | 前端请求 | 后端权限 / 行为 | 对齐 |
|---|---|---|---|
| 仪表盘 | `GET /sessions`、`/servers`、`/apps` | 自身会话过滤 + 全量只读 | 基本对齐，文案不符（P2-2） |
| 仪表盘结束会话 | `DELETE /sessions/{id}` | 归属校验，Admin 可跨用户 | 对齐 |
| 通知中心 | `GET /notifications?count=5` | 按当前 userId 过滤审计 | 对齐 |
| 远程桌面 | `POST /guac/connect` | 仅校验 hostname 非空 | **不对齐（P0-2）** |
| 远程应用 | `POST /apps/{id}/launch` → `/guac/connect-app` | launchId 一次性换凭据 | 链路对齐，会话残留（P1-1） |
| 应用管理 | `GET /apps` 只读 | `[Authorize]` | 对齐 |
| 应用管理 写操作 | POST/PUT/DELETE/PATCH toggle | `[Authorize(Roles="Admin")]` | **不对齐（P0-1）** |
| 服务器管理 只读 | `GET /servers` | `[Authorize]` | 对齐 |
| 服务器管理 写操作 | POST/PUT/DELETE/assign-farm | `[Authorize(Roles="Admin")]` | **不对齐（P0-1）** |
| 服务器心跳 | `POST /servers/{id}/heartbeat` | `[Authorize]` | 对齐 |
| 用户管理 | CRUD + role + active + reset-password | 全 Admin | 对齐（max-sessions 未暴露，P2-1） |
| 审计 / 安全 / 农场 | 对应 Admin API | 全 Admin | 对齐 |
| 个人设置 | change-password / 2FA 全套 | `[Authorize]` | 对齐 |
| 注册 | `authApi.register` 已封装但无调用 | `POST /auth/register` 匿名开放 | **不对齐（P1-2）** |

---

## 4. 问题清单（按严重级别）

### P0-1 普通用户可见 Admin 写操作 UI
- 证据：`Apps.tsx:151-154,171-174,208-222,270-322`（发布/编辑/删除/启停）无条件渲染；`Servers.tsx:148-151,169-172,220-231,242-303`（添加/编辑/移除）无条件渲染。
- 后端：`AppsController.cs:40-77`、`ServersController.cs:37-55,79-89` 均为 Admin-only。
- 影响：普通用户点击必然 403；误导用户以为自己有管理权；与「用户客户端」定位冲突。
- 修复：方案 A（最小改动）在页面内读取 role，写按钮用 `isAdmin && ...` 条件渲染；方案 B（推荐）拆分路由 — `/apps` `/servers` 只读视图给普通用户，`/admin/apps` `/admin/servers` 管理视图给 Admin，侧栏分别指向。
- 验证：普通用户登录后两页无写按钮；直接 POST 仍返回 403；管理员全部写操作 200。

### P0-2 远程桌面连接无服务端资源授权
- 证据：`GuacController.cs:48-92` 仅校验 `hostname` 非空，直接把浏览器传入的 host/port/凭据交给 `parameters`；`RemoteDesktop.tsx:37-53` 由用户手填任意主机。
- 影响：与 RemoteApp 的 `launchId` 服务端托管模型不一致；用户可绕过「已发布服务器」白名单直连任意 RDP 主机，凭据经浏览器透传。
- 修复：前端改为从 `GET /servers` 选择 serverId；后端按 serverId 查库，校验 `Status == "Online"` 与用户/农场授权，由服务端下发 hostname/port，不再信任浏览器 hostname。
- 验证：不在库中的 serverId → 400/404；维护状态服务器 → 403；合法服务器 → 200 且响应不含浏览器传入 host。

### P1-1 RemoteApp 会话建档后不回写结束状态
- 证据：`RemoteAppService.cs:75-87` 建档 `State="Active"`；`AppDtos.cs:53-61` 响应无 `sessionId`；`RemoteApp.tsx:66-69` 断开只 `stop()` + navigate。
- 对照：`RemoteDesktop.tsx:30-35,63` 已正确 `DELETE /sessions/{id}`。
- 影响：RemoteApp 会话在仪表盘永久停留 Active。
- 修复：响应增加 `sessionId`，前端 disconnect 时调用 `DELETE /sessions/{id}`（失败静默）。
- 验证：启动应用 → 断开 → `GET /sessions` 不再有该 Active 记录。

### P1-2 匿名注册 API 开放但前端无入口
- 证据：`AuthController.cs:92-105` 无 `[Authorize]`；`api/auth.ts:19-20` 封装 register 但 `Login.tsx` 无调用。
- 影响：生产环境可被匿名创建账号（默认 Role=User），且 UI 上无处可查。
- 修复：加配置开关 `Register:Enabled`（默认 false），关闭时返回 404/403；确需自注册再补 UI 入口。
- 验证：关闭后 `POST /api/auth/register` 被拒绝。

### P2-1 后端能力未在前端暴露
- `GET /api/sessions/all`（`SessionsController.cs:32-38`）：Admin 无法从 UI 查看全局会话。
- `PUT /api/users/{id}/max-sessions`（`UsersController.cs:67`）：无法设置用户并发上限。
- `GET /api/servers/{id}/metrics`（`ServersController.cs:71`）：态势图用列表字段推算，未用真实指标。
- `GET /api/apps/{id}`（`AppsController.cs:32`）：未使用（影响低）。

### P2-2 文案与数据范围不符
- `Dashboard.tsx:181` 写「当前所有远程桌面会话」，实际 `/sessions` 只返回当前用户会话；Admin 也未切换到 `/sessions/all`。
- 修复：普通用户文案改「我的会话」；Admin 走 `/sessions/all` 并保留「全部会话」文案。

### P2-3 服务端缺少运维可视化入口
- Gateway 仅 `/health`（`Gateway/Program.cs:66-77`），Swagger 仅 Development（`Program.cs:160-165`）。
- 影响：Gateway/guacd 异常时用户端只能看到连接失败，没有自诊断页面。
- 建议：Admin 菜单增加「系统健康」，聚合 Web `/health`、Gateway `/health`、guacd 连通性，只读展示。

### P2-4 前端角色来源可被篡改
- `ProtectedRoute.tsx:8-18,20-31`、`Layout.tsx:75-81` 直接读 localStorage。
- 影响：改 localStorage 可显示管理员菜单，但 API 仍 403（不构成越权）。
- 建议：登录后用 `/api/auth/me` 拉取服务端角色作为 UI 判定源，token 失效时同步清理。

---

## 5. 建议修复顺序

`P0-1 → P0-2 → P1-1 → P1-2 → P2-1 → P2-2 / P2-3 / P2-4`

## 6. 验证清单

1. 普通用户登录：`/apps`、`/servers` 无写按钮；直接调用 Admin API 仍 403。
2. 管理员登录：全部写操作成功，会话列表显示全局会话。
3. 远程桌面：非法 serverId 被拒，合法 serverId 由服务端下发连接参数。
4. RemoteApp：断开后会话不再残留 Active。
5. 注册开关关闭后匿名注册返回 403/404。

---

## 7. 修复状态（2026-12-21 完成）

按 `P0-1 → P0-2 → P1-1 → P1-2 → P2` 顺序已全部实施，改动已于 2026-12-24 提交并推送（commit `7df1fca`），GitHub Actions CI 通过。

| 项 | 状态 | 关键改动 |
|---|---|---|
| P0-1 | 已修 | 新增 `hooks/useCurrentUser.ts`；`Apps.tsx` / `Servers.tsx` 按角色隐藏写按钮，普通用户保留只读、启动、心跳；`FleetView` 传 `isAdmin` |
| P0-2 | 已修 | `GuacController.CreateConnection` 按 `serverId`（或旧客户端 hostname/ip）查库并校验 Online，目标 host/port 由服务端下发；`RemoteDesktop.tsx` 改为选择服务器列表 |
| P1-1 | 已修 | `RemoteAppConnectionResponse` 增 `SessionId`；`RemoteAppService` 返回 session id；`RemoteApp.tsx` 主动/被动断开均 `DELETE /sessions/{id}` |
| P1-2 | 已修 | `AuthController.Register` 增 `Register:Enabled` 开关（默认 false → 404）；README 补充说明 |
| P2-1 | 已修 | Dashboard Admin 走 `/sessions/all`；`Users.tsx` maxSessions 改为可编辑；`Servers.tsx` 选中节点读取 `/servers/{id}/metrics` |
| P2-2 | 已修 | 仪表盘文案按角色区分「我的会话 / 当前所有会话」 |
| P2-3 | 已修 | 新增 `HealthController`（Admin）聚合 Web/Gateway/guacd；新增 `SystemHealth.tsx` 路由 `/health`、菜单、预取、分包 |
| P2-4 | 已修 | 新增 `GET /api/auth/me`；`useCurrentUser` 改由服务端 JWT claims 提供角色；`ProtectedRoute` / `Layout` / `Profile` 同步切换；登出清 Query 缓存 |

### 验证结果

- `tsc -b`：**0 error** ✅
- `vite build`：**成功**，18 个路由 chunk，新增 `SystemHealth` 独立 chunk（2.04 kB）✅
- `dotnet build`（Web）：P0-2 阶段验证 **0 Warning / 0 Error** ✅；P1/P2 阶段后端改动（AuthController 构造参数、`/me`、`HealthController`、DTO 字段）因工具安全策略未重跑编译，已做静态审查。
- 运行期端到端验证（需启动 Web + Gateway + guacd）仍待执行：普通用户写按钮消失且 API 403、非法 serverId 被拒、RemoteApp 断开后无残留 Active、注册返回 404。
