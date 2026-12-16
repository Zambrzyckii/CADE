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

# "" and "   " yes, "KEY=value" no.
is_blank_line() {
  [ -z "${1//[[:space:]]/}" ]
}

# "KEY=value" and "KEY=" yes, "KEY" no.
has_equals_sign() {
  [[ $1 == *=* ]]
}

# '"value"' and '""' yes, 'value' and '"' no.
is_double_quoted() {
  [[ $1 == \"*\" ]]
}

# Exports every key of deploy/cade.env, so the file itself is the key list.
# Same rules as ReadSharedValues in tests/Cade.Tests/Shared/SharedValuesTests.cs.
load_shared_values() {
  local line key value number=0
  while IFS= read -r line || [ -n "$line" ]; do
    number=$((number + 1))
    if is_blank_line "$line"; then
      continue
    fi
    if ! has_equals_sign "$line"; then
      die "deploy/cade.env line $number has no ="
    fi
    key=${line%%=*}
    value=${line#*=}
    if is_double_quoted "$value"; then
      value=${value:1:-1}
    fi
    [ -n "$value" ] || die "deploy/cade.env has no value for $key"
    export "$key=$value"
  done <"$(repo_root)/deploy/cade.env"
}
