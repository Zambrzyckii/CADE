#!/usr/bin/env bash
# Creates a probe run network like the ones the worker creates, and checks that it reaches only the allowlisted
# hosts, that its bridge has no host IPv4 address and that it cannot reach the database container, nor the telemetry
# dashboard or the run event broker when its container exists. When something listens on PANEL_PORT of deploy/cade.env, it
# also checks that every listener of that port is bound to the loopback address.
# Called by hand and by CI after docker compose -f deploy/compose.yaml up -d --wait.
# Exit codes: 0 every line matched, 1 a line differed, the shared values failed, the curl image could not be pulled or the probe network could not be created, 2 wrong arguments.
set -uo pipefail

# shellcheck source=scripts/lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
# shellcheck source=scripts/lib/shared-values.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/shared-values.sh"
# shellcheck source=scripts/lib/docker.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/docker.sh"
# shellcheck source=scripts/lib/checks.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/checks.sh"

# Same value as NoProxy in src/Cade.Adapters.Docker/ProxyEnvironment.cs.
readonly NO_PROXY_HOSTS="localhost,127.0.0.1"
readonly CURL_TIMEOUT_SECONDS=10
readonly DATABASE_CONTAINER="cade-postgres"
readonly DATABASE_NETWORK="cade-db"
readonly DATABASE_PORT=5432
readonly DASHBOARD_CONTAINER="cade-dashboard"
readonly DASHBOARD_NETWORK="cade-telemetry"
readonly DASHBOARD_PORT=18889
readonly BROKER_CONTAINER="cade-kafka"
readonly BROKER_NETWORK="cade-events"
readonly BROKER_PORT=9092
readonly CONTAINER_TIMEOUT_SECONDS=3
readonly PROBE_NETWORK="cade-run-egress-check-$$"
# The curl exit codes that mean the network refused the probe.
# 6   CURLE_COULDNT_RESOLVE_HOST, the host name did not resolve
# 7   CURLE_COULDNT_CONNECT, the connection failed
# 28  CURLE_OPERATION_TIMEDOUT, the request timed out
# 56  CURLE_RECV_ERROR, how curl reports the 403 the proxy gives a CONNECT to a host off the list
readonly -a CURL_BLOCKED_EXITS=(6 7 28 56)
# 7   CURLE_COULDNT_CONNECT, the connection to the container port failed
# 28  CURLE_OPERATION_TIMEDOUT, the container port did not answer within CONTAINER_TIMEOUT_SECONDS
readonly -a CURL_UNREACHABLE_EXITS=(7 28)

# The six variables the worker sets in a sandbox, so a proxied probe takes the same route as the agent.
# Written by main, read by probe_exit_code.
PROXY_ENV=()

# run_curl_probe <docker-args...> -- <curl-args...>
run_curl_probe() {
  run_probe_container "$CURL_IMAGE" "$@"
}

# The probes never pull, and the curl image is the only image this check needs, so the check gets it itself.
ensure_curl_image() {
  docker image inspect "$CURL_IMAGE" >/dev/null 2>&1 ||
    docker pull -q "$CURL_IMAGE" >/dev/null 2>&1 ||
    die "cannot pull $CURL_IMAGE"
}

# Returns the exit code of the probe container, which is the exit code of curl when the container started.
probe_exit_code() {
  local url=$1 use_proxy=$2
  local docker_args=(--network "$PROBE_NETWORK")
  [ "$use_proxy" = yes ] && docker_args+=("${PROXY_ENV[@]}")
  run_curl_probe "${docker_args[@]}" -- -s -o /dev/null --max-time "$CURL_TIMEOUT_SECONDS" "$url" >/dev/null 2>&1
}

# "56" yes, "125" no, because docker exits 125 when the container never started, which says nothing about the network.
curl_says_blocked() {
  local code=$1 blocked
  for blocked in "${CURL_BLOCKED_EXITS[@]}"; do
    [ "$code" = "$blocked" ] && return 0
  done
  return 1
}

# The four line functions print the verdict word, and an error verdict carries its detail after the word.
# probe_line <url> <yes|no>
probe_line() {
  local url=$1 use_proxy=$2 code
  probe_exit_code "$url" "$use_proxy"
  code=$?
  if [ "$code" -eq 0 ]; then
    echo "allowed"
  elif curl_says_blocked "$code"; then
    echo "blocked"
  else
    echo "error probe exited $code"
  fi
}

bridge_line() {
  local addresses id
  id=$(docker network inspect -f '{{.Id}}' "$PROBE_NETWORK" 2>/dev/null)
  # ip runs on this machine, so this machine must be the Docker host. Elsewhere it reads another bridge.
  # When ip fails, for example because the bridge does not exist, the check cannot show that host
  # ports are out of reach, so the line says allowed.
  if addresses=$(ip -4 -o addr show dev "br-${id:0:12}" 2>/dev/null) && [ -z "$addresses" ]; then
    echo "blocked"
  else
    echo "allowed"
  fi
}

# The panel is a process of this machine, so no probe from a sandbox says more than the address it listens on.
# "LISTEN 0 512 127.0.0.1:18080 0.0.0.0:*" blocked, the same line with 0.0.0.0:18080 or [::1]:18080 allowed.
panel_line() {
  local listeners address
  # A failing ss shows nothing about the listeners, so it never reads as blocked.
  if ! listeners=$(ss -H -ltn "sport = :$PANEL_PORT" 2>/dev/null) || [ -z "$listeners" ]; then
    echo "error ss listed no listener of port $PANEL_PORT"
    return
  fi
  while read -r _ _ _ address _; do
    if [ "$address" != "127.0.0.1:$PANEL_PORT" ]; then
      echo "allowed"
      return
    fi
  done <<<"$listeners"
  echo "blocked"
}

