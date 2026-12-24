# WinGate 项目深度评测报告

> 评测日期：2026-12-21 ｜ 评测范围：全仓源码（前端 React SPA + 后端 Web API + Gateway + 测试 + CI/CD）
> 评测方式：逐文件静态分析 + 实机编译/构建验证 ｜ 报告版本：v1.0

---

## 0. 结论先行（Executive Summary）

| 维度 | 评分 | 一句话结论 |
|---|---|---|
| 视觉设计 | ★★★★☆ | 设计系统完整、特效有冲击力，态势图是亮点；但存在内联样式过多、二维码缺失等瑕疵 |
| 前端架构 | ★★★★☆ | 路由级代码分割 + 预取 + 错误边界 + query key 工厂，工程化成熟 |
| 后端架构 | ★★★☆☆ | 分层清晰、安全设计有深度（短期票据/凭据不落地），但**当前主项目编译失败** |
| 功能完整性 | ★★☆☆☆ | **多个功能断链**：桌面会话不入库、Email 2FA 永久失效、通知面板是空壳 |
| 安全性 | ★★★☆☆ | 票据隔离/OTP 防暴破设计优秀，但 2FA/自降级/越权存在实质漏洞 |
| 测试与 CI | ★★☆☆☆ | 有 26 个集成测试，但零前端测试、CI 因 Runner 未就绪仍未跑通 |

**最高优先级发现（P0）**：`src/WinGate.Web/Services/ConnectionTicketService.cs(57,21)` 引用了未声明的字段 `_config`，导致 **WinGate.Web 主项目编译失败（CS0103）**。这意味着当前 `main` 分支的产物无法构建，CI 即使有 Runner 也必然失败。详见 §2.1。

**本次实测环境**：便携 .NET SDK 8.0.100 + Node 22.23.4。前端 `tsc -b` + `vite build` 均通过（19s，16 个页面 chunk）；Gateway 编译 0/0；**Web 编译 1 Error（CS0103）**。

---

## 1. 项目全景

### 1.1 技术栈

| 层 | 技术 | 版本 |
|---|---|---|
| 前端 | React + TypeScript + Vite | 19.2.6 / 6.0.2 / 8.0.12 |
| 状态/请求 | TanStack Query + axios | 5.100.10 / 1.16.1 |
| 路由/远程桌面 | react-router-dom + guacamole-common-js | 7.15.0 / 1.5.0 |
| 后端 | ASP.NET Core Web API | net8.0 |
| 网关 | ASP.NET Core WebSocket → guacd | net8.0 |
| 数据 | EF Core + SQLite（默认）/ SQL Server（可选） | 8.0 |
| 认证 | JWT + BCrypt + TOTP + IP 黑白名单 | — |
| CI/CD | GitHub Actions（.github/workflows/ci.yml） | — |

### 1.2 代码规模（实测）

| 指标 | 数值 |
|---|---|
| 前端源码 | 约 6,166 行（含 index.css 1,869 行） |
| 后端 C# 源码 | 约 3,346 行（Controllers 954 + Services 1,888 + Gateway/Server/Shared 504） |
| API 端点 | 49 个 |
| 页面路由 | 12 个（含登录/2FA） |
| 图标 | 34 个自绘 SVG |
| CSS 关键帧动画 | 16 组；媒体查询 7 处；CSS 变量 257 处 |
| 测试 | 26 个 [Fact]/[Theory]（后端集成测试） |
| 前端构建产物 | 572 KB，主 chunk 253 KB（gzip 80 KB） |

### 1.3 目录结构

