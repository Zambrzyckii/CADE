#!/usr/bin/env bash
# Checks that a transcript file holds none of the secrets from the secrets file, no sk-ant- prefix and no GitHub token of a shape the worker redacts.
# Called by hand before a transcript is published. Never prints a secret value.
# Exit codes: 0 clean, 1 a secret was found or the shared values failed, 2 wrong arguments, a missing or unreadable transcript or an unusable secrets file.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"
# shellcheck source=scripts/lib/secrets.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/secrets.sh"

# The token patterns for grep -E, run under LC_ALL=C so that the ranges mean ASCII letters and digits, as they do in
# the worker. TOKEN_NAMES holds the printed name at the same index.
# sk-ant-            SecretScanPolicy.AnthropicKeyPrefix in src/Cade.Application/Delivery/SecretScanPolicy.cs, bare, as the worker's commit and comment scans flag it
# ghp_ and friends   SecretPatterns.GitHubClassicPrefixes and GitHubClassicMinimumLength in src/Cade.Domain/Secrets/SecretPatterns.cs
# github_pat_        SecretPatterns.GitHubFineGrainedPrefix and GitHubFineGrainedMinimumLength in src/Cade.Domain/Secrets/SecretPatterns.cs
readonly -a TOKEN_PATTERNS=(
  'sk-ant-'
  '(ghp_|gho_|ghu_|ghs_|ghr_)[A-Za-z0-9]{30,}'
  'github_pat_[A-Za-z0-9_]{22,}'
)
readonly -a TOKEN_NAMES=('sk-ant-' 'ghp_ and friends' 'github_pat_')

# transcript_matches <file> <grep options>
# Returns 0 when grep finds the pattern and 1 when it does not. Exits 2 when grep cannot read the transcript, so a transcript that was not scanned is never reported clean.
transcript_matches() {
  local file=$1
  shift
  grep -a -q "$@" "$file" 2>/dev/null
  case $? in
    0) return 0 ;;
    1) return 1 ;;
    *) usage "cannot read $file" ;;
  esac
}

main() {
  require_argument_count 1 1 "usage: scripts/scan-transcript.sh <file>" "$@"
  local file=$1
  [ -f "$file" ] || usage "file $file does not exist"
  load_shared_values

  local secrets_file key value repeated first repeat repeated_key index
  local -a registered
  secrets_file=$(cade_secrets_file) || exit 1
  [ -f "$secrets_file" ] || usage "secrets file $secrets_file does not exist"

  read -r -a registered <<<"$CADE_SECRET_KEYS"
  if repeated=$(repeated_secret_key "$secrets_file" "${registered[@]}"); then
    read -r first repeat repeated_key <<<"$repeated"
    if [ -n "$repeated_key" ]; then
      usage "secrets file $secrets_file sets $repeated_key more than once"
    else
      usage "secrets file $secrets_file sets the same key on lines $first and $repeat"
    fi
  fi

  for key in $CADE_SECRET_KEYS; do
    # an empty pattern line in grep -f matches every line
    value=$(read_secret "$secrets_file" "$key") || usage "secrets file $secrets_file has no value for $key"
    # the value goes through a file descriptor so it never appears in /proc/*/cmdline
    if transcript_matches "$file" -F -f <(printf '%s\n' "$value"); then
      echo "secret found: $key"
      exit 1
    fi
  done

  for index in "${!TOKEN_PATTERNS[@]}"; do
    if LC_ALL=C transcript_matches "$file" -E -e "${TOKEN_PATTERNS[index]}"; then
      echo "secret found: ${TOKEN_NAMES[index]} pattern"
      exit 1
    fi
  done

  echo "clean $file"
}

main "$@"
