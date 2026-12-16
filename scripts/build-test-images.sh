#!/usr/bin/env bash
# Pulls the test base images and builds cade/fake-claude:test from the local sandbox image.
# Called by hand and by CI after scripts/build-sandbox-image.sh.
# Exit codes: 0 built, 1 the sandbox image is missing or a Docker command failed, 2 wrong arguments.
set -euo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"

main() {
  require_argument_count 0 0 "usage: scripts/build-test-images.sh" "$@"
  load_shared_values
  local root sandbox_image
  root=$(repo_root)
  sandbox_image="$SANDBOX_IMAGE_NAME:$CLAUDE_CODE_VERSION"

  if ! docker image inspect "$sandbox_image" >/dev/null 2>&1; then
    die "run scripts/build-sandbox-image.sh first"
  fi

  docker pull "$ALPINE_IMAGE"
  docker pull "$CURL_IMAGE"

  docker build --pull=false --build-arg SANDBOX_IMAGE="$sandbox_image" \
    -t "$FAKE_CLAUDE_IMAGE" "$root/tests/Cade.Tests/FakeClaude"
}

main "$@"
