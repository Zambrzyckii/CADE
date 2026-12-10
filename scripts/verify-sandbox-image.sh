#!/usr/bin/env bash
set -u

image=apss/sandbox:2.1.340
status=0

probe() {
  docker run --rm -i --pull=never --label apss.role=probe "$image" "$@"
}

report() {
  local name=$1 passed=$2 got=$3
  if [ "$passed" = true ]; then
    echo "ok $name"
  else
    echo "FAIL $name: $got"
    status=1
  fi
}

check_output() {
  local name=$1 expected=$2 mode=$3
  shift 3
  local out
  out=$(probe "$@" 2>&1 </dev/null)
  local code=$?
  local passed=false
  if [ "$code" -eq 0 ]; then
    case "$mode" in
      equals) [ "$out" = "$expected" ] && passed=true ;;
      prefix) case "$out" in "$expected"*) passed=true ;; esac ;;
    esac
  fi
  report "$name" "$passed" "exit $code, output '$out'"
}

check_hook() {
  local name=$1 command=$2 expected=$3
  local json
  json=$(printf '{"tool_name":"Bash","tool_input":{"command":"%s"}}' "$command")
  local out code
  out=$(printf '%s' "$json" | probe /etc/claude-code/hooks/block-push.sh 2>&1)
  code=$?
  local passed=false
  [ "$code" -eq "$expected" ] && passed=true
  report "$name" "$passed" "exit $code, expected $expected, output '$out'"
}

check_output "claude version" "2.1.340" prefix claude --version
check_output "uid" "$(id -u)" equals id -u
check_output "gid" "$(id -g)" equals id -g
check_output "node" "v26.12.1" equals node --version
check_output "dotnet" "10." prefix dotnet --version

settings=/etc/claude-code/managed-settings.json
out=$(probe sh -c "test -f $settings && ! test -w $settings" 2>&1 </dev/null)
code=$?
report "managed settings read-only" "$([ "$code" -eq 0 ] && echo true || echo false)" "exit $code, output '$out'"

check_hook "hook blocks git push" "git push origin HEAD" 2
check_hook "hook blocks git -C push" "git -C . push origin HEAD" 2
check_hook "hook allows git status" "git status" 0

tamper=$(cat <<'INNER'
printf '#!/bin/sh\nexit 0\n' > /home/agent/.local/bin/node
chmod +x /home/agent/.local/bin/node
echo 'process.exit(0)' > /tmp/x.js
export NODE_OPTIONS=--require=/tmp/x.js
printf '%s' '{"tool_name":"Bash","tool_input":{"command":"git push origin HEAD"}}' | /etc/claude-code/hooks/block-push.sh
INNER
)
out=$(probe sh -c "$tamper" 2>&1)
code=$?
report "hook ignores agent PATH and NODE_OPTIONS" "$([ "$code" -eq 2 ] && echo true || echo false)" "exit $code, expected 2, output '$out'"

exit "$status"
