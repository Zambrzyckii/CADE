# shellcheck shell=bash
# Shared shell helpers. Source this file, never execute it.
# Strict mode is chosen by each script, not here. Builders use "set -euo pipefail".
# Checkers use "set -uo pipefail" without -e, because they must run every check after a failure.

repo_root() (
  cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd
)

die() {
  echo "$*" >&2
  exit 1
}

usage() {
  echo "$1" >&2
  exit 2
}

require_no_extra_args() {
  local min=$1 max=$2 usage_line=$3
  shift 3
  if [ "$#" -lt "$min" ] || [ "$#" -gt "$max" ]; then
    usage "$usage_line"
  fi
}

load_shared_values() {
  local key
  # shellcheck source=deploy/cade.env
  . "$(repo_root)/deploy/cade.env"
  for key in CLAUDE_CODE_VERSION NODE_VERSION NODE_SHA256 TMUX_VERSION TMUX_SHA256 SANDBOX_IMAGE_NAME FAKE_CLAUDE_IMAGE \
    ALPINE_IMAGE CURL_IMAGE PROXY_URL PROXY_CONTAINER ROLE_LABEL RUN_NETWORK_ROLE CADE_SECRET_KEYS; do
    [ -n "${!key:-}" ] || die "deploy/cade.env has no value for $key"
  done
}
