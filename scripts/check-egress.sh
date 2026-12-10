#!/usr/bin/env bash
set -u

proxy="http://apss-proxy:3128"
image="curlimages/curl:8.24.0"

probe() {
  local url="$1" use_proxy="$2"
  local env_args=()
  if [ "$use_proxy" = "yes" ]; then
    env_args=(-e "HTTPS_PROXY=$proxy" -e "https_proxy=$proxy")
  fi
  docker run --rm --label apss.role=probe --network apss-sandbox "${env_args[@]}" \
    "$image" -s -o /dev/null --max-time 10 "$url" >/dev/null 2>&1
}

report() {
  local url="$1" use_proxy="$2" suffix=""
  [ "$use_proxy" = "no" ] && suffix=" (no proxy)"
  if probe "$url" "$use_proxy"; then echo "allowed $url$suffix"; else echo "blocked $url$suffix"; fi
}

deadline=$((SECONDS + 30))
until probe "https://api.anthropic.com" yes; do
  if [ "$SECONDS" -ge "$deadline" ]; then break; fi
  sleep 2
done

actual="$(
  report "https://api.anthropic.com" yes
  report "https://registry.npmjs.org" yes
  report "https://example.com" yes
  report "https://example.com" no
)"

expected="allowed https://api.anthropic.com
allowed https://registry.npmjs.org
blocked https://example.com
blocked https://example.com (no proxy)"

echo "$actual"
[ "$actual" = "$expected" ]
