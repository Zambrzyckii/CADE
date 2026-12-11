#!/bin/sh
set -u

# Node runs with an empty environment and an absolute path, so the agent's PATH and NODE_OPTIONS cannot replace it.
cmd=$(/usr/bin/env -i /usr/local/bin/node /etc/claude-code/hooks/read-command.js) || {
  echo "the push guard could not read the command, so it is blocked" >&2
  exit 2
}

# A tab, newline or carriage return between git and push would pass both patterns below.
cmd=$(printf '%s' "$cmd" | tr '\t\n\r' '   ' | tr -s ' ')

case "$cmd" in
  *"git push"*|*"git "*" push"*)
    echo "git push is done by the orchestrator" >&2
    exit 2
    ;;
  *)
    exit 0
    ;;
esac