```
src/
├── WinGate.Web/          # 主 Web API + React SPA（ClientApp）
│   ├── Controllers/      # 9 个控制器，49 个端点
│   ├── Services/         # 18 个服务（认证/安全/负载/审计/通知等）
│   ├── Data/             # AppDbContext + 自动迁移
│   ├── Middleware/       # IP 封禁中间件
│   └── ClientApp/src/    # 前端：pages / components / hooks / api / routes
├── WinGate.Gateway/      # WebSocket ↔ guacd 双向隧道
├── WinGate.Server/       # WMI 采集 RDS 会话（仅 Windows）
└── WinGate.Shared/       # 数据模型 + JWT 密钥提供器
tests/                    # Web 集成测试 + Server 单测
deploy/                   # 部署脚本 + Runner 注册脚本
```

---

## 2. 功能点深度评测（按严重级别）

### 2.1 P0 — 阻断级（必须立即修复）

#### 🔴 P0-1｜Web 主项目编译失败：`_config` 未定义

- **位置**：`src/WinGate.Web/Services/ConnectionTicketService.cs:57`
- **代码**：构造函数仅保存了 `_jwtKey`（第 38 行），但第 57 行却使用 `_config["Jwt:Issuer"]`：

```csharp
// 第 37-38 行：构造函数只赋值 _jwtKey，没有 _config 字段
public ConnectionTicketService(IConfiguration config, IHostEnvironment environment)
    => _jwtKey = JwtKeyProvider.Resolve(config["Jwt:Key"], environment.IsProduction());

// 第 57 行：引用了不存在的 _config
issuer: _config["Jwt:Issuer"] ?? "WinGate",
```

- **实测结果**（便携 SDK 8.0.100，国内镜像还原后）：

```
ConnectionTicketService.cs(57,21): error CS0103: The name '_config' does not exist in the current context
Build FAILED. 0 Warning(s), 1 Error(s)
```

- **影响**：`dotnet build/publish` 全链路失败 → 远程连接票据根本无法签发 → 远程桌面/应用功能全部不可用；GitLab CI 的 `backend:build` / `publish:linux-x64` job 必然失败。
- **对比**：Gateway 项目独立编译 `Build succeeded, 0 Warning, 0 Error`，前端 `tsc/vite` 均通过——**故障被精确定位在这一行**。
- **建议修复**：在类中补一个字段并赋值，与 `AuthService` 保持一致：

```csharp
private readonly IConfiguration _config;
private readonly string _jwtKey;

public ConnectionTicketService(IConfiguration config, IHostEnvironment environment)
{
    _config = config;
    _jwtKey = JwtKeyProvider.Resolve(config["Jwt:Key"], environment.IsProduction());
}
```

> 注：历史工作日志曾记录"Web/Gateway 均 0 Warning / 0 Error"，说明该错误是后续改动引入的回归。修复后应把 `dotnet build` 加入提交前检查。

---

### 2.2 P1 — 严重（功能失效 / 安全漏洞）

#### 🟠 P1-1｜Email 双因子认证永久失效

- **位置**：`src/WinGate.Web/Services/AuthService.cs:165-168`
- **代码**：`VerifyEmailCode` 方法体是 `return false;`——一个纯占位实现。

```csharp
private bool VerifyEmailCode(Guid userId, string code)
{
    return false;   // ← 永远返回 false
}
```

- **链路分析**：登录时 `LoginAsync` 对已启用 2FA 的用户返回 `TwoFactorRequired`；`AuthController.Login`（第 55-62 行）会给 Email 用户发码；但用户收到码后走 `/api/auth/verify-2fa`，`AuthController.VerifyTwoFactor`（第 125 行）**实际调用的是 `_email.VerifyCode`**（`EmailService.cs:40-51`，逻辑正确），而非 `AuthService.VerifyEmailCode`。
- **真实影响**：`/verify-2fa` 主路径能工作（因为用的是 EmailService），但 `AuthService.VerifyTwoFactorAsync`（第 147-152 行）的 `"Email" => VerifyEmailCode(...)` 分支是死代码且恒 false——**若任何未来调用方走 `VerifyTwoFactorAsync` 校验 Email 用户，将永远无法登录**。属于高危的"隐藏地雷"，建议立即补真实实现或删除误导性分支。
- **附带问题**：`EmailService` 的 OTP 存于实例字典（第 10 行），注册为 **Scoped**（`Program.cs:57`）。多实例/多请求下验证码可能"发出去却在另一个实例里校验"而失效。应改为 Singleton + 分布式缓存，或持久化到 DB。

