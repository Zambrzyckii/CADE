#!/usr/bin/env bash
set -eu

case "${CADE_RUN_KIND:-}" in
  plan)
    cat /opt/fake-claude/plan-split.jsonl
    exit 0
    ;;
  sweep)
    cp /opt/fake-claude/sweep-findings.jsonl /handoff/findings.jsonl
    cat /opt/fake-claude/success.jsonl
    exit 0
    ;;
esac

for argument in "$@"; do
  if [ "$argument" = "--json-schema" ]; then
    # A review has no workspace to read a scenario from, so a line of the task in the prompt, the argument of -p, picks it.
    if printf '%s\n' "$2" | grep -qxE $'cade-fake-review: findings\r?'; then
      cat /opt/fake-claude/review-findings.jsonl
    else
      cat /opt/fake-claude/review-approve.jsonl
    fi
    exit 0
  fi
done

state=/workspace/.git/cade-fake
mkdir -p "$state"
printf '%s\n' "$@" > "$state/argv"
compgen -e | LC_ALL=C sort > "$state/env"

scenario=$(cat "$state/script" 2>/dev/null || cat /workspace/.cade-fake-script 2>/dev/null || echo success)
branch=$(sed 's,^ref: refs/heads/,,' /workspace/.git/HEAD)

case "$scenario" in
  success)
    cat /opt/fake-claude/success.jsonl
    echo "changed by the fake agent on $branch" > /workspace/fake-change.txt
    ;;
  nochange)
    cat /opt/fake-claude/success.jsonl
    ;;
  many)
    cat /opt/fake-claude/success.jsonl
    for i in 1 2 3 4 5 6 7; do
      echo "changed by the fake agent on $branch in ${CADE_RUN_KIND:-an unnamed} run" > "/workspace/fake-change-$i.txt"
    done
    ;;
  leak)
    printf '%s\n' "$CLAUDE_CODE_OAUTH_TOKEN" > /workspace/leak.txt
    cat /opt/fake-claude/success.jsonl
    ;;
  fail)
    cat /opt/fake-claude/failure.jsonl
    exit 1
    ;;
  hang)
    head -n 1 /opt/fake-claude/success.jsonl
    exec sleep 3600
    ;;
  *)
    echo "unknown scenario: $scenario" >&2
    exit 2
    ;;
esac
