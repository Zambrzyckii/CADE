# shellcheck shell=bash
# Path and secrets file helpers that follow the worker's rules. Source this file, never execute it.
# The parsing rules mirror SecretsFileParser.Parse and SecretsFileStore.Load in src/Cade.Adapters.Local/Secrets.
# Two inputs are still read differently, and the agreement test leaves both out.
# A lone carriage return inside a line ends the line for the worker and not for these helpers.
# A whitespace character outside ASCII is trimmed by the worker, and here only when the locale counts it as space.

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

# _secret_pairs <file>
# Prints each assignment of the file as the key, a NUL, the value and a NUL, in file order.
_secret_pairs() {
  local file=$1
  local line key value first=1
  local bom=$'\xEF\xBB\xBF'
  # The test after || keeps a last line that has no trailing newline, as File.ReadLines does.
  while IFS= read -r line || [ -n "$line" ]; do
    # Same rule as File.ReadLines, which drops a leading UTF-8 byte order mark.
    if [ "$first" -eq 1 ]; then
      line=${line#"$bom"}
      first=0
    fi
    # Same rule as SecretsFileParser.Parse, which trims each line before it looks at it.
    line=$(trim "$line")
    # Same rule as SecretsFileParser.Parse, which skips empty lines, comment lines and lines without =.
    if [ -z "$line" ] || [ "${line:0:1}" = '#' ] || [[ $line != *=* ]]; then
      continue
    fi
    # Same rule as SecretsFileParser.Parse, which splits the line at the first = and trims both sides.
    key=$(trim "${line%%=*}")
    value=$(trim "${line#*=}")
    # Same rule as SecretsFileParser.Unquote, which removes one pair of surrounding double quotes.
    if [ "${#value}" -ge 2 ] && [ "${value:0:1}" = '"' ] && [ "${value: -1}" = '"' ]; then
      value=${value:1:${#value}-2}
    fi
    printf '%s\0%s\0' "$key" "$value"
  done < "$file"
}

# repeated_secret_key <file>
# Prints the key of the earliest line that sets a key already set on an earlier line and returns 0,
# or prints nothing and returns 1 when no key repeats. Same rule as SecretsFileStore.Load.
repeated_secret_key() {
  local file=$1
  local key value
  # Keys are kept between newlines, which a key cannot contain, so any text is safe as a key.
  local seen=$'\n'
  while IFS= read -r -d '' key && IFS= read -r -d '' value; do
    if [[ $seen == *$'\n'"$key"$'\n'* ]]; then
      printf '%s' "$key"
      return 0
    fi
    seen+=$key$'\n'
  done < <(_secret_pairs "$file")
  return 1
}

# read_secret <file> <key>
# Prints the value and returns 0. Returns 1 when the key is missing or its value is empty.
# Returns 3 and prints nothing when the key is set on more than one line.
read_secret() {
  local file=$1 wanted=$2
  local key value result="" count=0
  while IFS= read -r -d '' key && IFS= read -r -d '' value; do
    if [ "$key" = "$wanted" ]; then
      count=$((count + 1))
      result=$value
    fi
  done < <(_secret_pairs "$file")
  # Same rule as SecretsFileStore.Load, which rejects a key that is set on more than one line.
  [ "$count" -le 1 ] || return 3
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
