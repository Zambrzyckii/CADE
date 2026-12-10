#!/usr/bin/env bash
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)

docker pull alpine:3.25.0
docker pull curlimages/curl:8.24.0

if ! docker image inspect apss/sandbox:2.1.340 >/dev/null 2>&1; then
  echo "run scripts/build-sandbox-image.sh first" >&2
  exit 1
fi

docker build --pull=false -t apss/fake-claude:test "$root/tests/Apss.Tests/FakeClaude"