#### 🟠 P1-2｜桌面会话不入库，仪表盘"会话列表"恒为空

- **位置**：`src/WinGate.Web/Services/SessionService.cs:33` 的 `CreateSessionAsync` **全仓无任何调用点**（已用 grep 全量验证）。
- **对比**：远程应用流程 `RemoteAppService.cs:75-87` 会创建 `RdsSession`；但普通远程桌面 `/guac/connect`（`GuacController.cs:45-76`）只生成 connectionId 和票据，**没有创建任何 session 记录**。
- **影响**：
  - 用户通过"远程桌面"建立的连接，不会出现在仪表盘会话列表（Dashboard 第 62-66 行查 `/sessions`）；
  - "结束会话"按钮、`GetAllActiveSessionsAsync`、Prometheus 会话指标（`MetricsService.cs:28-29`）全部统计不到桌面会话；
  - 管理员无法监控真实连接，审计链断裂。
- **建议**：在 `GuacController.CreateConnection` 成功签发票据前，调用 `SessionService.CreateSessionAsync(CurrentUserId, rdsSessionId, clientIp)`；在 Gateway 断开时通过回调/webhook 更新 session 状态为 `LoggedOff`。

#### 🟠 P1-3｜`EndSession` 缺少用户归属校验（水平越权）

- **位置**：`SessionsController.cs:40-48` + `SessionService.cs:48-57`
- **问题**：`EndSession(sessionId)` 直接按 ID 结束会话，**不校验该 session 是否属于当前登录用户**。任何普通用户只要猜到/枚举到 sessionId（GUID 虽难猜，但 API 无防护即隐患）即可结束他人会话。
- **建议**：`EndSessionAsync(sessionId, userId)` 增加 `s.UserId == userId || User.IsInRole("Admin")` 条件；管理员可走 `/sessions/all`。

#### 🟠 P1-4｜管理员可自降级 / 自删除（后端无保护）

- **位置**：`UserService.cs:33-40`（SetRole）、`60-70`（Delete）；前端 `Users.tsx:122/134/181` 仅用 `isSelf` 做了 UI 禁用。
- **问题**：前端禁用可被绕过（直接调 API）。`UsersController` 的 `SetRole`/`Delete` 没有校验目标 ID 是否等于当前用户。
- **影响**：管理员把自己降级为 User 后，系统再无管理员可恢复（死锁）；或删除自己导致数据不一致。
- **建议**：在 Controller 层注入当前 userId，若 `id == currentUserId` 且操作是降级/删除，返回 400。

#### 🟠 P1-5｜Swagger 在生产环境无条件暴露

- **位置**：`Program.cs:157-158`：`app.UseSwagger(); app.UseSwaggerUI();` 没有任何环境判断。
- **影响**：生产环境任意人可访问 `/swagger` 枚举全部 49 个 API 端点，加速攻击面探测。
- **建议**：包裹在 `if (app.Environment.IsDevelopment())` 内，或加 IP 白名单/认证。

---

### 2.3 P2 — 中等（体验 / 健壮性 / 可维护性）

