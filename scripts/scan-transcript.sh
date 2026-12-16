#!/usr/bin/env bash
# Checks that a transcript file holds none of the secrets from the secrets file and no sk-ant- token.
# Called by hand before a transcript is published. Never prints a secret value.
# Exit codes: 0 clean, 1 a secret was found or the shared values failed, 2 wrong arguments, a missing or unreadable transcript or an unusable secrets file.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/secrets.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/secrets.sh"

# transcript_matches <file> <grep options>
# Returns 0 when grep finds the pattern and 1 when it does not. Exits 2 when grep cannot read the transcript, so a transcript that was not scanned is never reported clean.
transcript_matches() {
  local file=$1
  shift
  grep -a -F -q "$@" "$file"
  case $? in
    0) return 0 ;;
    1) return 1 ;;
    *)
      echo "cannot read $file" >&2
      exit 2
      ;;
  esac
}

main() {
  require_argument_count 1 1 "usage: scripts/scan-transcript.sh <file>" "$@"
  local file=$1
  if [ ! -f "$file" ]; then
    echo "file $file does not exist" >&2
    exit 2
  fi
  load_shared_values

  local secrets_file key value repeated first repeat repeated_key
  local -a registered
  secrets_file=$(cade_secrets_file) || exit 1
  if [ ! -f "$secrets_file" ]; then
    echo "secrets file $secrets_file does not exist" >&2
    exit 2
  fi

  read -r -a registered <<<"$CADE_SECRET_KEYS"
  if repeated=$(repeated_secret_key "$secrets_file" "${registered[@]}"); then
    read -r first repeat repeated_key <<<"$repeated"
    if [ -n "$repeated_key" ]; then
      echo "secrets file $secrets_file sets $repeated_key more than once" >&2
    else
      echo "secrets file $secrets_file sets the same key on lines $first and $repeat" >&2
    fi
    exit 2
  fi

  for key in $CADE_SECRET_KEYS; do
    # an empty pattern line in grep -f matches every line
    if ! value=$(read_secret "$secrets_file" "$key"); then
      echo "secrets file $secrets_file has no value for $key" >&2
      exit 2
    fi
    # the value goes through a file descriptor so it never appears in /proc/*/cmdline
    if transcript_matches "$file" -f <(printf '%s\n' "$value"); then
      echo "secret found: $key"
      exit 1
    fi
  done

  if transcript_matches "$file" -e 'sk-ant-'; then
    echo "secret found: sk-ant- pattern"
    exit 1
  fi

  echo "clean $file"
}

main "$@"
