# shellcheck shell=bash
# Docker helpers for scripts that probe images and containers. Source this file, never execute it.
# Call load_shared_values from shared-values.sh first, because the helpers read ROLE_LABEL, RUN_NETWORK_ROLE and PROXY_CONTAINER.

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

# create_run_network <name>
# Creates a network with the options of DockerRunNetworks.CreateParameters in the worker, then attaches the proxy.
# Removes the network again when the proxy cannot join. Returns 1 then.
create_run_network() {
  local name=$1
  docker network create --driver bridge --internal \
    -o com.docker.network.bridge.gateway_mode_ipv4=isolated \
    --label "$ROLE_LABEL=$RUN_NETWORK_ROLE" "$name" >/dev/null || return 1
  docker network connect "$name" "$PROXY_CONTAINER" >/dev/null 2>&1 && return 0
  docker network rm "$name" >/dev/null 2>&1
  return 1
}

# remove_run_network <name>
remove_run_network() {
  docker network disconnect --force "$1" "$PROXY_CONTAINER" >/dev/null 2>&1
  docker network rm "$1" >/dev/null 2>&1
}
