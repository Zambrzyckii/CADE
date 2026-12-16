# shellcheck shell=bash
# Check helpers that print one line per check. Source this file, never execute it.
# The sourcing script uses "set -uo pipefail" without -e and ends with finish_checks.

# Written by check_fail (CHECKS_FAILED) and the capture functions (CHECK_OUTPUT, CHECK_CODE).
CHECKS_FAILED=0
CHECK_OUTPUT=""
CHECK_CODE=0

# Both capture functions set CHECK_OUTPUT (stdout and stderr, trailing newlines removed) and CHECK_CODE.
# They assign in the caller's shell, because a command substitution cannot hand back two values.
capture_command() {
  CHECK_OUTPUT=$("$@" 2>&1 </dev/null)
  CHECK_CODE=$?
}

# Process substitution instead of a pipe, so a command that exits before it reads its input
# cannot turn the exit code into 141 under pipefail.
capture_command_with_input() {
  local input=$1
  shift
  CHECK_OUTPUT=$("$@" 2>&1 < <(printf '%s' "$input"))
  CHECK_CODE=$?
}

check_pass() {
  echo "ok $1"
}

check_fail() {
  echo "FAIL $1: $2"
  CHECKS_FAILED=1
}

report_exit_code() {
  local name=$1 expected=$2
  if [ "$CHECK_CODE" -eq "$expected" ]; then
    check_pass "$name"
  else
    check_fail "$name" "exit $CHECK_CODE, expected $expected, output '$CHECK_OUTPUT'"
  fi
}

check_exit() {
  local name=$1 expected=$2
  shift 2
  capture_command "$@"
  report_exit_code "$name" "$expected"
}

check_exit_with_input() {
  local name=$1 expected=$2 input=$3
  shift 3
  capture_command_with_input "$input" "$@"
  report_exit_code "$name" "$expected"
}

check_command_succeeds() {
  local name=$1 failure_text=$2
  shift 2
  capture_command "$@"
  if [ "$CHECK_CODE" -eq 0 ]; then
    check_pass "$name"
  else
    check_fail "$name" "$failure_text"
  fi
}

check_equals() {
  local name=$1 expected=$2
  shift 2
  capture_command "$@"
  if [ "$CHECK_CODE" -eq 0 ] && [ "$CHECK_OUTPUT" = "$expected" ]; then
    check_pass "$name"
  else
    check_fail "$name" "exit $CHECK_CODE, output '$CHECK_OUTPUT'"
  fi
}

check_version() {
  local name=$1 version=$2
  shift 2
  capture_command "$@"
  # The version must be the whole output or be followed by a space, as in "2.1.340 (Claude Code)".
  # A bare prefix test would let 2.1.34 pass for 2.1.340.
  if [ "$CHECK_CODE" -eq 0 ] && { [[ $CHECK_OUTPUT == "$version" ]] || [[ $CHECK_OUTPUT == "$version "* ]]; }; then
    check_pass "$name"
  else
    check_fail "$name" "exit $CHECK_CODE, output '$CHECK_OUTPUT'"
  fi
}

check_prefix() {
  local name=$1 prefix=$2
  shift 2
  capture_command "$@"
  # The quotes make the prefix literal, so a prefix such as "10." is not read as a glob.
  if [ "$CHECK_CODE" -eq 0 ] && [[ $CHECK_OUTPUT == "$prefix"* ]]; then
    check_pass "$name"
  else
    check_fail "$name" "exit $CHECK_CODE, output '$CHECK_OUTPUT'"
  fi
}

finish_checks() {
  exit "$CHECKS_FAILED"
}
