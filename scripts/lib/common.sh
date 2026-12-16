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

require_argument_count() {
  local min=$1 max=$2 usage_line=$3
  shift 3
  if [ "$#" -lt "$min" ] || [ "$#" -gt "$max" ]; then
    usage "$usage_line"
  fi
}

# Exports every key of deploy/cade.env, so the file itself is the key list.
# Same rules as ReadSharedValues in tests/Cade.Tests/Shared/SharedValuesTests.cs.
load_shared_values() {
  local line key value number=0
  while IFS= read -r line || [ -n "$line" ]; do
    number=$((number + 1))
    if [ -z "${line//[[:space:]]/}" ]; then
      continue
    fi
    if [[ $line != *=* ]]; then
      die "deploy/cade.env line $number has no ="
    fi
    key=${line%%=*}
    value=${line#*=}
    if [[ $value == \"*\" ]]; then
      value=${value:1:-1}
    fi
    [ -n "$value" ] || die "deploy/cade.env has no value for $key"
    export "$key=$value"
  done <"$(repo_root)/deploy/cade.env"
}
