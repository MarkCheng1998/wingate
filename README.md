# WinGate — 远程桌面 & 应用发布系统

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

WinGate 是一个 Windows 原生的远程桌面和应用发布解决方案，对标 TSplus / Citrix Virtual Apps。

## 功能

- [x] 用户认证 (JWT)
- [x] RDS 会话管理 (WMI)
- [x] HTML5 Web 客户端
- [x] 管理仪表盘 (实时会话列表)
- [x] RESTful API + Swagger 文档
- [ ] 应用发布 (RemoteApp) — Phase 2
- [ ] 负载均衡 & Farm 管理 — Phase 2
- [ ] 双因子认证 — Phase 2
- [ ] 打印重定向 — Phase 2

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
| 前端 | React 18 / TypeScript / Vite |
| 协议 | RDP + Apache Guacamole (HTML5) |
| 数据库 | SQL Server |
| 管理 | WMI (Windows Management Instrumentation) |

## 快速开始

### 前置条件

- Windows Server 2016+ (需安装 Remote Desktop Services 角色)
- .NET 8 SDK
- Node.js 18+
- SQL Server (本地或 Docker)

### 开发环境

```bash
# 1. 启动 SQL Server (Docker)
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
│   └── WinGate.Gateway/     # 安全网关 (Phase 2)
├── tests/
├── deploy/
│   ├── setup.ps1            # Windows 部署脚本
│   └── docker-compose.yml   # Docker 开发环境
└── README.md
```

## Phase 2 规划

| 功能 | 说明 |
|------|------|
| 应用发布 | RemoteApp — 发布单个 .exe |
| 负载均衡 | 多服务器 Farm + 会话分发 |
| WebSocket 隧道 | RDP-over-WebSocket |
| 2FA | TOTP / Email 验证码 |
| 打印重定向 | Universal Printer |
| 安全防护 | 暴力破解检测、IP 黑名单 |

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