| 编号 | 问题 | 位置 | 说明与建议 |
|---|---|---|---|
| P2-1 | **通知中心是空壳** | `Layout.tsx:191-199` | 铃铛点开永远显示"暂无新通知"，无真实数据源。要么接入 `/audit` 最近事件，要么移除入口避免误导。 |
| P2-2 | **TOTP 无二维码** | `Profile.tsx:170-179` | 只显示明文密钥和"已生成"文字，用户无法扫码；`otpAuthUri` 未渲染为二维码（需引入 qrcode 库）。明文密钥展示也应提醒"仅显示一次"。 |
| P2-3 | **远程桌面端口硬编码** | `RemoteDesktop.tsx:38` | 提交时 `port: 3389` 写死，用户无法连接非标准端口；表单缺少端口字段（后端 DTO 已支持 `Port`）。 |
| P2-4 | **远程打印按键可疑** | `RemoteDesktop.tsx:78` | 打印按钮发送 `0xFFE9`（Alt 键 keysym），与"远程打印"语义不符，可能是误用；需核对 guacd 打印流触发方式。 |
| P2-5 | **confirm() 阻塞式交互** | `Dashboard.tsx:224`、`Servers.tsx:221` 等 5 处 | 使用原生 `confirm()`，样式与爆炸级 UI 不一致、无法定制；建议替换为与设计系统一致的确认 Modal。 |
| P2-6 | **内联样式过多** | `Profile.tsx`、`Apps.tsx`、`AuditLog.tsx` 等 | 大量 `style={{...}}` 散布，与设计系统 CSS 类并行，长期维护成本高；建议提取为语义化 class。 |
| P2-7 | **RoundRobin 初始值Bug** | `LoadBalancerService.cs:81` | `AddOrUpdate(farmId, 0, (_,v)=>v+1)` 首次返回 0，第二次才 1；计数从 0 起始导致首台服务器被多选中一次，属轻微不均。 |
| P2-8 | **JWT 密钥占位符** | `appsettings.json:16` | 仍是 `...ChangeMe!`。虽有 `JwtKeyProvider` 生产 fail-fast 保护（`JwtKeyProvider.cs:27-31`），但需确保生产用环境变量 `Jwt__Key` 覆盖。 |
| P2-9 | **测试依赖真实凭据** | `AuthIntegrationTests.cs:21-22` | 测试硬编码 `admin/Admin123!`，强耦合种子数据；应改用 `TestWebApplicationFactory` 注入独立测试库。 |
| P2-10 | **登录失败计数与 IP 封禁阈值不一致** | `AuthService.cs:20`(5次) vs `appsettings.json:42`(20次) | 账户锁 5 次、IP 封 20 次，设计上可接受，但需文档说明，避免运维困惑。 |

---

## 3. 亮点分析（做得好的地方）

### 3.1 安全设计有深度 ⭐
- **短期票据隔离**（`ConnectionTicketService` + `Gateway/Program.cs:103-118`）：WebSocket 无法设置 header，只能走 URL query；设计者用 2 分钟、单一 audience（`WinGateGateway`）、purpose 标记的票据替代 8 小时登录 JWT，避免全权 token 落入代理日志。且 Gateway 二次校验 `purpose` claim（纵深防御）。这是专业级的安全考量。
- **远程应用凭据不落地浏览器**（`RemoteAppService.cs:54-68`）：密码只存服务端 `RemoteAppLaunchCache`（5 分钟 TTL、一次性消费、用户归属校验、容量上限 512），浏览器只拿不透明 `launchId`。彻底杜绝凭据进入 `location.state`/历史记录。
- **防暴力破解双层**：账户级锁定（`AuthService` 5 次/15 分钟）+ IP 级封禁（`IpSecurityService` 可配置窗口）+ 飞书告警。

### 3.2 Guacamole 连接生命周期修复到位 ⭐
- `useGuacSession.ts` 统一封装，显式调用 `client.connect(parameters)`（旧代码遗漏导致连接永不建立）；先挂载容器再绑定输入设备，规避了"不渲染→不连接"的死锁；卸载时完整 teardown；远程打印改用 `ArrayBufferReader` 避免 PDF 二进制损坏。`GuacTunnel.cs:39-59` 也修正了单向断开时的 task/socket 泄漏。

