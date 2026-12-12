#!/usr/bin/env bash
# Checks that this PC can run CADE stage 0, one line per check.
# Called by hand before the first run. Never prints a secret value.
# Exit codes: 0 every check passed, 1 a check or the shared values failed, 2 wrong arguments.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/checks.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/checks.sh"
# shellcheck source=scripts/lib/secrets.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/secrets.sh"

# df needs a path that exists
existing_ancestor() {
  local path=$1
  while [ ! -e "$path" ] && [ "$path" != "/" ]; do
    path=$(dirname "$path")
  done
  printf '%s' "$path"
}

check_dotnet_sdk() {
  local sdks line found=0
  sdks=$(dotnet --list-sdks 2>/dev/null)
  while IFS= read -r line; do
    # an SDK with major version 10
    case $line in
      10.*) found=1 ;;
    esac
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
  local min_free_bytes=20000000000
  local probe free_bytes enough=0
  probe=$(existing_ancestor "$(cade_data_root)")
  free_bytes=$(df --output=avail -B1 "$probe" 2>/dev/null | tail -n 1 | tr -d ' ')
  case $free_bytes in
    '' | *[!0-9]*) ;;
    *) [ "$free_bytes" -ge "$min_free_bytes" ] && enough=1 ;;
  esac
  if [ "$enough" -eq 1 ]; then
    check_pass "disk"
  else
    check_fail "disk" "less than $((min_free_bytes / 1000000000)) GB free on the filesystem of $probe"
  fi
}

check_secrets_file() {
  local secrets_file=$1
  if [ ! -f "$secrets_file" ]; then
    check_fail "secrets file" "$secrets_file does not exist"
  elif is_private_file "$secrets_file"; then
    check_pass "secrets file"
  else
    check_fail "secrets file" "$secrets_file has mode $(stat -L -c %a "$secrets_file" 2>/dev/null), group and other must have no permission bit"
  fi
}

check_secrets_keys() {
  local secrets_file=$1
  local key repeated first repeat repeated_key missing=""
  local -a registered
  if [ ! -f "$secrets_file" ]; then
    check_fail "secrets keys" "$secrets_file does not exist"
    return
  fi
  read -r -a registered <<<"$CADE_SECRET_KEYS"
  if repeated=$(repeated_secret_key "$secrets_file" "${registered[@]}"); then
    read -r first repeat repeated_key <<<"$repeated"
    if [ -n "$repeated_key" ]; then
      check_fail "secrets keys" "$repeated_key is set more than once"
    else
      check_fail "secrets keys" "lines $first and $repeat set the same key"
    fi
    return
  fi
  for key in $CADE_SECRET_KEYS; do
    read_secret "$secrets_file" "$key" >/dev/null || missing="${missing:+$missing, }$key"
  done
  if [ -z "$missing" ]; then
    check_pass "secrets keys"
  else
    check_fail "secrets keys" "missing or empty key $missing"
  fi
}

check_postgres_env_file() {
  local postgres_env_file=$1
  if [ ! -f "$postgres_env_file" ]; then
    check_fail "postgres env file" "$postgres_env_file does not exist"
  elif is_private_file "$postgres_env_file"; then
    check_pass "postgres env file"
  else
    check_fail "postgres env file" "$postgres_env_file has mode $(stat -L -c %a "$postgres_env_file" 2>/dev/null), group and other must have no permission bit"
  fi
}

check_postgres_env_key() {
  local postgres_env_file=$1
  local repeated first repeat repeated_key
  if [ ! -f "$postgres_env_file" ]; then
    check_fail "postgres env key" "$postgres_env_file does not exist"
    return
  fi
  if repeated=$(repeated_secret_key "$postgres_env_file" POSTGRES_PASSWORD); then
    read -r first repeat repeated_key <<<"$repeated"
    if [ -n "$repeated_key" ]; then
      check_fail "postgres env key" "$repeated_key is set more than once"
    else
      check_fail "postgres env key" "lines $first and $repeat set the same key"
    fi
    return
  fi
  if read_secret "$postgres_env_file" POSTGRES_PASSWORD >/dev/null; then
    check_pass "postgres env key"
  else
    check_fail "postgres env key" "missing or empty key POSTGRES_PASSWORD"
  fi
}

main() {
  require_no_extra_args 0 0 "usage: scripts/preflight.sh" "$@"
  load_shared_values
  local secrets_file postgres_env_file
  secrets_file=$(cade_secrets_file) || exit 1
  postgres_env_file=$(cade_postgres_env_file) || exit 1

  if docker info >/dev/null 2>&1; then
    check_pass "docker"
  else
    check_fail "docker" "docker info failed, is the daemon running?"
  fi

  if docker compose version >/dev/null 2>&1; then
    check_pass "docker compose"
  else
    check_fail "docker compose" "the compose plugin is missing"
  fi

  check_dotnet_sdk
  check_git_identity

  if gh auth status >/dev/null 2>&1; then
    check_pass "gh auth"
  else
    check_fail "gh auth" "gh is not logged in"
  fi

  check_disk
  check_secrets_file "$secrets_file"
  check_secrets_keys "$secrets_file"
  check_postgres_env_file "$postgres_env_file"
  check_postgres_env_key "$postgres_env_file"
  finish_checks
}

main "$@"
