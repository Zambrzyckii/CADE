# shellcheck shell=bash
# Shared shell helpers. Source this file, never execute it.
# Strict mode is chosen by each script, not here. Builders use "set -euo pipefail".
# Checkers use "set -uo pipefail" without -e, because they must run every check after a failure.

repo_root() (
  cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd
)

die() {
  echo "${0##*/}: $*" >&2
  exit 1
}

usage() {
  echo "${0##*/}: $1" >&2
  exit 2
}

warn() {
  echo "${0##*/}: $*" >&2
}

require_argument_count() {
  local min=$1 max=$2 usage_line=$3
  shift 3
  if [ "$#" -lt "$min" ] || [ "$#" -gt "$max" ]; then
    usage "$usage_line"
  fi
}

# "20" yes, "" and "20G" no.
is_natural_number() {
  case $1 in
    '' | *[!0-9]*) return 1 ;;
  esac
}

# wait_until <seconds> <step-seconds> <command...>
# Runs the command at once and then every step until it succeeds. Returns 1 when it still fails
# after the deadline.
wait_until() {
  local seconds=$1 step=$2
  shift 2
  local deadline=$((SECONDS + seconds))
  until "$@"; do
    [ "$SECONDS" -lt "$deadline" ] || return 1
    sleep "$step"
  done
}
