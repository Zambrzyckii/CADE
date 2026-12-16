#!/bin/sh
# Blocks a Bash tool call that would run git push. The PreToolUse hook of the managed settings.
# Called by Claude Code before every Bash tool call, with the hook input JSON on stdin.
# read-command.js beside it reads the command as shell words and decides. This script maps its exit code.
# Exit codes: 0 the call may run, 2 the call is blocked with a reason on stderr. Prints nothing on stdout.
#
# The hook is a tripwire. The boundary is that no GitHub credential exists in the sandbox.
# Out of its reach are a push spelled through a variable or an expansion it cannot see, such as $cmd push,
# g${x}t push or ${x:-gi}t push, a push assembled at run time, such as echo push | xargs git, a script file, an
# alias, either a shell alias or git -c alias.x=push, git's remote helpers spoken to directly, git copied or linked
# under another name, a glob with fewer than two plain characters that names git, such as g?? or *, an extglob
# group that names git only by repeating or through !(...), such as *(g|i|t), and a program's own splitting of its
# arguments, such as env -S'git "push"'.
set -u

# The agent controls the inherited PATH, so anything not given as an absolute path is looked up in system directories only.
PATH=/usr/bin:/bin
export PATH

# Node runs with an empty environment and an absolute path, so the agent's PATH and NODE_OPTIONS cannot replace it.
/usr/bin/env -i /usr/local/bin/node /etc/claude-code/hooks/read-command.js >/dev/null
case $? in
  0)
    exit 0
    ;;
  2)
    echo "git push is done by the orchestrator" >&2
    exit 2
    ;;
  *)
    # A reader that failed, crashed or hit a cap must not look like a command that is safe to run.
    echo "the push guard could not read the command, so it is blocked" >&2
    exit 2
    ;;
esac
