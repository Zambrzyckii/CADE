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
  of its own ([Stage 0 findings](../findings/stage-0.md)). The deny rule does not cover `git -C . push`.

## Tests

`scripts/verify-sandbox-image.sh` pipes JSON into the hook inside the image for `git push origin HEAD`,
`git -C . push origin HEAD` and `git status`, and expects exit codes 2, 2 and 0. A fourth hook check, named
`hook ignores agent PATH and NODE_OPTIONS`, puts a fake `node` that exits 0 in `/home/agent/.local/bin`, sets
`NODE_OPTIONS` to require a script that exits 0, pipes `git push origin HEAD` into the hook and expects exit
code 2. A separate check confirms that `agent` cannot write the settings file. The script has ten checks in
total, and the five others are listed in [Sandbox image](sandbox-image.md).

### What the documentation confirms and what the runs showed

The Claude Code documentation says managed settings cannot be overridden by project settings, that the two
`allowManaged*` keys lock hooks and permission rules further, and that deny rules apply in every permission
mode including `bypassPermissions`. It does not say whether hooks also run in `bypassPermissions`. The stage 0
push probe showed that they do, as recorded in [Stage 0 findings](../findings/stage-0.md).

## Decisions

- [ADR 0007. Rules and hooks as managed settings baked into the image](../decisions/0007-managed-settings-in-the-image.md)
