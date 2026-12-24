# WinGate — 远程桌面 & 应用发布系统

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

## License

MIT