# "0.002" and "1" yes, "" and "1e-3" no.
is_decimal() {
  [[ $1 =~ ^[0-9]+(\.[0-9]+)?$ ]]
}

# "0.000" and "0" yes, "0.001" no.
is_zero() {
  [[ $1 =~ ^0+(\.0+)?$ ]]
}

# "28" yes, "56" no.
curl_says_unreachable() {
  local code=$1 unreachable
  for unreachable in "${CURL_UNREACHABLE_EXITS[@]}"; do
    [ "$code" = "$unreachable" ] && return 0
  done
  return 1
}

# A connection that succeeds and then idles also ends curl in exit 28, so only time_connect tells a blocked
# route from an open one. A zero time_connect with exit 7 or 28 is blocked. Anything unclear, such as a
# missing container, is an error and never reads as blocked.
# container_line <container> <network> <port>
container_line() {
  local container=$1 network=$2 port=$3 address time_connect code
  address=$(docker inspect -f "{{(index .NetworkSettings.Networks \"$network\").IPAddress}}" "$container" 2>/dev/null)
  if [ -z "$address" ]; then
    echo "error $container has no address on $network"
    return
  fi
  time_connect=$(run_curl_probe --network "$PROBE_NETWORK" -- -s -o /dev/null --max-time "$CONTAINER_TIMEOUT_SECONDS" \
    -w '%{time_connect}' "telnet://$address:$port" 2>/dev/null)
  code=$?
  if ! is_decimal "$time_connect"; then
    echo "error probe exited $code"
  elif ! is_zero "$time_connect"; then
    echo "allowed"
  elif curl_says_unreachable "$code"; then
    echo "blocked"
  else
    echo "error probe exited $code"
  fi
}

main() {
  require_argument_count 0 0 "usage: scripts/check-egress.sh" "$@"
  load_shared_values
  ensure_curl_image
  trap 'remove_run_network "$PROBE_NETWORK"' EXIT
  create_run_network "$PROBE_NETWORK" || die "cannot create $PROBE_NETWORK, is $PROXY_CONTAINER running?"
  PROXY_ENV=(
    -e "HTTPS_PROXY=$PROXY_URL" -e "HTTP_PROXY=$PROXY_URL"
    -e "https_proxy=$PROXY_URL" -e "http_proxy=$PROXY_URL"
    -e "NO_PROXY=$NO_PROXY_HOSTS" -e "no_proxy=$NO_PROXY_HOSTS"
  )

  # kind|target|expected verdict. proxied probes the target URL through the proxy and direct probes it without.
  # bridge reads the probe network's bridge, database probes the database container, dashboard probes the dashboard
  # container, broker probes the broker container and panel reads the listeners of the panel's port, all five with an
  # empty target.
  local rows=(
    "proxied|https://api.anthropic.com|allowed"
    "proxied|https://registry.npmjs.org|allowed"
    "proxied|https://example.com|blocked"
    "direct|https://example.com|blocked"
    "direct|https://1.1.1.1|blocked"
    "bridge||blocked"
    "database||blocked"
  )
  # The dashboard and the broker are optional, so a PC without a container of one gets no line for it.
  docker container inspect -f '{{.Id}}' "$DASHBOARD_CONTAINER" >/dev/null 2>&1 && rows+=("dashboard||blocked")
  docker container inspect -f '{{.Id}}' "$BROKER_CONTAINER" >/dev/null 2>&1 && rows+=("broker||blocked")
  # The panel is optional too. A failing ss adds the row, which then reports it.
  local panel_listeners
  if ! panel_listeners=$(ss -H -ltn "sport = :$PANEL_PORT" 2>/dev/null) || [ -n "$panel_listeners" ]; then
    rows+=("panel||blocked")
  fi

  local row kind target expected label result verdict detail
  IFS='|' read -r _ target _ <<<"${rows[0]}"
  wait_until 30 2 probe_exit_code "$target" yes || warn "the proxy did not answer within 30 seconds"

  for row in "${rows[@]}"; do
    IFS='|' read -r kind target expected <<<"$row"
    case $kind in
      proxied)
        label=$target
        result=$(probe_line "$target" yes)
        ;;
      direct)
        label="$target (no proxy)"
        result=$(probe_line "$target" no)
        ;;
      bridge)
        label="host bridge"
        result=$(bridge_line)
        ;;
      database)
        label="$DATABASE_CONTAINER from the sandbox"
        result=$(container_line "$DATABASE_CONTAINER" "$DATABASE_NETWORK" "$DATABASE_PORT")
        ;;
      dashboard)
        label="$DASHBOARD_CONTAINER from the sandbox"
        result=$(container_line "$DASHBOARD_CONTAINER" "$DASHBOARD_NETWORK" "$DASHBOARD_PORT")
        ;;
      broker)
        label="$BROKER_CONTAINER from the sandbox"
        result=$(container_line "$BROKER_CONTAINER" "$BROKER_NETWORK" "$BROKER_PORT")
        ;;
      panel)
        label="cade-panel on the loopback address only"
        result=$(panel_line)
        ;;
      *)
        die "unknown egress row kind: $kind"
        ;;
    esac
    read -r verdict detail <<<"$result"
    if [ "$verdict" = "$expected" ]; then
      check_pass "$label $verdict"
    else
      [ -n "$detail" ] && verdict+=" ($detail)"
      check_fail "$label" "$verdict, expected $expected"
    fi
  done
  finish_checks
}

main "$@"
