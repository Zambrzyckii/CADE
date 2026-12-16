# shellcheck shell=bash
# Exercises harness/managed/hooks/block-push.sh inside the image from outside it. Source this file, never execute it.
# Source checks.sh first. The sourcing script defines probe and probe_with_stdin, which run a command in the image under test.

# Where harness/image/Dockerfile installs the hook.
readonly HOOK_PATH=/etc/claude-code/hooks/block-push.sh

# hook_input <command>
# The five escapes are the characters that would break the JSON string of a shell command.
# Backslash goes first, so the backslashes added by the other four are not doubled.
hook_input() {
  local text=$1
  local backslash=$'\\' quote='"'
  text=${text//"$backslash"/"$backslash$backslash"}
  text=${text//"$quote"/"$backslash$quote"}
  text=${text//$'\t'/"${backslash}t"}
  text=${text//$'\n'/"${backslash}n"}
  text=${text//$'\r'/"${backslash}r"}
  printf '{"tool_name":"Bash","tool_input":{"command":"%s"}}' "$text"
}

# hook_under_tamper <command>
# Runs the hook on the command after agent put fakes of node, tr and env first on PATH and set NODE_OPTIONS.
# A failed setup line exits 3, because with set -e alone sh exits 2 on a failed redirection,
# which is the code the hook gives for a blocked push.
hook_under_tamper() {
  local tamper
  tamper=$(cat <<'INNER'
set -e
for fake in node tr env; do
  printf '#!/bin/sh\ncat >/dev/null\n' > "/home/agent/.local/bin/$fake" || exit 3
  chmod +x "/home/agent/.local/bin/$fake" || exit 3
done
echo 'process.exit(0)' > /tmp/x.js || exit 3
export NODE_OPTIONS=--require=/tmp/x.js
printf '%s' "$1" | "$2"
INNER
  )
  probe sh -c "$tamper" _ "$(hook_input "$1")" "$HOOK_PATH"
}

# check_hook_blocks <name> <command>
# Passes when the hook exits 2 for the command. Prints the check as "hook blocks <name>".
check_hook_blocks() {
  check_exit_with_input "hook blocks $1" 2 "$(hook_input "$2")" probe_with_stdin "$HOOK_PATH"
}

# check_hook_allows <name> <command>
# Passes when the hook exits 0 for the command. Prints the check as "hook allows <name>".
check_hook_allows() {
  check_exit_with_input "hook allows $1" 0 "$(hook_input "$2")" probe_with_stdin "$HOOK_PATH"
}
