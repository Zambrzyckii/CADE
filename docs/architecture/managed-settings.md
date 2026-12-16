# Managed settings

## Purpose

The managed settings are the permission rules and hooks that every sandbox gets. They are baked into the
sandbox image, so the agent cannot weaken them by editing the repository it works on.

## How it works

`harness/managed/managed-settings.json` is copied to `/etc/claude-code/managed-settings.json`, which Claude
Code reads as managed settings. The file is owned by root with mode 0644, so `agent` can read it and cannot
write it. Two independent mechanisms stop `git push`, and both are on purpose.

```mermaid
flowchart TD
    A["Agent runs a Bash command"] --> B["Deny rule Bash(git push *)"]
    A --> C["PreToolUse hook block-push.sh"]
    B -- matches --> X["Blocked by permissions"]
    C -- "command unreadable" --> W["Exit 2, blocked, message on stderr"]
    C -- "reads a push" --> Y["Exit 2, blocked, message on stderr"]
    C -- "reads no push" --> Z["Exit 0, hook allows"]
```

| Key | Value | Effect |
|---|---|---|
| `permissions.deny` | `Bash(git push *)` | Denies a command that starts with `git push`. It does not match `git -C . push`. |
| `hooks.PreToolUse` | matcher `Bash`, command `/etc/claude-code/hooks/block-push.sh` | Runs the script before every Bash tool call. |
| `allowManagedHooksOnly` | `true` | According to the documentation, only managed hooks run, so a hook in the repository's `.claude/` is ignored. |
| `allowManagedPermissionRulesOnly` | `true` | According to the documentation, only managed permission rules apply, so the repository cannot add its own. |

### The hook

`harness/managed/hooks/block-push.sh` only runs `harness/managed/hooks/read-command.js` on the hook input and maps
its exit code. The reader reads all of stdin, parses it as JSON and takes `tool_input.command`. It exits 1 when the
input is not JSON, when there is no `tool_input.command`, when the command is not a string and when the command is
empty or only whitespace. Otherwise it decides, exits 2 for a command that would run `git push` and 0 for any
other. Neither file prints anything on stdout.

| Reader exit code | What the script does |
|---|---|
| 0 | Exits 0, and the call runs. |
| 2 | Writes `git push is done by the orchestrator` to stderr and exits 2. |
| Any other | Writes `the push guard could not read the command, so it is blocked` to stderr and exits 2. |

The script starts Node as `/usr/bin/env -i /usr/local/bin/node /etc/claude-code/hooks/read-command.js`, which means
an absolute path and an empty environment. The image puts `/home/agent/.local/bin`, which `agent` can write, first
on `PATH`, and `agent` can also set `NODE_OPTIONS`. A fake `node` on `PATH` or a `--require` script would otherwise
change what the hook reads. The script also sets `PATH=/usr/bin:/bin` for itself, and it runs no command by bare name,
only shell builtins and absolute paths. The reader does all of the reading for that reason, because a
fake `tr` that prints nothing would otherwise turn every command into an empty one.

A command that the reader could not read is not allowed. This holds as long as `agent` cannot change what the hook
runs. The two writability checks cover Node with `/usr/local/bin` and the two hook files with
`/etc/claude-code/hooks`. The other programs the hook runs, `/bin/sh` and `/usr/bin/env`, are owned by root in the
image, and no check tests that.

### How the reader decides

The reader decides in two steps. Either one finding a push is enough.

1. The floor. A copy of the command gets every tab, newline and carriage return replaced by a space and repeated
   spaces squeezed. When the copy holds the text `git push`, the reader exits 2. This blocks everything the old
   pattern `*"git push"*` blocked, including the text in a comment, a heredoc body or a quoted argument.
2. The word scan. The reader splits the raw command into shell words the way bash does, in one pass that keeps
   track of quotes, and exits 2 when a word that names git is followed by a subcommand that pushes.

