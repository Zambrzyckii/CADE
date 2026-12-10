#!/usr/bin/env bash
set -u

if [ "$#" -ne 1 ] || [ ! -f "$1" ]; then
  echo "usage: scripts/scan-transcript.sh <file>" >&2
  exit 2
fi

file=$1
secrets_file="${XDG_CONFIG_HOME:-$HOME/.config}/apss/secrets.env"
if [ ! -f "$secrets_file" ]; then
  echo "secrets file $secrets_file does not exist" >&2
  exit 2
fi

value_of() {
  local line value
  line=$(grep -E "^[[:space:]]*$1[[:space:]]*=" "$secrets_file" | tail -n 1)
  value=${line#*=}
  value=${value#"${value%%[![:space:]]*}"}
  value=${value%"${value##*[![:space:]]}"}
  if [ "${#value}" -ge 2 ] && [ "${value:0:1}" = '"' ] && [ "${value: -1}" = '"' ]; then
    value=${value:1:${#value}-2}
  fi
  printf '%s' "$value"
}

for key in CLAUDE_CODE_OAUTH_TOKEN APSS_GITHUB_TOKEN; do
  value=$(value_of "$key")
  if [ -z "$value" ]; then
    echo "secrets file $secrets_file has no value for $key" >&2
    exit 2
  fi
  if grep -a -F -q -f <(printf '%s\n' "$value") "$file"; then
    echo "secret found: $key"
    exit 1
  fi
done

if grep -a -F -q -e 'sk-ant-' "$file"; then
  echo "secret found: sk-ant- pattern"
  exit 1
fi

echo "clean $file"
