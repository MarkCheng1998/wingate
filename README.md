# WinGate — 远程桌面 & 应用发布系统

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

WinGate 是一个 Windows 原生的远程桌面和应用发布解决方案，对标 TSplus / Citrix Virtual Apps。

## 界面预览

| 仪表盘 | 服务器管理 |
|--------|------------|
| ![仪表盘](docs/ui-preview/dashboard.png) | ![服务器管理](docs/ui-preview/servers.png) |

| 登录页 | 应用管理 |
|--------|----------|
| ![登录页](docs/ui-preview/login.png) | ![应用管理](docs/ui-preview/apps.png) |

## 功能

- [x] 用户认证 (JWT)
- [x] RDS 会话管理 (WMI)
- [x] HTML5 Web 客户端
- [x] 管理仪表盘 (实时会话列表 / 历史会话)
- [x] RESTful API + Swagger 文档
- [x] 应用发布 (RemoteApp)
- [x] 负载均衡 & Farm 管理
- [x] 双因子认证 (TOTP / Email 验证码)
- [x] 打印重定向（打印任务下载为 PDF）
- [x] 安全防护（登录锁定、IP 黑名单、审计日志）
- [x] 通知中心 & 系统健康

## 架构

```
浏览器 ─→ React SPA ─→ ASP.NET Core API ─→ WMI ─→ Windows RDS
  │                       │
  └── Guac WS ────→ 后端代理 ────→ RDP 3389
```

## 技术栈

| 层 | 技术 |
|----|------|
| 后端 | C# 12 / .NET 8 / ASP.NET Core / EF Core |
| 前端 | React 19 / TypeScript / Vite |
| 协议 | RDP + Apache Guacamole (HTML5) |
| 数据库 | SQLite（默认）/ SQL Server（可选） |
| 管理 | WMI (Windows Management Instrumentation) |

## 快速开始

### 前置条件

- Windows Server 2016+ (需安装 Remote Desktop Services 角色)
- .NET 8 SDK
- Node.js 18+
- 数据库：默认使用 SQLite（`src/WinGate.Web/wingate.db`），可选 SQL Server (本地或 Docker)

### 开发环境

```bash
# 1. (可选) 启动 SQL Server (Docker)；不配置连接串时默认使用 SQLite
docker-compose -f deploy/docker-compose.yml up -d sqlserver

# 2. 启动后端 API
cd src/WinGate.Web
dotnet run
# → http://localhost:5000
# → Swagger: http://localhost:5000/swagger

# 3. 启动前端 (新终端)
cd src/WinGate.Web/ClientApp
npm install
npm run dev
# → http://localhost:5173
```

### API 测试

```bash
# 注册（默认关闭；需显式配置 Register:Enabled=true，否则返回 404）
# 账户也可由管理员在「用户管理」页面创建
curl -X POST http://localhost:5000/api/auth/register \
  -H "Content-Type: application/json" \
  -d '{"username":"admin","email":"admin@wingate.local","password":"Admin123!"}'

# 登录
curl -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"admin","password":"Admin123!"}'

# 查询会话 (需要 Bearer Token)
curl http://localhost:5000/api/sessions \
  -H "Authorization: Bearer <token>"
```

### 生产部署

在 Windows Server 上运行:

```powershell
.\deploy\setup.ps1
Start-Service WinGate
```

前端由 `WinGate.Web.csproj` 的 publish target 自动构建并一并发布：
`dotnet publish src/WinGate.Web -c Release -o <输出目录>` 会在输出目录生成
`ClientApp/dist/index.html`，生产环境由 Web 进程直接提供。若流水线已单独
执行过 `npm ci && npm run build`，可加 `-p:SkipFrontendBuild=true` 跳过重复
构建（dist 仍会被复制到发布目录）。

### Docker Compose 部署

```bash
# 1. 准备服务间认证密钥
cp .env.example .env
# 编辑 .env，将 WINGATE_INTERNAL_KEY 改为随机长字符串

# 2. 构建并启动 Web / Gateway / guacd / SQL Server
docker compose up -d --build
# → Web:     http://localhost:8080
# → Gateway: http://localhost:5001
```

### 多用户并发登录主机

WinGate 的应用层（Web → Gateway → guacd）每个连接都是独立的 RDP 会话；多用户同时登录同一个
Windows 主机的真正限制在于主机的 TermService：