| Shell feature | How the word scan reads it |
|---|---|
| Quotes and backslashes | `'...'`, `"..."`, `$'...'` with its escapes such as `\x73` and `\160`, `$"..."` and a backslash outside quotes are removed as bash removes them, so `git "push"`, `git pu\sh` and `git $'push'` read as `git push`. Inside `"..."` a backslash escapes only `$`, a backquote, `"`, `\` and a newline. A quoted newline stays inside its word. |
| Line continuation | A backslash before a newline joins the two lines, outside single quotes and comments. |
| Commands | A newline, `;`, `&`, `&&`, `\|\|`, `\|`, `(` and `)` end a command. A redirection such as `2>/dev/null` and its target are not words of the command. |
| Comments | A `#` that starts a word starts a comment up to the newline, and quotes inside it are plain text. |
| Heredocs | The unquoted newline after `<<` or `<<-` starts the body, which ends at the line that equals the tag, with leading tabs ignored for `<<-`. Inside `$( )` a line that starts with the tag, such as `EOF)`, also ends it. `<<<` is a here-string and opens no body. A body is read three ways, line by line, as a script for `bash <<EOF`, and with an unquoted tag as bash expands it for `cat <<EOF`. |
| Brace expansion | Unquoted `{a,b}` and `{a..z}` expand into words, nested ones included, so `{git,push}` and `pu{s,}h` are found. |
| Parameter expansion and extglob | `${...}` is one expansion up to its matching `}`. Its operand, such as `git "push"` in `${x:-git "push"}`, is read as commands. An unquoted `@`, `!`, `?`, `*` or `+` directly before `(` starts an extglob group that stays in its word, so `/usr/bin/@(git)` is one word. Quotes, escapes and expansions inside the group read as in any word, so `@("git")` is `@(git)`. The inside of `!(...)` is read again as commands, because bash without extglob runs it as a subshell. |
| Nested commands | `$( )`, backquotes, `<( )` and `>( )` are read as commands. A quoted word that holds whitespace, `{`, `$` or a backquote, the words after `eval` and the words of the whole command joined with spaces are read again as commands. That finds the push in `bash -c 'git "push"'`, `eval git '"push"'` and `printf 'git "push"' \| sh`. |

The word scan counts git and a push as follows.

- Every word is checked, not only the first, so an assignment, `env`, `sudo` or `xargs` before git hides nothing.
- A word whose last path segment is `git`, such as `/usr/bin/git` or `\git`, counts as git. A segment
  `git-<name>`, such as `/usr/lib/git-core/git-push`, counts as git followed by `<name>`, because git runs its
  builtins by that name. The segment is also read with its expansions left out, so `${x}git` counts, and with every
  extglob group replaced by each of its alternatives, and by nothing for `?(` and `*(`, so `/usr/bin/@(git)` and
  `/usr/bin/git?(x)` count.
- Three more forms fail closed. git directly followed by an expansion, such as `git${IFS}push`, counts as git and a
  push. A `${...}` at the end of the name whose operand reads as git, such as `${x:-git}`, `${x:-"g"it}` or
  `${x/a/git}`, counts as git. Followed by `-<name>`, as in `${x:-git}-push`, it counts as git followed by `<name>`.
  `${x:-.git}` and `"${SRC:-$HOME/git}/"` do not count. A glob with at least two plain characters that could name
  git or a `git-<name>` program that pushes, such as `/usr/bin/gi?`, counts as that name.
- After git the reader skips git's global options. `-C`, `-c`, `--git-dir`, `--work-tree`, `--namespace`,
  `--config-env`, `--attr-source` and `--shallow-file` also skip the next word. git's options that take no operand,
  such as `-p` and `--no-pager`, are read without one, so `git -p x push` runs and `git -p push` is blocked. Any
  other option without an `=` is read both ways, with and without an operand word.
- The subcommand pushes when it is `push`, `send-pack` or `http-push`. It pushes when it is `subtree` or `lfs` and a
  later word is `push` or the next word would still change. It also counts as a push when the shell would still
  change it, through a `$`, a backquote, an unquoted `*`, `?`, `[` or `{` or an extglob group, as in `git $sub`,
  `git pu?h` or `git @(push)`.
- So `git stash push`, `git log push.log`, `git help push` and `git log && cat push.log` run.

The reader exits 1 when the command itself has an unbalanced quote, or a `$(`, `${`, extglob group or backquote that
never closes, and when it holds a NUL character. It also exits 1 past one of its caps, which keep a crafted command
from running the hook for long. The caps are twelve levels of quotes, substitutions, `${...}`, extglob groups or
braces inside each other, 100000 words from the braces or extglob groups of one word, and a work budget that the
slowest input measured spends in under a second.

## Failure modes

- Input that is not JSON, a missing or non-string `tool_input.command`, an empty command and a command of only
  whitespace all exit 2. The hook blocks a tool call it cannot read, so a broken hook input stops the agent instead of
  letting a push through.
- An unbalanced quote, a `$(`, `${`, extglob group or backquote that never closes, a NUL character and a command past
  one of the reader's caps also exit 2 with the message that the command could not be read. Only the command itself
  fails this way. A heredoc body or a word that is read again never does, so `git commit -m "don't stop"` runs.
- The hook keeps the substring floor on the folded text and otherwise decides on shell words. The floor is a text
  match, so a harmless command that contains the text `git push`, such as an `echo`, is blocked. The word scan
  fails closed on anything the shell would still change in the subcommand, so a quoted string that names git
  before a variable, such as `echo "git $x"`, is blocked too. So is a `${...}` default that names git before
  such a word, such as `cp -r "${repo:-git}" "$dest"`, `{}` after the word git, as in
  `find . -exec grep -l git {} +`, and any word that spells `git-push`, such as `man git-push`.
