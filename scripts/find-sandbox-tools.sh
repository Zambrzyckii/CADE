#!/usr/bin/env bash
# Prints the name of the published image of the sandbox tools, or nothing when the registry does not have it.
# Called by CI, which passes the name to scripts/build-sandbox-image.sh as SANDBOX_TOOLS_IMAGE.
# Exit codes: 0 looked up, found or not, 1 the shared values failed, 2 wrong arguments.
set -euo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"
# shellcheck source=scripts/lib/sandbox-tools.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/sandbox-tools.sh"

main() {
  require_argument_count 0 0 "usage: scripts/find-sandbox-tools.sh" "$@"
  load_shared_values
  local image
  if ! image=$(sandbox_tools_image); then
    warn "the sandbox tools have no name, so the build makes them itself"
  elif docker buildx imagetools inspect "$image" >/dev/null 2>&1; then
    echo "$image"
  else
    warn "$image is not published, so the build makes the tools itself"
  fi
}

main "$@"
