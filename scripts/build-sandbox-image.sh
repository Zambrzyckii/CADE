#!/usr/bin/env bash
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)

docker build -f "$root/harness/image/Dockerfile" -t apss/sandbox:2.1.340 \
  --build-arg AGENT_UID="$(id -u)" --build-arg AGENT_GID="$(id -g)" "$root/harness"
