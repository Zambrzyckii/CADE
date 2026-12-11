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

`harness/managed/hooks/block-push.sh` reads the hook input from stdin as JSON and uses the image's Node to
read `tool_input.command`. It starts Node as `/usr/bin/env -i /usr/local/bin/node`, which means an absolute
path and an empty environment. The image puts `/home/agent/.local/bin`, which `agent` can write, first on
`PATH`, and `agent` can also set `NODE_OPTIONS`. A fake `node` on `PATH` or a `--require` script would otherwise
make the hook read an empty command and exit 0. The hook exits 2 and writes
`git push is done by the orchestrator` to stderr when the command matches one of two shell patterns.

| Pattern | Matches |
|---|---|
| `*"git push"*` | `git push origin HEAD`, and the same text anywhere inside a longer command. |
| `*"git "*" push"*` | `git -C . push origin HEAD` and other forms with options between `git` and `push`. |

Any other command makes the script exit 0.

## Failure modes

- The hook fails open. If its input is not valid JSON or has no `tool_input.command`, the command is read as
  an empty string and the script exits 0.
- The patterns are text matches. A harmless command that contains the text `git push`, such as an `echo`, is
  blocked, and a push through a git alias that does not contain the text is not matched.
- Managed hooks run when Claude Code is started in `bypassPermissions` mode. In the stage 0 push probe the hook
  blocked `git push origin HEAD` and `git -C . push origin HEAD` before git ran, so the deny rule showed no message
  of its own. The deny rule does not cover `git -C . push`.

## Tests

`scripts/verify-sandbox-image.sh` runs twelve checks. Seven of them concern the managed settings and the hook.

| Check | Passes when |
|---|---|
| `managed settings read-only` | `/etc/claude-code/managed-settings.json` is a regular file and `agent` cannot write it. |
| `node not writable by agent` | `agent` cannot write `/usr/local/bin/node`, which the hook runs on, or the directory `/usr/local/bin`. |
| `hooks not writable by agent` | `agent` cannot write `/etc/claude-code/hooks/block-push.sh` or the directory `/etc/claude-code/hooks`. |
| `hook blocks git push` | The hook exits 2 for `git push origin HEAD`. |
| `hook blocks git -C push` | The hook exits 2 for `git -C . push origin HEAD`. |
| `hook allows git status` | The hook exits 0 for `git status`. |
| `hook ignores agent PATH and NODE_OPTIONS` | The hook exits 2 for `git push origin HEAD` after `agent` put a fake `node` that exits 0 in `/home/agent/.local/bin` and set `NODE_OPTIONS` to require a script that exits 0. |

The hook checks pipe the JSON that `hook_input` in `scripts/lib/docker.sh` builds into the hook inside the image. The
two writability checks guard the `env -i` defense. The hook cannot tell a real `node` from a replacement, so it is
only as safe as the files that `agent` cannot change. The other five checks are listed in
[Sandbox image](sandbox-image.md).

### What the documentation confirms and what the runs showed

The Claude Code documentation says managed settings cannot be overridden by project settings, that the two
`allowManaged*` keys lock hooks and permission rules further, and that deny rules apply in every permission
mode including `bypassPermissions`. It does not say whether hooks also run in `bypassPermissions`. The stage 0
push probe showed that they do.
