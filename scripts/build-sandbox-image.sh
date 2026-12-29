#!/usr/bin/env bash
# Builds the sandbox image cade/sandbox:<CLAUDE_CODE_VERSION> from harness/image/Dockerfile.
# Called by hand and by CI before scripts/build-test-images.sh and scripts/verify-sandbox-image.sh.
# SANDBOX_TOOLS_IMAGE may name a published image of the stage tools, which then replaces that stage. Only CI sets it.
# Exit codes: 0 built, 1 build or shared values failed, 2 wrong arguments.
set -euo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"

main() {
  require_argument_count 0 0 "usage: scripts/build-sandbox-image.sh" "$@"
  load_shared_values
  local root tools=()
  root=$(repo_root)
  if [ -n "${SANDBOX_TOOLS_IMAGE:-}" ]; then
    tools=(--build-context "tools=docker-image://$SANDBOX_TOOLS_IMAGE")
  fi

  docker build -f "$root/harness/image/Dockerfile" -t "$SANDBOX_IMAGE_NAME:$CLAUDE_CODE_VERSION" "${tools[@]}" \
    --build-arg AGENT_UID="$(id -u)" --build-arg AGENT_GID="$(id -g)" \
    --build-arg CLAUDE_CODE_VERSION="$CLAUDE_CODE_VERSION" \
    --build-arg NODE_VERSION="$NODE_VERSION" --build-arg NODE_SHA256="$NODE_SHA256" \
    --build-arg TMUX_VERSION="$TMUX_VERSION" --build-arg TMUX_SHA256="$TMUX_SHA256" \
    "$root/harness"
}

main "$@"
