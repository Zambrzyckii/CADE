# shellcheck shell=bash
# Path and secrets file helpers that follow the worker's rules. Source this file, never execute it.
# The secrets file rules as docs/operations/configuration.md lists them. Each names the member it mirrors, in
# src/Cade.Adapters.Local/Secrets or in .NET.
#   1. A line is trimmed, then skipped when it is blank, starts with # or has no = (SecretsFileParser.Parse).
#   2. The key is trimmed. The value is everything after the first =, trimmed, with one pair of surrounding double
#      quotes removed (SecretsFileParser.Parse and Unquote).
#   3. A leading UTF-8 byte order mark is dropped (File.ReadLines).
#   4. Keys that were not registered are ignored, unless one of them is set on more than one line
#      (SecretsFileStore.Load).
#   5. A key that is set on more than one line is an error, also when the values are equal or one of them is empty.
#      The earliest line that sets a key already set above it is reported, and the key is named only when it is
#      registered (SecretsFileStore.RejectRepeatedKey).
#   6. Lines are counted from 1 and every line counts, blank lines and comments too (SecretsFileEntry.Line).
#   7. A value that is missing or empty counts as missing (SecretsFileStore.Require).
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

cade_postgres_env_file() {
  if [ -n "${Cade__Storage__PostgresEnvFile:-}" ]; then
    printf '%s\n' "$Cade__Storage__PostgresEnvFile"
  elif [ -n "${XDG_CONFIG_HOME:-}" ]; then
    printf '%s\n' "$XDG_CONFIG_HOME/cade/postgres.env"
  else
    printf '%s\n' "${HOME:?neither XDG_CONFIG_HOME nor HOME is set}/.config/cade/postgres.env"
  fi
}

trim() {
  local text=$1
  text=${text#"${text%%[![:space:]]*}"}
  text=${text%"${text##*[![:space:]]}"}
  printf '%s' "$text"
}

# "# comment" and "" yes, "KEY=value" no. Expects a trimmed line.
is_skipped_line() {
  [ -z "$1" ] || [ "${1:0:1}" = '#' ] || [[ $1 != *=* ]]
}

# _secret_pairs <file>
# Prints each assignment of the file as its line number, a NUL, the key, a NUL, the value and a NUL, in file order.
# Every line counts, as File.ReadLines yields them, so the numbers match SecretsFileEntry.Line.
_secret_pairs() {
  local file=$1
  local line key value first=1 number=0
  local bom=$'\xEF\xBB\xBF'
  # The test after || keeps a last line that has no trailing newline, as File.ReadLines does.
  while IFS= read -r line || [ -n "$line" ]; do
    number=$((number + 1))
    if [ "$first" -eq 1 ]; then
      line=${line#"$bom"}
      first=0
    fi
    line=$(trim "$line")
    if is_skipped_line "$line"; then
      continue
    fi
    key=$(trim "${line%%=*}")
    value=$(trim "${line#*=}")
    if [ "${#value}" -ge 2 ] && [ "${value:0:1}" = '"' ] && [ "${value: -1}" = '"' ]; then
      value=${value:1:${#value}-2}
    fi
    printf '%s\0%s\0%s\0' "$number" "$key" "$value"
  done < "$file"
}

# repeated_secret_key <file> [<key>...]
# Returns 1 and prints nothing when no key repeats. Otherwise it returns 0 and prints the line where the earliest
# repeated key was first set and the earliest line that repeats it, as "<first> <repeat>". The key is added, as
# "<first> <repeat> <KEY>", only when it is one of the given keys, so a key that was not given is never printed.
repeated_secret_key() {
  local file=$1
  shift
  local number key value i given
  local seen_keys=() seen_lines=()
  while IFS= read -r -d '' number && IFS= read -r -d '' key && IFS= read -r -d '' value; do
    for i in "${!seen_keys[@]}"; do
      [ "${seen_keys[i]}" = "$key" ] || continue
      for given in "$@"; do
        if [ "$given" = "$key" ]; then
          printf '%s %s %s' "${seen_lines[i]}" "$number" "$key"
          return 0
        fi
      done
      printf '%s %s' "${seen_lines[i]}" "$number"
      return 0
    done
    seen_keys+=("$key")
    seen_lines+=("$number")
  done < <(_secret_pairs "$file")
  return 1
}

# read_secret <file> <key>
# Prints the value and returns 0. Returns 1 when the key is missing or its value is empty.
# Returns 3 and prints nothing when the key is set on more than one line.
read_secret() {
  local file=$1 wanted=$2
  local number key value result="" count=0
  while IFS= read -r -d '' number && IFS= read -r -d '' key && IFS= read -r -d '' value; do
    if [ "$key" = "$wanted" ]; then
      count=$((count + 1))
      result=$value
    fi
  done < <(_secret_pairs "$file")
  [ "$count" -le 1 ] || return 3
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
