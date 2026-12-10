# Setup

This page lists what the PC needs before APSS stage 0 can run, how the owner creates the two secrets, and how
to check everything with `scripts/preflight.sh`.

## What the PC needs

| Requirement | Check |
|---|---|
| Docker daemon and the compose plugin | `docker info` and `docker compose version` |
| .NET 10 SDK | `dotnet --list-sdks` lists a version that starts with `10.` |
| Global git identity | `git config --global user.name` and `git config --global user.email` are set |
| GitHub CLI login | `gh auth status` succeeds |
| 20 GB free disk | On the filesystem that holds the data root `~/.local/share/apss` (or `$XDG_DATA_HOME/apss`) |

## Secrets

APSS reads two secrets from `~/.config/apss/secrets.env` (or `$XDG_CONFIG_HOME/apss/secrets.env`).
`scripts/preflight.sh` opens the file and never prints a value. Do not paste a token into a chat, a command line or a commit. The decision is recorded in
[ADR 0017](../decisions/0017-xdg-paths-and-private-secrets-file.md).

1. Run `claude setup-token`. Store the token in the file as `CLAUDE_CODE_OAUTH_TOKEN=<token>`.
2. Create a fine-grained personal access token on GitHub. Limit it to the repository `Zambrzyckii/Claushh` and
   set the permissions Contents and Pull requests to read and write. The expiry is your choice, 90 days is
   suggested. Store the token in the same file as `APSS_GITHUB_TOKEN=<token>`.
3. Restrict the file with `chmod 600 ~/.config/apss/secrets.env`.

To create the file without a token passing through the shell, run `mkdir -p ~/.config/apss`, then
`install -m 600 /dev/null ~/.config/apss/secrets.env`, then open it in an editor and type the two lines.

## Preflight

Run the check from the repository root.

```bash
scripts/preflight.sh
```

It prints one line per check, in this order, and exits with 1 if any check failed. When the PC is ready the
output is this.

```
ok docker
ok docker compose
ok dotnet 10 sdk
ok git identity
ok gh auth
ok disk
ok secrets file
ok secrets keys
```

A failing check prints `FAIL <check>: <reason>`.

| Check | Passes when |
|---|---|
| `docker` | `docker info` exits 0 |
| `docker compose` | `docker compose version` exits 0 |
| `dotnet 10 sdk` | `dotnet --list-sdks` has a line that starts with `10.` |
| `git identity` | the global `user.name` and `user.email` are both non-empty |
| `gh auth` | `gh auth status` exits 0 |
| `disk` | at least 20 GB are free on the filesystem of the data root, measured on its nearest existing ancestor |
| `secrets file` | the file exists and its mode is `600` or `400` |
| `secrets keys` | the file has a non-empty `CLAUDE_CODE_OAUTH_TOKEN` line and a non-empty `APSS_GITHUB_TOKEN` line |

## Start the proxy

The sandbox network `apss-sandbox` has no route out and no address on the host, and the proxy `apss-proxy` is the only way through. Start
both from the repository root and then run the check.

```bash
docker compose -f deploy/compose.yaml up -d
scripts/check-egress.sh
```

The first start pulls `ubuntu/squid:7.2-26.04_stable` and the check pulls `curlimages/curl:8.24.0`. The check
waits up to 30 seconds for the proxy to answer, prints one line per probe and exits 1 unless the output is
this.

```
allowed https://api.anthropic.com
allowed https://registry.npmjs.org
blocked https://example.com
blocked https://example.com (no proxy)
blocked https://1.1.1.1 (no proxy)
blocked host bridge
```

Leave the proxy running, because later steps start their sandboxes on `apss-sandbox`. Stop it with
`docker compose -f deploy/compose.yaml stop`. Do not use `down -v`, which deletes the access log volume. What
the proxy allows and how to read its log is in [Egress proxy](../architecture/egress-proxy.md).
