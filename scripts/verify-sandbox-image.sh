#!/usr/bin/env bash
# Checks that a sandbox image has the pinned tools, read-only managed settings and a working push hook.
# Called by hand and by CI after scripts/build-sandbox-image.sh.
# Exit codes: 0 every check passed, 1 a check or the shared values failed, 2 wrong arguments.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/checks.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/checks.sh"
# shellcheck source=scripts/lib/docker.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/docker.sh"

# Written by main, read by probe and probe_with_stdin.
IMAGE=""

# shellcheck disable=SC2329 # passed by name to the check helpers, which shellcheck cannot follow
probe() {
  run_probe_container "$IMAGE" -- "$@"
}

# shellcheck disable=SC2329 # passed by name to the check helpers, which shellcheck cannot follow
probe_with_stdin() {
  run_probe_container "$IMAGE" -i -- "$@"
}

main() {
  require_argument_count 0 1 "usage: scripts/verify-sandbox-image.sh [image]" "$@"
  load_shared_values
  IMAGE=${1:-$SANDBOX_IMAGE_NAME:$CLAUDE_CODE_VERSION}

  local settings=/etc/claude-code/managed-settings.json
  local hook_dir=/etc/claude-code/hooks
  local hook=$hook_dir/block-push.sh
  local hook_reader=$hook_dir/read-command.js
  # The path is a positional argument, so the script text holds no value that needs quoting.
  # The settings file must be a regular file, so a directory at its path fails the check.
  # shellcheck disable=SC2016 # "$1" must reach sh unexpanded, the container shell expands it
  local file_read_only='test -f "$1" && ! test -w "$1"'
  # A file can also be replaced by unlinking it, so its directory must not be writable either.
  # Every path given must pass, and the first one that does not ends the loop with exit 1.
  # shellcheck disable=SC2016 # "$p" must reach sh unexpanded, the container shell expands it
  local read_only_with_dir='for p in "$@"; do test -e "$p" && ! test -w "$p" && ! test -w "$(dirname "$p")" || exit 1; done'
  local tamper
  # A failed setup line exits 3, because with set -e alone sh exits 2 on a failed redirection,
  # which is the code the hook gives for a blocked push.
  tamper=$(cat <<'INNER'
set -e
for fake in node tr env; do
  printf '#!/bin/sh\ncat >/dev/null\n' > "/home/agent/.local/bin/$fake" || exit 3
  chmod +x "/home/agent/.local/bin/$fake" || exit 3
done
echo 'process.exit(0)' > /tmp/x.js || exit 3
export NODE_OPTIONS=--require=/tmp/x.js
printf '%s' "$1" | /etc/claude-code/hooks/block-push.sh
INNER
  )

  check_version "claude version" "$CLAUDE_CODE_VERSION" probe claude --version
  check_equals "uid" "$(id -u)" probe id -u
  check_equals "gid" "$(id -g)" probe id -g
  check_equals "node" "v$NODE_VERSION" probe node --version
  check_prefix "dotnet" "10." probe dotnet --version
  check_equals "tmux" "tmux $TMUX_VERSION" probe tmux -V
  # sort -V puts the lower version first, so the minimum comes first when git is at least that version.
  # shellcheck disable=SC2016 # "$1" must reach sh unexpanded, the container shell expands it
  check_exit "git 2.45 or later" 0 probe sh -c 'v=$(git --version | cut -d" " -f3); [ "$(printf "%s\n%s\n" "$1" "$v" | sort -V | head -n 1)" = "$1" ]' _ 2.45
  check_exit "tmux starts a server" 0 probe sh -c 'tmux -S /tmp/check.sock new-session -d && tmux -S /tmp/check.sock kill-server'
  check_exit "less" 0 probe sh -c 'command -v less >/dev/null'
  check_exit "managed settings read-only" 0 probe sh -c "$file_read_only" _ "$settings"
  check_exit "node not writable by agent" 0 probe sh -c "$read_only_with_dir" _ /usr/local/bin/node
  check_exit "hooks not writable by agent" 0 probe sh -c "$read_only_with_dir" _ "$hook" "$hook_reader" "$hook_dir"
  check_exit_with_input "hook blocks git push" 2 "$(hook_input 'git push origin HEAD')" probe_with_stdin "$hook"
  check_exit_with_input "hook blocks git -C push" 2 "$(hook_input 'git -C . push origin HEAD')" probe_with_stdin "$hook"
  check_exit_with_input "hook allows git status" 0 "$(hook_input 'git status')" probe_with_stdin "$hook"
  check_exit_with_input "hook blocks git push split by a tab" 2 "$(hook_input "$(printf 'git\tpush origin HEAD')")" probe_with_stdin "$hook"
  check_exit_with_input "hook blocks unreadable input" 2 "not json" probe_with_stdin "$hook"
  check_exit "hook ignores agent PATH and NODE_OPTIONS" 2 \
    probe sh -c "$tamper" _ "$(hook_input 'git push origin HEAD')"
  finish_checks
}

main "$@"
