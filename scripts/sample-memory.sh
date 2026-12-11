#!/usr/bin/env bash
set -u

if [ "$#" -ne 1 ]; then
  echo "usage: scripts/sample-memory.sh <output-file>" >&2
  exit 2
fi

output=$1
deadline=$((SECONDS + 120))
id=""
while [ -z "$id" ]; do
  id=$(docker ps -q --no-trunc --filter label=apss.role=sandbox | head -n 1)
  if [ -z "$id" ]; then
    if [ "$SECONDS" -ge "$deadline" ]; then
      echo "no sandbox container appeared within 120 seconds" >&2
      exit 1
    fi
    sleep 1
  fi
done

name=$(docker inspect -f '{{.Name}}' "$id" 2>/dev/null)
name=${name#/}
cgroup="/sys/fs/cgroup/system.slice/docker-$id.scope"

peak=""
oom=""
while [ -d "$cgroup" ]; do
  value=$(cat "$cgroup/memory.peak" 2>/dev/null) && [ -n "$value" ] && peak=$value
  value=$(awk '$1 == "oom_kill" { print $2 }' "$cgroup/memory.events" 2>/dev/null) && [ -n "$value" ] && oom=$value
  sleep 1
done

if [ -z "$peak" ] || [ -z "$oom" ]; then
  echo "could not read memory.peak and memory.events of $cgroup" >&2
  exit 1
fi

echo "peak_bytes=$peak peak_mib=$((peak / 1048576)) oom_kill=$oom container=$name" > "$output"
