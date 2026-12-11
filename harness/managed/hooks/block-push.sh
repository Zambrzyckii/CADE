#!/bin/sh
cmd=$(/usr/bin/env -i /usr/local/bin/node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>{try{process.stdout.write(JSON.parse(s).tool_input?.command??"")}catch{}})')
case "$cmd" in
  *"git push"*|*"git "*" push"*)
    echo "git push is done by the orchestrator" >&2
    exit 2
    ;;
esac
exit 0