- **Windows Server**：安装 Remote Desktop Services 角色并配置 RDS 授权；同一账号多会话需 `fSingleSessionPerUser=0`。
- **Windows 10/11 客户端**：系统默认只允许一个远程会话，需要通过
  [RDP Wrapper](https://github.com/stascorp/rdpwrap)（Apache-2.0，第三方）解除限制。

仓库提供了可选的检测/配置脚本（详见 [docs/multisession.md](docs/multisession.md)）：

```powershell
# 只检测本机多会话能力
.\deploy\enable-multisession.ps1 -CheckOnly

# Windows 客户端：安装 RDP Wrapper 并应用匹配的 rdpwrap.ini
.\deploy\enable-multisession.ps1 -DownloadRdpWrap -RdpWrapIniPath .\rdpwrap.ini

# Windows Server：安装 RDS 角色并允许同账号多会话
.\deploy\enable-multisession.ps1 -Mode Server -InstallRdsRole
```

管理员也可在「系统健康」页查看当前主机的多会话能力检测结果。

## 项目结构

```
wingate/
├── src/
│   ├── WinGate.Web/         # ASP.NET Core Web API + React
│   │   ├── Controllers/     # AuthController, SessionsController, GuacController
│   │   ├── Services/        # AuthService, SessionService
│   │   ├── Data/            # AppDbContext
│   │   ├── DTOs/            # Request/Response DTOs
│   │   └── ClientApp/       # React 前端 (Vite)
│   ├── WinGate.Server/      # RDS WMI 管理层
│   │   └── RdsManager.cs    # WMI 会话查询/断开/注销
│   ├── WinGate.Shared/      # 共享模型
│   │   └── Models/          # User, RdsSession, PublishedApp, RdsServer
│   └── WinGate.Gateway/     # WebSocket ↔ guacd 安全网关
├── tests/
├── deploy/
│   ├── setup.ps1            # Windows 部署脚本
│   └── docker-compose.yml   # Docker 开发环境
└── README.md
```

### 运行测试

```bash
dotnet test WinGate.sln -c Release
```

## 当前限制 / 后续计划

| 项目 | 说明 |
|------|------|
| 多实例横向扩展 | Gateway 连接计数、RemoteApp 启动凭据缓存仍在进程内存，多副本部署需改为分布式缓存 |
| 端到端验证 | 需在真实 Windows Server RDS + guacd 环境验证远程桌面/应用链路 |
| 内联样式重构 | 部分前端页面仍有较多内联样式，后续逐步收敛到 CSS 类 |

## 商用提醒

本项目以 MIT 协议开源，允许个人及商业使用、修改和再分发，但**按“现状”（AS IS）提供，不附带任何明示或默示担保**。在投入生产或商业环境前，请务必：

- **替换所有默认密钥与凭据**：`appsettings.json` / `docker-compose.yml` 中的 `Jwt:Key`、`InternalApiKey`、数据库密码、SMTP 凭据等均为开发示例，不得用于生产。
- **完成安全加固**：启用 HTTPS、收敛 CORS、限制管理接口与监控端点的访问、审查后端授权边界；当前版本仍存在 `docs/` 评审文档中列出的未闭环项与已知安全风险。
- **自行确认第三方授权**：第三方组件（Guacamole、.NET、React 等）遵循各自许可证，完整清单见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)；Windows RDS、SQL Server 等商业组件的授权需自行向相应厂商确认。
- 因使用本项目产生的任何直接或间接损失，作者不承担责任。

## 开源协议

本项目采用 **MIT License** 开源，详见 [LICENSE](LICENSE)。

这意味着你可以自由地使用、复制、修改、合并、发布、分发、再许可和/或销售本软件的副本，唯一的要求是在所有副本或重要部分中保留版权声明和许可声明；本软件按“现状”提供，不附带任何明示或默示担保。

主要第三方组件的许可证概览（完整清单见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)）：

| 组件 | 许可证 |
|------|--------|
| .NET 8 / ASP.NET Core / EF Core（Microsoft） | MIT |
| React / React Router / TanStack Query / Vite / axios 等前端库 | MIT |
| Apache Guacamole（guacd、guacamole-common-js） | Apache-2.0 |
| TypeScript、xUnit | Apache-2.0 |
| Microsoft SQL Server、Windows RDS | 商业许可，需自行获取授权 |
