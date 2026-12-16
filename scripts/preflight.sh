#!/usr/bin/env bash
# Checks that this PC can run CADE stage 0, one line per check.
# Called by hand before the first run. Never prints a secret value.
# Exit codes: 0 every check passed, 1 a check or the shared values failed, 2 wrong arguments.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"
# shellcheck source=scripts/lib/checks.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/checks.sh"
# shellcheck source=scripts/lib/secrets.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/secrets.sh"

readonly MIN_FREE_BYTES=20000000000

# df needs a path that exists
existing_ancestor() {
  local path=$1
  while [ ! -e "$path" ] && [ "$path" != "/" ]; do
    path=$(dirname "$path")
  done
  printf '%s' "$path"
}

# "10.0.101 [/usr/lib/dotnet/sdk]" yes, "8.0.100 [/usr/lib/dotnet/sdk]" no.
is_dotnet_10_sdk_line() {
  [[ $1 == 10.* ]]
}

check_dotnet_sdk() {
  local sdks line found=0
  sdks=$(dotnet --list-sdks 2>/dev/null)
  while IFS= read -r line; do
    is_dotnet_10_sdk_line "$line" && found=1
  done <<< "$sdks"
  if [ "$found" -eq 1 ]; then
    check_pass "dotnet 10 sdk"
  else
    check_fail "dotnet 10 sdk" "no SDK with major version 10 is installed"
  fi
}

check_git_identity() {
  local name email
  name=$(git config --global user.name 2>/dev/null)
  email=$(git config --global user.email 2>/dev/null)
  if [ -n "$name" ] && [ -n "$email" ]; then
    check_pass "git identity"
  else
    check_fail "git identity" "global user.name or user.email is empty"
  fi
}

check_disk() {
  local probe free_bytes enough=0
  probe=$(existing_ancestor "$(cade_data_root)")
  free_bytes=$(df --output=avail -B1 "$probe" 2>/dev/null | tail -n 1 | tr -d ' ')
  if is_natural_number "$free_bytes" && [ "$free_bytes" -ge "$MIN_FREE_BYTES" ]; then
    enough=1
  fi
  if [ "$enough" -eq 1 ]; then
    check_pass "disk"
  else
    check_fail "disk" "less than $((MIN_FREE_BYTES / 1000000000)) GB free on the filesystem of $probe"
  fi
}

check_private_file() {
  local label=$1 file=$2
  if [ ! -f "$file" ]; then
    check_fail "$label" "$file does not exist"
  elif is_private_file "$file"; then
    check_pass "$label"
  else
    check_fail "$label" "$file has mode $(stat -L -c %a "$file" 2>/dev/null), group and other must have no permission bit"
  fi
}

# report_repeated_key <label> <file> <key>...
# Returns 0 when no key of the file is set on more than one line, and 1 after it printed that failure.
report_repeated_key() {
  local label=$1 file=$2
  shift 2
  local repeated first repeat repeated_key
  repeated=$(repeated_secret_key "$file" "$@") || return 0
  read -r first repeat repeated_key <<<"$repeated"
  if [ -n "$repeated_key" ]; then
    check_fail "$label" "$repeated_key is set more than once"
  else
    check_fail "$label" "lines $first and $repeat set the same key"
  fi
  return 1
}

check_secrets_keys() {
  local secrets_file=$1
  local key missing=""
  local -a registered
  if [ ! -f "$secrets_file" ]; then
    check_fail "secrets keys" "$secrets_file does not exist"
    return
  fi
  read -r -a registered <<<"$CADE_SECRET_KEYS"
  report_repeated_key "secrets keys" "$secrets_file" "${registered[@]}" || return
  for key in $CADE_SECRET_KEYS; do
    read_secret "$secrets_file" "$key" >/dev/null || missing="${missing:+$missing, }$key"
  done
  if [ -z "$missing" ]; then
    check_pass "secrets keys"
  else
    check_fail "secrets keys" "missing or empty key $missing"
  fi
}

check_postgres_env_key() {
  local postgres_env_file=$1
  if [ ! -f "$postgres_env_file" ]; then
    check_fail "postgres env key" "$postgres_env_file does not exist"
    return
  fi
  report_repeated_key "postgres env key" "$postgres_env_file" POSTGRES_PASSWORD || return
  if read_secret "$postgres_env_file" POSTGRES_PASSWORD >/dev/null; then
    check_pass "postgres env key"
  else
    check_fail "postgres env key" "missing or empty key POSTGRES_PASSWORD"
  fi
}

main() {
  require_argument_count 0 0 "usage: scripts/preflight.sh" "$@"
  load_shared_values
  local secrets_file postgres_env_file
  secrets_file=$(cade_secrets_file) || exit 1
  postgres_env_file=$(cade_postgres_env_file) || exit 1

  check_command_succeeds "docker" "docker info failed, is the daemon running?" docker info
  check_command_succeeds "docker compose" "the compose plugin is missing" docker compose version
  check_dotnet_sdk
  check_git_identity
  check_command_succeeds "gh auth" "gh is not logged in" gh auth status
  check_disk
  check_private_file "secrets file" "$secrets_file"
  check_secrets_keys "$secrets_file"
  check_private_file "postgres env file" "$postgres_env_file"
  check_postgres_env_key "$postgres_env_file"
  finish_checks
}

main "$@"
