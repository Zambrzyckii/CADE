# shellcheck shell=bash
# The sh programs that scripts/verify-sandbox-image.sh runs inside the image, one function per program. Source this file, never execute it.
# The sourcing script defines probe <command...>, which runs the command in the image under test.
# Each function returns the exit code of its program, so it passes to check_exit like a command.
# shellcheck disable=SC2016 # "$1", "$p" and "$v" must reach sh unexpanded, the container shell expands them

# file_is_read_only <path>
# The settings file must be a regular file, so a directory at its path fails the check.
# The path is a positional argument, so the script text holds no value that needs quoting.
file_is_read_only() {
  probe sh -c 'test -f "$1" && ! test -w "$1"' _ "$@"
}

# paths_are_read_only_with_dir <path...>
# A file can also be replaced by unlinking it, so its directory must not be writable either.
# Every path given must pass, and the first one that does not ends the loop with exit 1.
paths_are_read_only_with_dir() {
  probe sh -c 'for p in "$@"; do test -e "$p" && ! test -w "$p" && ! test -w "$(dirname "$p")" || exit 1; done' _ "$@"
}

# git_is_at_least <version>
# sort -V puts the lower version first, so the minimum comes first when git is at least that version.
git_is_at_least() {
  probe sh -c 'v=$(git --version | cut -d" " -f3); [ "$(printf "%s\n%s\n" "$1" "$v" | sort -V | head -n 1)" = "$1" ]' _ "$@"
}

# tmux_starts
# A tmux server starts on its own socket and stops again.
tmux_starts() {
  probe sh -c 'tmux -S /tmp/check.sock new-session -d && tmux -S /tmp/check.sock kill-server' _ "$@"
}

# has_command <name>
# The name is a command that sh in the image finds with command -v.
has_command() {
  probe sh -c 'command -v "$1" >/dev/null' _ "$@"
}
