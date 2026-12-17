# WinGate GitLab CI/CD 配置说明

## 当前状态

- 仓库：`http://192.168.160.123:8929/root/wingate`（私有）
- 分支：`main`
- CI 配置：根目录 `.gitlab-ci.yml`（已通过 GitLab CI Lint，`valid: true`）
- Pipeline：已可触发，但 job 处于 pending —— 因为没有可用的 Docker Runner

## 问题原因

GitLab 服务器上有两个在线 Runner：

| Runner | 类型 | 归属 | tag |
|---|---|---|---|
| oa-docker-runner | group_type | `oa` 组 | `oa`, `docker` |
| oa-shell-runner | group_type | `oa` 组 | `shell`, `verify` |

group runner 只对所属组及其子组的项目开放，`root/wingate` 不在 `oa` 组下，因此无法使用。
GitLab API 也禁止把 group runner 直接分配给其他项目（403 `Runner is a group runner`）。

## 解决方案

### 方案 A：把现有 Runner 改为 shared（最快）

以管理员身份进入 **Center Admin → CI/CD → Runners → oa-docker-runner**，
将其作用域改为 **Instance / Shared**。之后 `root/wingate` 的 pipeline 会自动使用它，
无需在服务器上执行任何命令。

### 方案 B：为 wingate 注册专属 Docker Runner

1. 在 GitLab Web 界面进入 **root/wingate → Settings → CI/CD → Runners**；
2. 点击 **New project runner**，tags 填 `docker`，创建后复制 `glrt-` 开头的 token；
3. 把 `deploy/register-runner.sh` 复制到 GitLab 服务器（192.168.160.123），执行：

```bash
RUNNER_TOKEN='glrt-你复制的token' bash register-runner.sh
```

4. 验证 Runner 上线：

```bash
sudo gitlab-runner list
```

5. 回到 GitLab → **Build → Pipelines → Run pipeline**（ref 选 `main`）。

> ⚠️ 不要把 Runner token 写进仓库、脚本文件或 git config。脚本通过环境变量
> `RUNNER_TOKEN` 接收，只在当前命令的进程环境中存在。

## Pipeline 内容

| Job | 镜像 | 作用 |
|---|---|---|
| `frontend:build` | node:22-alpine | `npm ci && npm run build`，产出 SPA 作为 artifact |
| `backend:build` | mcr.microsoft.com/dotnet/sdk:8.0 | restore / build / test |
| `publish:linux-x64` | mcr.microsoft.com/dotnet/sdk:8.0 | 自包含单文件发布，内嵌 SPA；产出 tar.gz 包（仅 main/tag/manual） |

缓存：`node_modules/` 与 `.nuget/`，key 由 `package-lock.json` + `WinGate.sln` 决定。

## 安全注意

- 仓库已通过 `.gitignore` 排除 `*.db`、`publish/`、`bin/obj`、`_edgeprofile*` 等，
  避免用户数据与构建产物入库；
- `docker-compose*.yml` 中的 SQL Server 密码是本地开发示例值，生产环境请改用环境变量；
- `appsettings.json` 的 JWT Key 仍是默认值 `WinGateSecretKey-MinLen32Chars-ChangeMe!`，
  生产部署前必须通过环境变量或密钥管理替换。
