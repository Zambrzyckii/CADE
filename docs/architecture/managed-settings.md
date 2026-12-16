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
    C -- "pattern matches" --> Y["Exit 2, blocked, message on stderr"]
    C -- "no match" --> Z["Exit 0, hook allows"]
```

| Key | Value | Effect |
|---|---|---|
| `permissions.deny` | `Bash(git push *)` | Denies a command that starts with `git push`. It does not match `git -C . push`. |
| `hooks.PreToolUse` | matcher `Bash`, command `/etc/claude-code/hooks/block-push.sh` | Runs the script before every Bash tool call. |
| `allowManagedHooksOnly` | `true` | According to the documentation, only managed hooks run, so a hook in the repository's `.claude/` is ignored. |
| `allowManagedPermissionRulesOnly` | `true` | According to the documentation, only managed permission rules apply, so the repository cannot add its own. |

### The hook

`harness/managed/hooks/block-push.sh` reads the command from the hook input in two steps. First,
`harness/managed/hooks/read-command.js` reads all of stdin, parses it as JSON and writes `tool_input.command` to
stdout. Before it writes, it replaces every tab, newline and carriage return with a space, squeezes repeated spaces
and trims the ends. Without this, `git` and `push` separated by a tab would match neither pattern. It exits 1 when
the input is not JSON, when there is no `tool_input.command`, when the command is not a string and when the command
is empty after trimming. Then the script matches the command against two shell patterns.

The script starts Node as `/usr/bin/env -i /usr/local/bin/node /etc/claude-code/hooks/read-command.js`, which means
an absolute path and an empty environment. The image puts `/home/agent/.local/bin`, which `agent` can write, first
on `PATH`, and `agent` can also set `NODE_OPTIONS`. A fake `node` on `PATH` or a `--require` script would otherwise
change what the hook reads. The script also sets `PATH=/usr/bin:/bin` for itself, and it runs no command by bare name,
only shell builtins and absolute paths. The reader does the whitespace work for that reason, because a
fake `tr` that prints nothing would otherwise turn every command into an empty one.

When the reader exits with any non-zero code, the script writes
`the push guard could not read the command, so it is blocked` to stderr and exits 2. A command that the reader could
not produce is not allowed. This holds as long as `agent` cannot change what the hook runs. The two writability
checks cover Node with `/usr/local/bin` and the two hook files with `/etc/claude-code/hooks`. The other programs the
hook runs, `/bin/sh` and `/usr/bin/env`, are owned by root in the image, and no check tests that.

The hook exits 2 and writes `git push is done by the orchestrator` to stderr when the command matches one of the two
patterns.

| Pattern | Matches |
|---|---|
| `*"git push"*` | `git push origin HEAD`, and the same text anywhere inside a longer command. |
| `*"git "*" push"*` | `git -C . push origin HEAD` and other forms with options between `git` and `push`. |

Any other command makes the script exit 0 through an explicit last branch of the `case`.

## Failure modes

- Input that is not JSON, a missing or non-string `tool_input.command`, an empty command and a command of only
  whitespace all exit 2. The hook blocks a tool call it cannot read, so a broken hook input stops the agent instead of
  letting a push through.
- The patterns are text matches. A harmless command that contains the text `git push`, such as an `echo`, is
  blocked, and a push through a git alias that does not contain the text is not matched.
- Managed hooks run when Claude Code is started in `bypassPermissions` mode. In the stage 0 push probe the hook
  blocked `git push origin HEAD` and `git -C . push origin HEAD` before git ran, so the deny rule showed no message
  of its own. The deny rule does not cover `git -C . push`.

## Tests

`scripts/verify-sandbox-image.sh` runs eighteen checks. Nine of them concern the managed settings and the hook.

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

The hook checks pipe the JSON that `hook_input` in `scripts/lib/push-hook.sh` builds into the hook inside the image. The
two writability checks cover Node with its directory and the two hook files with their directory. `/bin/sh` and
`/usr/bin/env` are owned by root in the image, which no check tests. The hook cannot tell a real `node` from a
replacement, so it is only as safe as the files that `agent` cannot change. The other five checks are listed in
[Sandbox image](sandbox-image.md).

### What the documentation confirms and what the runs showed

The Claude Code documentation says managed settings cannot be overridden by project settings, that the two
`allowManaged*` keys lock hooks and permission rules further, and that deny rules apply in every permission
mode including `bypassPermissions`. It does not say whether hooks also run in `bypassPermissions`. The stage 0
push probe showed that they do.
