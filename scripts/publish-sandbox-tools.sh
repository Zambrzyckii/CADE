#!/usr/bin/env bash
# Builds the stage tools of harness/image/Dockerfile and pushes it as a public image, for the next runs of CI.
# Called by CI after the tests passed without a published image. It needs a signed-in Docker client for ghcr.io.
# Exit codes: 0 pushed, 1 the shared values, the build or the push failed, 2 wrong arguments.
set -euo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"
# shellcheck source=scripts/lib/sandbox-tools.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/sandbox-tools.sh"

main() {
  require_argument_count 0 0 "usage: scripts/publish-sandbox-tools.sh" "$@"
  load_shared_values
  local root image
  root=$(repo_root)
  image=$(sandbox_tools_image)

  docker build -f "$root/harness/image/Dockerfile" --target tools -t "$image" \
    --build-arg NODE_VERSION="$NODE_VERSION" --build-arg NODE_SHA256="$NODE_SHA256" \
    --build-arg TMUX_VERSION="$TMUX_VERSION" --build-arg TMUX_SHA256="$TMUX_SHA256" \
    "$root/harness"
  docker push "$image"
}

main "$@"