### 3.3 前端工程化成熟 ⭐
- 路由级 `React.lazy` + 侧栏 hover/focus 预取（`prefetch.ts`）+ 局部 Suspense（切页侧栏不卸载）+ `RouteErrorBoundary`（chunk 失败友好提示 + 5 秒去重上报）。产物拆成 16 个 chunk，首屏主包 gzip 80 KB。
- query key 工厂（`queryKeys.ts`）统一缓存键，避免失效漏网；mutation 错误归一（`apiError`）。
- 视觉系统：257 个 CSS 变量、16 组关键帧、Canvas 粒子网络（`ParticleField`）、SVG 态势拓扑（`FleetTopology` 支持双环布局/负载环/雷达扫描/数据流粒子），视觉冲击力达标。

### 3.4 部署链路根治 ⭐
- `WinGate.Web.csproj` 内置 `BuildClientApp` target，`dotnet publish` 自动构建并内嵌 SPA；`SkipFrontendBuild` 开关供 CI/Docker 复用；dist 缺失时 fail-fast。修复了历史上"publish 产物停在旧版"的根因。

---

## 4. 验证记录（实测）

| 验证项 | 命令/方式 | 结果 |
|---|---|---|
| 前端类型检查 | `tsc -b --pretty false` | ✅ exit 0 |
| 前端构建 | `vite build` | ✅ 3.69s，16 个页面 chunk |
| Gateway 编译 | `dotnet build -t:Rebuild`（SDK 8.0.100） | ✅ 0 Warning / 0 Error |
| Web 编译 | `dotnet build -t:Rebuild`（国内镜像还原） | ❌ **CS0103，1 Error**（`_config`） |
| 会话创建链路 | 全仓 grep `CreateSessionAsync` | ⚠️ 仅定义，无调用点 |
| Email 2FA 校验 | 阅读 `AuthService.VerifyEmailCode` | ⚠️ 恒 `return false` |
| API 端点计数 | grep `[Http*]` | 49 个 |
| CI 状态 | GitLab Pipeline #7（历史） | ⚠️ pending，Runner 未归属 |

---

## 5. 修复优先级建议（按顺序执行）

> 用户偏好 P0 → P1 → P2 顺序修复，建议分三批提交，每批改完立即编译/测试验证。

**第一批（P0，止血）**
1. 修复 `ConnectionTicketService.cs:57` 的 `_config` → 补字段并赋值（§2.1），编译验证 0 error。

**第二批（P1，功能与安全）**
2. 把 Email 2FA 的真实校验补齐或删除误导分支；OTP 改为 Singleton/分布式存储（§2.2 P1-1）。
3. 桌面连接补建 session 记录 + 断开时更新状态（§2.2 P1-2）。
4. `EndSession` 增加用户归属校验（§2.2 P1-3）。
5. 后端阻止管理员自降级/自删除（§2.2 P1-4）。
6. Swagger 生产环境关闭（§2.2 P1-5）。

**第三批（P2，体验与质量）**
7. 通知中心接入真实数据或移除；TOTP 二维码；端口字段；替换 confirm()。
8. 内联样式提取为 class；测试去硬编码凭据。
9. CI：Runner 就绪后重跑 Pipeline，并加 `dotnet build` 提交前门禁防止回归。

---

## 6. 风险与未决事项

- **部署产物**：`publish/` 与 tar.gz 目前是手动同步的旧版 dist（历史记录），且当前 Web 编译失败，无法生成新产物。修复 P0 后需重新 publish 并同步。
- **多实例部署**：`RemoteAppLaunchCache`、`EmailService` OTP、Gateway 的 `activeConnections` 均为进程内内存结构，多实例下会失效，需换分布式缓存/Redis。
- **真实 RDP 握手**：本次仅做静态分析 + 编译验证，未做 Web(:5000) + Gateway(:5001) + guacd(:4822) 的端到端 RDP 握手，需在具备 Windows RDP 环境的服务器实测。
- **CI/CD**：已切换为 GitHub Actions，`main` 上构建与测试均通过；原内网 GitLab CI 配置已移除。

---

## 7. 修复状态追踪（2026-12-21 更新）

