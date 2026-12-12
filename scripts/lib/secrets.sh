# shellcheck shell=bash
# Path and secrets file helpers that follow the worker's rules. Source this file, never execute it.
# The parsing rules mirror SecretsFileParser.Parse and SecretsFileStore.Load in src/Cade.Adapters.Local/Secrets.

# Same rule as StorageLayout.Resolve, where an empty variable counts as unset.
cade_data_root() {
  if [ -n "${Cade__Storage__DataRoot:-}" ]; then
    printf '%s\n' "$Cade__Storage__DataRoot"
  elif [ -n "${XDG_DATA_HOME:-}" ]; then
    printf '%s\n' "$XDG_DATA_HOME/cade"
  else
    printf '%s\n' "${HOME:?neither XDG_DATA_HOME nor HOME is set}/.local/share/cade"
  fi
}

cade_secrets_file() {
  if [ -n "${Cade__Storage__SecretsFile:-}" ]; then
    printf '%s\n' "$Cade__Storage__SecretsFile"
  elif [ -n "${XDG_CONFIG_HOME:-}" ]; then
    printf '%s\n' "$XDG_CONFIG_HOME/cade/secrets.env"
  else
    printf '%s\n' "${HOME:?neither XDG_CONFIG_HOME nor HOME is set}/.config/cade/secrets.env"
  fi
}

trim() {
  local text=$1
  text=${text#"${text%%[![:space:]]*}"}
  text=${text%"${text##*[![:space:]]}"}
  printf '%s' "$text"
}

# read_secret <file> <key>
# Prints the value and returns 0, or returns 1 when the key is missing or its value is empty.
read_secret() {
  local file=$1 wanted=$2
  local line key value result=""
  # The test after || keeps a last line that has no trailing newline, as File.ReadLines does.
  while IFS= read -r line || [ -n "$line" ]; do
    # Same rule as SecretsFileParser.Parse, which trims each line before it looks at it.
    line=$(trim "$line")
    # Same rule as SecretsFileParser.Parse, which skips empty lines, comment lines and lines without =.
    if [ -z "$line" ] || [ "${line:0:1}" = '#' ] || [[ $line != *=* ]]; then
      continue
    fi
    # Same rule as SecretsFileParser.Parse, which splits the line at the first = and trims both sides.
    key=$(trim "${line%%=*}")
    [ "$key" = "$wanted" ] || continue
    value=$(trim "${line#*=}")
    # Same rule as SecretsFileParser.Unquote, which removes one pair of surrounding double quotes.
    if [ "${#value}" -ge 2 ] && [ "${value:0:1}" = '"' ] && [ "${value: -1}" = '"' ]; then
      value=${value:1:${#value}-2}
    fi
    # Same rule as SecretsFileParser.Parse, where a later line for the same key replaces the earlier one, even with an empty value.
    result=$value
  done < "$file"
  # Same rule as SecretsFileStore.Require, which counts an empty value as missing.
  [ -n "$result" ] || return 1
  printf '%s' "$result"
}

# The worker rejects a file with any group or other permission bit (SecretsFileStore.Load), so this is not a fixed 600.
# stat -L follows a symlink, as File.GetUnixFileMode does.
is_private_file() {
  local mode
  mode=$(stat -L -c %a "$1" 2>/dev/null) || return 1
  # stat drops leading zeros, so the padding keeps the last two digits of a mode such as 4 or 40.
  mode=00$mode
  [ "${mode: -2}" = 00 ]
}
