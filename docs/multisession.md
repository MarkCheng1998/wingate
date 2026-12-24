# 多用户并发登录主机（底层逻辑与配置）

## WinGate 的调用链

```
浏览器(每个用户/每个连接)
  → React SPA + guacamole-common-js
  → Web API 签发一次性网关票据（/api/guac/connect 或 /connect-app）
  → Gateway WebSocket 隧道（每个连接一个 GuacTunnel）
  → guacd（每个连接一个独立 RDP 会话）
  → Windows 主机 TermService / termsrv.dll（真正的并发限制所在）
```

WinGate 自身是**并发**的：每个浏览器连接都会建立独立的 `TcpClient → guacd → RDP` 链路，
Gateway 只按 `userId` 做**单用户并发配额**（`User.MaxSessions`，默认 1，可在用户管理中调整到 20），
不会在应用层做全局单会话锁。每个新票据都会从数据库读取最新的 `MaxSessions`，管理员修改后无需用户重新登录。

所以「多个用户能不能同时登录服务端主机」的决定因素在 Windows 主机本身：

## 1. Windows Server（推荐生产使用）

- 安装 **Remote Desktop Services (RDS)** 角色（`RDS-RD-Server`）后，Windows 原生支持多用户多会话。
- 同一 Windows 账号需要同时建立多个会话时，将
  `HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server\fSingleSessionPerUser` 设为 `0`
  （组策略：计算机配置 → 管理模板 → Windows 组件 → 远程桌面服务 → 远程桌面会话主机 → 连接 →
  “将远程桌面服务用户限制为单个远程桌面服务会话”设为“已禁用”）。
- 生产环境需要配置 RDS 授权 / CAL，否则超过宽限期会拒绝连接。
- 无需 RDP Wrapper。

在 WinGate 界面中，管理员可以给每个 WinGate 账号设置独立的 `MaxSessions`（1–20）。
如果业务是「多个 WinGate 用户共用同一个 Windows 账号」，除了上述 `fSingleSessionPerUser=0`，
还要确认 RDS 会话集合允许每用户多会话。

## 2. Windows 10/11 客户端系统

Windows 客户端版本的 `termsrv.dll` 只允许一个远程交互会话（加上本地控制台）。要让多个用户同时 RDP 登录，
需要使用 [RDP Wrapper Library](https://github.com/stascorp/rdpwrap)（Apache-2.0，本仓库不分发其二进制）：

- **原理**：RDP Wrapper 不修改磁盘上的 `termsrv.dll`，而是作为 Service Control Manager 与
  Terminal Services 之间的加载层，通过 `rdpwrap.dll` + `rdpwrap.ini` 中的
  版本匹配补丁/钩子（`SingleUserPatch`、`DefPolicyPatch`、`SLInitHook` 等）解除 SL 策略与单会话限制。
  典型支持最多 15 个并发会话（实际取决于硬件与系统版本）。
- **版本敏感**：`rdpwrap.ini` 必须包含当前 `termsrv.dll` 的版本号/补丁偏移；Windows 更新后经常需要更新 INI。
- **可能被安全软件拦截**，且绕过客户端系统的授权限制存在合规/EULA 风险；**生产商用建议使用 Windows Server + RDS CAL**。

### 使用部署脚本

```powershell
# 只检测，不做修改（推荐先执行）
.\deploy\enable-multisession.ps1 -CheckOnly

# Windows 客户端：使用已下载的官方 RDPWrap 压缩包 + 适配当前系统的 rdpwrap.ini
.\deploy\enable-multisession.ps1 -RdpWrapZipPath .\RDPWrap-v1.6.2.zip -RdpWrapIniPath .\rdpwrap.ini

# 或者允许脚本下载官方压缩包（仍需自行准备匹配新版 Windows 的 rdpwrap.ini）
.\deploy\enable-multisession.ps1 -DownloadRdpWrap -RdpWrapIniPath .\rdpwrap.ini

# Windows Server：设置 fSingleSessionPerUser=0，并自动安装 RDS-RD-Server 角色
.\deploy\enable-multisession.ps1 -Mode Server -InstallRdsRole
```

脚本会同时：
- 开启本机 RDP（`fDenyTSConnections=0`）；
- 设置 `fSingleSessionPerUser=0`；
- 客户端走 RDP Wrapper 安装/INI 更新，Server 走 RDS 角色检查/安装；
- 在 WinGate 的「系统健康」页，管理员还能看到主机多会话能力检测结果
  （是否是 Server、是否检测到 RDP Wrapper、建议动作）。

ISO 镜像通常还需要在 Windows 防火墙放行远程桌面（TCP 3389），以及按需配置 RDS 授权。

## 3. 验证并发会话

在主机上执行：

```powershell
qwinsta
# 或
query user
```

应能看到多个不同用户（或同一用户多个会话）同时处于 Active 状态；从 WinGate 分别用不同账号连接远程桌面/应用时，
`/api/sessions` 与仪表盘也应同时显示多条活跃会话记录。

## 常见问题

- **WinGate 显示 429 Session limit reached**：这是 WinGate 的**单用户**并发上限，不是主机限制；管理员到用户管理调整该用户的 `MaxSessions`，新连接会立即使用新值。
- **第二个用户 RDP 登录时把第一个用户踢下线**：主机是 Windows 客户端单会话或 RDS `fSingleSessionPerUser=1`，按上面配置处理。
- **RDP Wrapper 安装后 RDPConf 显示 not supported / not listening**：当前 `termsrv.dll` 版本不在 `rdpwrap.ini` 中，需要下载支持该 Build 的 INI 并重启 `RDPWrapper` 服务；同时确认 3389 端口和防火墙。