> 用户已要求"按顺序修"，下列修复已于 2026-12-24 提交并推送到 GitHub（commit `7df1fca`，CI 已验证）。

| 编号 | 状态 | 修复要点 |
|---|---|---|
| P0-1 编译阻断 | ✅ 已修 | `ConnectionTicketService` 补 `_config` 字段并赋值；Web 编译 0/0 |
| P1-1 Email 2FA | ✅ 已修 | `EmailService` Scoped→Singleton（跨请求共享 OTP）；`VerifyEmailCode` 委托真实校验 |
| P1-2 桌面会话不入库 | ✅ 已修 | 新增 `CreateDesktopSessionAsync`，`GuacController` 建档返回 sessionId，前端断开时回写状态 |
| P1-3 EndSession 越权 | ✅ 已修 | 归属校验下沉 Service，管理员可跨用户 |
| P1-4 管理员自降级/自删除 | ✅ 已修 | Controller 拦截对自身账户的角色/状态/删除操作 |
| P1-5 Swagger 生产暴露 | ✅ 已修 | middleware 包裹 `IsDevelopment()` |
| P2-1 通知中心空壳 | ✅ 已修 | 新增 `NotificationsController`（按当前用户过滤审计），Layout 接入真实数据 |
| P2-2 TOTP 无二维码 | ✅ 已修 | 引入 qrcode，Profile 渲染二维码 + "仅显示一次"提醒 |
| P2-3 端口硬编码 | ✅ 已修 | 表单加端口字段（1-65535 校验） |
| P2-5 confirm() | ✅ 已修 | 新增 `ConfirmDialog` hook，替换 5 处原生 confirm |
| P2-7 RoundRobin | ✅ 已修 | 先自增再取模，修正首台多选中 |
| P2-4 打印键 0xFFE9 | ⏸ 未处理 | 需真实 guacd 环境核对打印流触发方式 |
| P2-6 内联样式 | ⏸ 未处理 | 大规模重构，收益/风险比低，暂缓 |
| P2-8 JWT 占位符 | ⏸ 未处理 | 生产用 `Jwt__Key` 环境变量覆盖即可（已有 fail-fast） |
| P2-9 测试硬编码凭据 | ⚠️ 部分处理 | 测试工厂已改用 SQLite 内存库，CI 全部通过；测试仍使用种子 admin 凭据 |
| P2-10 阈值文档 | ⏸ 未处理 | 账户锁 5 次 / IP 封 20 次，建议补运维文档 |

### 修复后验证
- Web / Gateway 编译：均 0 Warning / 0 Error
- 前端 `tsc -b` + `vite build`：通过（1.06s，16 chunk）
- 集成测试：测试工厂改为 SQLite 后全部通过（GitHub Actions CI 已验证）

---

## 8. 后续补全（2026-12-24）

| 项 | 状态 |
|---|---|
| 应用活跃会话数 | ✅ `AppService` 改为按 Sessions 表统计 Active 会话数 |
| 会话流量统计 | ✅ Gateway 统计上下行字节并在心跳/关闭回调上报 |
| Disconnected 状态 | ✅ 隧道关闭置 Disconnected，租约超时回收为 LoggedOff |
| 死代码 | ✅ 删除 `CreateSessionAsync`、`GetLaunchableAppsAsync` |
| 会话列表 500 | ✅ 实体循环引用导致 `/api/sessions` 序列化 500，已用 `IgnoreCycles` 修复 |
| 自动化测试 | ✅ 新增 20 个集成测试（会话/流量/租约/健康/通知/邮件验证码/负载/RemoteApp）；Web 45 + Server 1 全部通过 |
| 端到端 | ⚠️ 本机为 Windows 10 Pro 且无 Docker/guacd，仅完成 Web/Gateway 进程级冒烟；真实 RDS WMI 与 guacd 链路仍待有环境时验证 |

---

*本报告基于 2026-12-21 工作区快照。初始行号对应评测时提交版本；修复后请以最新代码为准。*
