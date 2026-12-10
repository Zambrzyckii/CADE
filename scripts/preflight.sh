#!/usr/bin/env bash
set -u

data_root="${XDG_DATA_HOME:-$HOME/.local/share}/apss"
secrets_file="${XDG_CONFIG_HOME:-$HOME/.config}/apss/secrets.env"
min_free_bytes=20000000000
failed=0

pass() { echo "ok $1"; }
fail() { echo "FAIL $1: $2"; failed=1; }

if docker info >/dev/null 2>&1; then pass "docker"; else fail "docker" "docker info failed, is the daemon running?"; fi

if docker compose version >/dev/null 2>&1; then pass "docker compose"; else fail "docker compose" "the compose plugin is missing"; fi

if dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then pass "dotnet 10 sdk"; else fail "dotnet 10 sdk" "no SDK with major version 10 is installed"; fi

git_name="$(git config --global user.name 2>/dev/null)"
git_email="$(git config --global user.email 2>/dev/null)"
if [ -n "$git_name" ] && [ -n "$git_email" ]; then pass "git identity"; else fail "git identity" "global user.name or user.email is empty"; fi

if gh auth status >/dev/null 2>&1; then pass "gh auth"; else fail "gh auth" "gh is not logged in"; fi

probe="$data_root"
while [ ! -e "$probe" ] && [ "$probe" != "/" ]; do probe="$(dirname "$probe")"; done
free_bytes="$(df --output=avail -B1 "$probe" 2>/dev/null | tail -n 1 | tr -d ' ')"
if [ -n "$free_bytes" ] && [ "$free_bytes" -ge "$min_free_bytes" ] 2>/dev/null; then
  pass "disk"
else
  fail "disk" "less than 20 GB free on the filesystem of $probe"
fi

if [ ! -f "$secrets_file" ]; then
  fail "secrets file" "$secrets_file does not exist"
else
  mode="$(stat -c %a "$secrets_file" 2>/dev/null)"
  if [ "$mode" = "600" ] || [ "$mode" = "400" ]; then
    pass "secrets file"
  else
    fail "secrets file" "$secrets_file has mode $mode, expected 600 or 400"
  fi
fi

if [ ! -f "$secrets_file" ]; then
  fail "secrets keys" "$secrets_file does not exist"
else
  missing=""
  grep -Eq '^CLAUDE_CODE_OAUTH_TOKEN=.+' "$secrets_file" 2>/dev/null || missing="CLAUDE_CODE_OAUTH_TOKEN"
  grep -Eq '^APSS_GITHUB_TOKEN=.+' "$secrets_file" 2>/dev/null || missing="${missing:+$missing, }APSS_GITHUB_TOKEN"
  if [ -z "$missing" ]; then pass "secrets keys"; else fail "secrets keys" "missing or empty key $missing"; fi
fi

exit "$failed"