- The hook is a tripwire. The boundary is that no GitHub credential exists in the sandbox. Out of the hook's reach
  are a push spelled through a variable or an expansion it cannot see, such as `$cmd push`, `g${x}t push` or
  `${x:-gi}t push`, a push assembled at run time, such as `echo push | xargs git`, a script file, an alias, either a
  shell alias or `git -c alias.x=push`, git's remote helpers spoken to directly, git copied or linked under another
  name, a glob with fewer than two plain characters that names git, such as `g??` or `*`, an extglob group that
  names git only by repeating or through `!(...)`, such as `*(g|i|t)`, and a program's own splitting of its
  arguments, such as `env -S'git "push"'`.
- Managed hooks run when Claude Code is started in `bypassPermissions` mode. In the stage 0 push probe the hook
  blocked `git push origin HEAD` and `git -C . push origin HEAD` before git ran, so the deny rule showed no message
  of its own. The deny rule does not cover `git -C . push`.

## Tests

`scripts/verify-sandbox-image.sh` runs thirty checks. Twenty-one of them concern the managed settings and the hook.

| Check | Passes when |
|---|---|
| `managed settings read-only` | `/etc/claude-code/managed-settings.json` is a regular file and `agent` cannot write it. |
| `node not writable by agent` | `agent` cannot write `/usr/local/bin/node`, which the hook runs on, or the directory `/usr/local/bin`. |
| `hooks not writable by agent` | `agent` cannot write `/etc/claude-code/hooks/block-push.sh`, `/etc/claude-code/hooks/read-command.js` or the directory `/etc/claude-code/hooks`. |
| `hook blocks git push` | The hook exits 2 for `git push origin HEAD`. |
| `hook blocks git -C push` | The hook exits 2 for `git -C . push origin HEAD`. |
| `hook allows git status` | The hook exits 0 for `git status`. |
| `hook blocks git push split by a tab` | The hook exits 2 for `git`, a tab and `push origin HEAD`. |
| `hook blocks unreadable input` | The hook exits 2 when its input is `not json`. |
| `hook ignores agent PATH and NODE_OPTIONS` | The hook exits 2 for `git push origin HEAD` after `agent` put fakes of `node`, `tr` and `env` in `/home/agent/.local/bin`, each reading stdin and printing nothing, and set `NODE_OPTIONS` to require a script that exits 0. |
| `hook blocks git push in double quotes` | The hook exits 2 for `git "push" origin HEAD`. |
| `hook blocks git push with a backslash` | The hook exits 2 for `git pu\sh origin HEAD`. |
| `hook blocks git push in ANSI-C quotes` | The hook exits 2 for `git $'push' origin HEAD`. |
| `hook blocks git push after an assignment` | The hook exits 2 for `FOO=1 git push origin HEAD`. |
| `hook blocks git push after env` | The hook exits 2 for `env git push origin HEAD`. |
| `hook blocks git push in bash -c` | The hook exits 2 for `bash -c "git push origin HEAD"`. |
| `hook blocks git push on a second line` | The hook exits 2 for `true`, a newline and `git push origin HEAD`. |
| `hook blocks git --git-dir push` | The hook exits 2 for `git --git-dir .git push origin HEAD`. |
| `hook blocks git push after a here-string` | The hook exits 2 for `cat <<< "EOF"`, a newline and `git -C . push origin HEAD`, which shows that a here-string opens no heredoc body. |
| `hook allows git log then cat push.log` | The hook exits 0 for `git log && cat push.log`. |
| `hook allows a heredoc holding don't` | The hook exits 0 for `cat <<EOF`, a newline, `don't stop`, a newline and `EOF`. |
| `hook allows a comment holding it's` | The hook exits 0 for `git status # it's fine`. |

The hook checks pipe the JSON that `hook_input` in `scripts/lib/push-hook.sh` builds into the hook inside the image. The
two writability checks cover Node with its directory and the two hook files with their directory. `/bin/sh` and
`/usr/bin/env` are owned by root in the image, which no check tests. The hook cannot tell a real `node` from a
replacement, so it is only as safe as the files that `agent` cannot change. The other nine checks are listed in
[Sandbox image](sandbox-image.md).

`tests/Cade.Tests/Shared/PushHookReaderTests.cs` runs `read-command.js` with `node` on the host, without Docker,
once for each of its 298 rows, with the row's hook input JSON on stdin, and asserts each exit code. A row expects
exactly 0, 1 or 2, except a few commands past the reader's caps, which expect any code other than 0. The reader runs
without `block-push.sh`, so input it cannot read gives 1, which the hook turns into 2. The rows hold the inputs of the
hook checks above, the bypass classes the reader was fixed for, such as `${x:-git} push`, `/usr/bin/@(git) "push"`
and `/usr/bin/git?(x) "push"`, and the accepted over-blocks.

### What the documentation confirms and what the runs showed

The Claude Code documentation says managed settings cannot be overridden by project settings, that the two
`allowManaged*` keys lock hooks and permission rules further, and that deny rules apply in every permission
mode including `bypassPermissions`. It does not say whether hooks also run in `bypassPermissions`. The stage 0
push probe showed that they do.
