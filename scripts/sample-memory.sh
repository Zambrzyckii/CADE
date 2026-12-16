#!/usr/bin/env bash
# Samples the peak memory and the OOM kill count of one sandbox container until it exits.
# Start it in the background before a run. It writes one line to the output file at the end.
# It assumes cgroup v2 and Docker's systemd cgroup driver, which puts the cgroup of a container under CGROUP_ROOT.
# Exit codes: 0 the line was written, 1 no sample or the output file is not writable, 2 wrong arguments.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"

readonly WAIT_SECONDS=120
readonly BYTES_PER_MIB=1048576
# This path exists only with cgroup v2 and Docker's systemd cgroup driver.
readonly CGROUP_ROOT=/sys/fs/cgroup/system.slice

# Written by find_sandbox when exactly one sandbox container matches.
SANDBOX_ID=""
SANDBOX_NAME=""

# find_sandbox <name>
# Sets SANDBOX_ID and SANDBOX_NAME and returns 0 when one running sandbox container matches.
# The name may be empty. Returns 1 when none matches yet and exits when several match.
find_sandbox() {
  local wanted=$1 listing id name
  local ids=() names=()
  listing=$(docker ps --no-trunc --filter "label=$ROLE_LABEL=sandbox" --format '{{.ID}} {{.Names}}') ||
    die "docker ps failed"
  while read -r id name; do
    [ -n "$id" ] || continue
    if [ -z "$wanted" ] || [ "$name" = "$wanted" ]; then
      ids+=("$id")
      names+=("$name")
    fi
  done <<<"$listing"
  case ${#ids[@]} in
    0) return 1 ;;
    1) SANDBOX_ID=${ids[0]} SANDBOX_NAME=${names[0]} ;;
    *) die "more than one sandbox container is running (${names[*]}), pass the container name" ;;
  esac
}

# read_oom_kill <memory.events file>
read_oom_kill() {
  local key value
  while read -r key value; do
    if [ "$key" = oom_kill ]; then
      echo "$value"
      return 0
    fi
  done 2>/dev/null <"$1"
  return 1
}

main() {
  require_argument_count 1 2 "usage: scripts/sample-memory.sh <output-file> [container-name]" "$@"
  load_shared_values
  local output=$1 wanted=${2:-}

  # Truncating first fails at once on an unwritable path, instead of after a whole run.
  { : >"$output"; } 2>/dev/null || die "cannot write $output"

  wait_until "$WAIT_SECONDS" 1 find_sandbox "$wanted" ||
    die "no sandbox container appeared within $WAIT_SECONDS seconds"

  local cgroup="$CGROUP_ROOT/docker-$SANDBOX_ID.scope"
  local peak="" oom="" value seen=0
  while [ -d "$cgroup" ]; do
    seen=1
    value=$(cat "$cgroup/memory.peak" 2>/dev/null) && [ -n "$value" ] && peak=$value
    value=$(read_oom_kill "$cgroup/memory.events") && [ -n "$value" ] && oom=$value
    sleep 1
  done

  if [ "$seen" -eq 0 ]; then
    die "the cgroup of container $SANDBOX_NAME was not found under $CGROUP_ROOT, which assumes the systemd cgroup driver"
  fi
  if [ -z "$peak" ] || [ -z "$oom" ]; then
    die "could not read memory.peak and memory.events of $cgroup"
  fi

  echo "peak_bytes=$peak peak_mib=$((peak / BYTES_PER_MIB)) oom_kill=$oom container=$SANDBOX_NAME" >"$output" ||
    die "cannot write $output"
}

main "$@"
