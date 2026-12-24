# 第三方组件与许可证说明

WinGate 主项目采用 MIT 许可证（见 [LICENSE](LICENSE)）。本项目在开发、构建和运行时使用了下列第三方组件与外部服务，它们遵循各自的许可证，特此列明。

> 说明：以下为直接依赖及主要运行组件的清单；完整的传递依赖（transitive dependencies）请以各包管理器的锁定文件与实际分发包内附带的许可证为准。

## 后端（.NET / NuGet）

| 组件 | 版本 | 许可证 |
|------|------|--------|
| .NET 8 / ASP.NET Core | 8.0 | MIT |
| Microsoft.AspNetCore.Authentication.JwtBearer | 8.0.34 | MIT |
| Microsoft.AspNetCore.OpenApi | 8.0.27 | MIT |
| Microsoft.EntityFrameworkCore.Sqlite | 8.0.34 | MIT |
| Microsoft.EntityFrameworkCore.SqlServer | 8.0.34 | MIT |
| Swashbuckle.AspNetCore | 6.9.0 | MIT |
| BCrypt.Net-Next | 4.2.0 | MIT |
| Microsoft.Extensions.Hosting.WindowsServices | 10.0.8 | MIT |
| System.Management | 10.0.8 | MIT |

## 前端（npm）

| 组件 | 版本 | 许可证 |
|------|------|--------|
| React / React DOM | 19.x | MIT |
| React Router DOM | 7.x | MIT |
| TanStack React Query | 5.x | MIT |
| axios | 1.x | MIT |
| qrcode | 1.5.x | MIT |
| guacamole-common-js | 1.5.x | Apache-2.0 |
| Vite | 8.x | MIT |
| TypeScript | 6.x | Apache-2.0 |
| ESLint 及相关插件 | 10.x / 8.x | MIT |

## 测试

| 组件 | 版本 | 许可证 |
|------|------|--------|
| xUnit | 2.5.3 | Apache-2.0 |
| Microsoft.NET.Test.Sdk | 17.8.0 | MIT |
| coverlet.collector | 6.0.0 | MIT |
| Microsoft.AspNetCore.Mvc.Testing | 8.0.34 | MIT |

## 外部服务 / 运行时依赖

下列组件不随本仓库源码分发，但部署与运行时需要，其许可不由本项目授予：

| 组件 | 许可证 / 授权方式 | 备注 |
|------|------------------|------|
| Apache Guacamole `guacd`（Docker 镜像 `guacamole/guacd`） | Apache-2.0 | 独立进程，通过 Guacamole 协议与网关通信 |
| RDP Wrapper Library（可选，不随仓库分发） | Apache-2.0 | Windows 客户端多用户并发 RDP 会话所需，由 `deploy/enable-multisession.ps1` 按需安装/配置 |
| Microsoft SQL Server | 商业许可 | 开发可使用 Express / Developer 版，生产需自行获取授权 |
| Windows Server / Remote Desktop Services (RDS) | 商业许可 | 由 Windows Server 许可证涵盖，需自行确认合规 |

## 商标声明

Windows、Windows Server、Remote Desktop Services、SQL Server 是 Microsoft Corporation 的商标或注册商标。Apache Guacamole、Apache、Apache Guacamole 徽标是 Apache Software Foundation 的商标。README 中提到的其他产品或公司名称可能是其各自所有者的商标。本项目与上述公司或组织无隶属或背书关系。
