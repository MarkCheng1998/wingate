#!/usr/bin/env bash
# 在 GitLab 服务器（192.168.160.123）上执行，为 root/wingate 注册 Docker Runner。
#
# 用法（token 从 GitLab Web 界面获取，绝不写入仓库）：
#   RUNNER_TOKEN='glrt-xxxxx' bash deploy/register-runner.sh
#
# 获取 token：GitLab → root/wingate → Settings → CI/CD → Runners →
#   New project runner → 填 tags: docker → 创建后复制 glrt- 开头的 token。
#
# 前提：服务器上已安装 gitlab-runner 与 docker。

set -euo pipefail

GITLAB_URL="http://192.168.160.123:8929"

if [[ -z "${RUNNER_TOKEN:-}" ]]; then
  echo "ERROR: 请先设置环境变量 RUNNER_TOKEN（见文件顶部说明）" >&2
  exit 1
fi

sudo gitlab-runner register \
  --non-interactive \
  --url "$GITLAB_URL" \
  --token "$RUNNER_TOKEN" \
  --executor "docker" \
  --docker-image "alpine:latest" \
  --docker-privileged \
  --description "wingate-docker-runner" \
  --tag-list "docker" \
  --run-untagged="true" \
  --locked="false"

echo "=== verify ==="
sudo gitlab-runner status
sudo gitlab-runner list
