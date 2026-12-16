#!/usr/bin/env bash
# Checks that a sandbox image has the pinned tools, read-only managed settings and a working push hook.
# Called by hand and by CI after scripts/build-sandbox-image.sh.
# Exit codes: 0 every check passed, 1 a check or the shared values failed, 2 wrong arguments.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"
# shellcheck source=scripts/lib/checks.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/checks.sh"
# shellcheck source=scripts/lib/docker.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/docker.sh"
# shellcheck source=scripts/lib/image-probes.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/image-probes.sh"
# shellcheck source=scripts/lib/push-hook.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/push-hook.sh"

readonly MANAGED_SETTINGS=/etc/claude-code/managed-settings.json
# The hook reader sits beside HOOK_PATH from push-hook.sh.
readonly HOOK_DIR=${HOOK_PATH%/*}
readonly HOOK_READER=$HOOK_DIR/read-command.js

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

  check_version "claude version" "$CLAUDE_CODE_VERSION" probe claude --version
  check_equals "uid" "$(id -u)" probe id -u
  check_equals "gid" "$(id -g)" probe id -g
  check_equals "node" "v$NODE_VERSION" probe node --version
  check_prefix "dotnet" "10." probe dotnet --version
  check_equals "tmux" "tmux $TMUX_VERSION" probe tmux -V
  check_exit "git 2.45 or later" 0 git_is_at_least 2.45
  check_exit "tmux starts a server" 0 tmux_starts
  check_exit "less" 0 probe sh -c 'command -v less >/dev/null'
  check_exit "managed settings read-only" 0 file_is_read_only "$MANAGED_SETTINGS"
  check_exit "node not writable by agent" 0 paths_are_read_only_with_dir /usr/local/bin/node
  check_exit "hooks not writable by agent" 0 paths_are_read_only_with_dir "$HOOK_PATH" "$HOOK_READER" "$HOOK_DIR"
  check_hook_blocks "git push" 'git push origin HEAD'
  check_hook_blocks "git -C push" 'git -C . push origin HEAD'
  check_hook_allows "git status" 'git status'
  check_hook_blocks "git push split by a tab" $'git\tpush origin HEAD'
  check_exit_with_input "hook blocks unreadable input" 2 "not json" probe_with_stdin "$HOOK_PATH"
  check_exit "hook ignores agent PATH and NODE_OPTIONS" 2 hook_under_tamper 'git push origin HEAD'
  check_hook_blocks "git push in double quotes" 'git "push" origin HEAD'
  check_hook_blocks "git push with a backslash" 'git pu\sh origin HEAD'
  check_hook_blocks "git push in ANSI-C quotes" "git \$'push' origin HEAD"
  check_hook_blocks "git push after an assignment" 'FOO=1 git push origin HEAD'
  check_hook_blocks "git push after env" 'env git push origin HEAD'
  check_hook_blocks "git push in bash -c" 'bash -c "git push origin HEAD"'
  check_hook_blocks "git push on a second line" $'true\ngit push origin HEAD'
  check_hook_blocks "git --git-dir push" 'git --git-dir .git push origin HEAD'
  check_hook_blocks "git push after a here-string" $'cat <<< "EOF"\ngit -C . push origin HEAD'
  check_hook_allows "git log then cat push.log" 'git log && cat push.log'
  check_hook_allows "a heredoc holding don't" $'cat <<EOF\ndon\'t stop\nEOF'
  check_hook_allows "a comment holding it's" "git status # it's fine"
  finish_checks
}

main "$@"
