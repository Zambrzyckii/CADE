#!/bin/sh
set -u

# The agent controls the inherited PATH, so anything not given as an absolute path is looked up in system directories only.
PATH=/usr/bin:/bin
export PATH

# Node runs with an empty environment and an absolute path, so the agent's PATH and NODE_OPTIONS cannot replace it.
cmd=$(/usr/bin/env -i /usr/local/bin/node /etc/claude-code/hooks/read-command.js) || {
  echo "the push guard could not read the command, so it is blocked" >&2
  exit 2
}

case "$cmd" in
  *"git push"*|*"git "*" push"*)
    echo "git push is done by the orchestrator" >&2
    exit 2
    ;;
  *)
    exit 0
    ;;
esac
