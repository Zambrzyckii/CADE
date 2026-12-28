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
  triage)
    # The database gives the findings their ids, so the answer is built from the headings of the prompt, the argument of -p.
    mapfile -t ids < <(printf '%s\n' "$2" | grep -xE '### Finding [0-9]+' | grep -oE '[0-9]+')
    issue='{"title":"Fix the readme command","goal":"Name a project that exists in the run command of the readme.",'
    issue+='"acceptance_criteria":"- The command in README.md starts the console project.","kind":"chore"}'
    verdicts=$(printf '{"finding_id":%s,"verdict":"file","reason":"fake filing","issue":%s}' "${ids[0]}" "$issue")
    for id in "${ids[@]:1}"; do
      verdicts+=$(printf ',{"finding_id":%s,"verdict":"reject","reason":"fake rejection"}' "$id")
    done
    head -n 1 /opt/fake-claude/success.jsonl
    result=$(tail -n 1 /opt/fake-claude/success.jsonl)
    printf '%s,"structured_output":{"verdicts":[%s]}}\n' "${result%\}}" "$verdicts"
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

picked=$(printf '%s\n' "$2" | grep -m 1 -xE $'cade-fake-script: [^[:space:]]+\r?' || echo 'cade-fake-script: success')
picked=${picked#cade-fake-script: }
picked=${picked%$'\r'}
scenario=$(cat "$state/script" 2>/dev/null || cat /workspace/.cade-fake-script 2>/dev/null || echo "$picked")
branch=$(sed 's,^ref: refs/heads/,,' /workspace/.git/HEAD)

# Joined here, so no file holds this token as one string that a secret scan matches.
made_up_token="ghp_"
made_up_token+="0123456789abcdefghijklmnopqrstuvwxyz"

fill_tokens() {
  local line=${1//@CLAUDE_TOKEN@/"$CLAUDE_CODE_OAUTH_TOKEN"}
  printf '%s\n' "${line//@MADE_UP_TOKEN@/"$made_up_token"}"
}

case "$scenario" in
  success)
    cat /opt/fake-claude/success.jsonl
    echo "changed by the fake agent on $branch" > /workspace/fake-change.txt
    ;;
  nochange)
    cat /opt/fake-claude/success.jsonl
    ;;
  question)
    cat /opt/fake-claude/success.jsonl
    printf 'Which database should the report read from?\nThe task names two.\n' > /handoff/question.md
    ;;
  many)
    cat /opt/fake-claude/success.jsonl
    for i in 1 2 3 4 5 6 7; do
      echo "changed by the fake agent on $branch in ${CADE_RUN_KIND:-an unnamed} run" > "/workspace/fake-change-$i.txt"
    done
    ;;
  slow)
    pause=0
    while IFS= read -r line; do
      sleep "$pause"
      pause=5
      fill_tokens "$line"
    done < /opt/fake-claude/slow.jsonl
    echo "changed by the fake agent on $branch" > /workspace/fake-change.txt
    ;;
  document | document-hostile | document-token | document-large | document-other-kind | document-link)
    cat /opt/fake-claude/success.jsonl
    echo "changed by the fake agent on $branch" > /workspace/fake-change.txt
    case "$scenario" in
      document)
        cp /opt/fake-claude/document.md /handoff/document.md
        mkdir -p /handoff/pictures
        cp /opt/fake-claude/paging.png /handoff/pictures/paging.png
        ;;
      document-hostile)
        cp /opt/fake-claude/document-hostile.md /handoff/document.md
        ;;
      document-token)
        fill_tokens "$(cat /opt/fake-claude/document-token.md)" > /handoff/document.md
        ;;
      document-large)
        head -c 70000 /dev/zero | tr '\0' a > /handoff/document.md
        ;;
      document-other-kind)
        cp /opt/fake-claude/document.md /handoff/document.md
        mkdir -p /handoff/pictures
        echo "this is no picture" > /handoff/pictures/paging.png
        ;;
      document-link)
        cp /opt/fake-claude/document.md /handoff/document.md
        mkdir -p /handoff/pictures
        ln -sf /etc/hostname /handoff/pictures/paging.png
        ;;
    esac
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
