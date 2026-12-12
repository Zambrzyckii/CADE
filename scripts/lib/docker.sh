# shellcheck shell=bash
# Docker helpers for scripts that probe images and containers. Source this file, never execute it.
# Call load_shared_values from common.sh first, because run_probe_container reads ROLE_LABEL.

# run_probe_container <image> [docker-args...] -- <command...>
# The separator is required, also when there are no docker arguments. Pass -i among the docker
# arguments when the command reads stdin. --pull=never keeps a missing image from being pulled,
# because the cade namespace on Docker Hub belongs to someone else.
run_probe_container() {
  local image=$1
  shift
  local docker_args=()
  while [ "$#" -gt 0 ] && [ "$1" != "--" ]; do
    docker_args+=("$1")
    shift
  done
  [ "$#" -gt 0 ] || die "run_probe_container needs -- before the command"
  shift
  docker run --rm --pull=never --label "${ROLE_LABEL:?run load_shared_values first}=probe" \
    "${docker_args[@]}" "$image" "$@"
}

# wait_until <seconds> <step-seconds> <command...>
# Runs the command at once and then every step until it succeeds. Returns 1 when it still fails
# after the deadline.
wait_until() {
  local seconds=$1 step=$2
  shift 2
  local deadline=$((SECONDS + seconds))
  until "$@"; do
    [ "$SECONDS" -lt "$deadline" ] || return 1
    sleep "$step"
  done
}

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
