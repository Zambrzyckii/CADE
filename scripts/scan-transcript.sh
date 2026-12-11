#!/usr/bin/env bash
# Checks that a transcript file holds none of the secrets from the secrets file and no sk-ant- token.
# Called by hand before a transcript is published. Never prints a secret value.
# Exit codes: 0 clean, 1 a secret was found or the shared values failed, 2 wrong arguments, a missing transcript or an unusable secrets file.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/secrets.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/secrets.sh"

main() {
  require_no_extra_args 1 1 "usage: scripts/scan-transcript.sh <file>" "$@"
  local file=$1
  if [ ! -f "$file" ]; then
    echo "file $file does not exist" >&2
    exit 2
  fi
  load_shared_values

  local secrets_file key value
  secrets_file=$(cade_secrets_file) || exit 1
  if [ ! -f "$secrets_file" ]; then
    echo "secrets file $secrets_file does not exist" >&2
    exit 2
  fi

  for key in $CADE_SECRET_KEYS; do
    # an empty pattern line in grep -f matches every line
    if ! value=$(read_secret "$secrets_file" "$key"); then
      echo "secrets file $secrets_file has no value for $key" >&2
      exit 2
    fi
    # the value goes through a file descriptor so it never appears in /proc/*/cmdline
    if grep -a -F -q -f <(printf '%s\n' "$value") "$file"; then
      echo "secret found: $key"
      exit 1
    fi
  done

  if grep -a -F -q -e 'sk-ant-' "$file"; then
    echo "secret found: sk-ant- pattern"
    exit 1
  fi

  echo "clean $file"
}

main "$@"
