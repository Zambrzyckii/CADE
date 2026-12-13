# Sandbox image

## Purpose

The sandbox image `cade/sandbox:2.1.340` is the container image that Claude Code runs in. It holds the .NET 10
SDK, Node, git, the pinned Claude Code CLI and the managed settings, and it runs as the non-root user `agent`.

## How it works

`harness/image/Dockerfile` is built with `harness/` as the build context. `harness/.dockerignore` excludes everything
except `managed/`, so the context holds only the files the Dockerfile copies. The steps run in this order.

```mermaid
flowchart TD
    A["FROM dotnet/sdk:10.0-noble"] --> A2["guard: version build arguments must be set"]
    A2 --> B["apt install curl, ca-certificates, xz-utils, git"]
    B --> C["Node from nodejs.org tarball, SHA-256 checked"]
    C --> D["remove user ubuntu, create user agent"]
    D --> E["COPY managed settings and hook with their modes"]
    E --> F["USER agent, install Claude Code 2.1.340"]
    F --> G["ENV, WORKDIR /workspace, LABEL"]
```

| Layer | What it does |
|---|---|
| Base | `mcr.microsoft.com/dotnet/sdk:10.0-noble`, which is Ubuntu 24.04 with the .NET 10 SDK. |
| Guard | A `RUN` that fails with `build this image with scripts/build-sandbox-image.sh` when `CLAUDE_CODE_VERSION`, `NODE_VERSION` or `NODE_SHA256` is empty. |
| Packages | `curl`, `ca-certificates`, `xz-utils` and `git` from apt, without recommended packages. The apt lists are deleted in the same layer. |
| Node | Node `26.12.1` from the nodejs.org tarball, unpacked into `/usr/local` as root with `tar --no-same-owner`, so everything under `/usr/local` belongs to root and `agent` cannot replace Node. The build fails if the SHA-256 of the download differs from `NODE_SHA256`. The hook in `harness/managed/hooks/block-push.sh` runs `harness/managed/hooks/read-command.js` on this Node. |
| User | `userdel -r ubuntu`, then the group and user `agent` with `AGENT_UID` and `AGENT_GID`. If the group id already exists, the user joins that group instead of a new `agent` group being created. |
| Managed settings | `managed-settings.json`, `hooks/block-push.sh` and `hooks/read-command.js` are copied to `/etc/claude-code/` as root, with `COPY --chmod`. A `RUN mkdir -p /etc/claude-code/hooks` comes first, because `COPY --chmod` also applies its mode to a directory that the copy creates, and a directory with mode 0644 cannot be entered. The settings file and `read-command.js` get mode 0644 and the hook script mode 0755. |
| Claude Code | Installed as `agent` with the native installer, `bash -s 2.1.340`. The binary is in `/home/agent/.local/bin`, which is on `PATH`. |
| Runtime defaults | The working directory is `/workspace`. The image has the label `cade.role=sandbox-image`. |

### User and group ids

The base image already has the user `ubuntu` with uid 1000. The owner's uid is 1000 and gid is 1001, and `agent`
should have the same ids as the owner, who owns the bind-mounted workspace. The Dockerfile therefore removes
`ubuntu` and creates `agent` from the build arguments `AGENT_UID` and `AGENT_GID`. Their defaults in the
Dockerfile are 1000 and 1000, and `scripts/build-sandbox-image.sh` always passes `id -u` and `id -g` of the
user who builds. The image is therefore specific to the machine that built it, and another PC builds its own
copy.

### Pins and environment

| Name | Value | Purpose |
|---|---|---|
| `CLAUDE_CODE_VERSION` | `2.1.340` | Version passed to the installer. It is also the image tag. |
| `NODE_VERSION` and `NODE_SHA256` | `26.12.1` and its checksum, both in `deploy/cade.env` | Reproducible Node download. |
| `DISABLE_UPDATES` | `1` | Blocks every Claude Code update path, so the pinned version stays. |
| `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC` | `1` | Disables Claude Code's non-essential network traffic. |
| `DOTNET_CLI_TELEMETRY_OPTOUT` and `DOTNET_NOLOGO` | `1` | Silence .NET telemetry and the first-run banner. |

## Configuration

Build the image from the repository root.

```bash
scripts/build-sandbox-image.sh
```

The script resolves the repository root from its own path, so it runs from any directory. It takes no arguments and
exits with code 2 and a usage line on stderr when given one. It needs a running Docker daemon and network access to
`mcr.microsoft.com`, `nodejs.org`, `claude.ai` and the Ubuntu package mirrors.

### Shared values

`deploy/cade.env` is the one source of the version pins, the image names and the network names. It holds `KEY=value`
lines only. The scripts read it through `load_shared_values` in `scripts/lib/common.sh`, which sources the file and
stops with an error that names any key left empty. The build script tags the image
`$SANDBOX_IMAGE_NAME:$CLAUDE_CODE_VERSION` and passes these build arguments to `docker build`.

| Build argument | Value |
|---|---|
| `AGENT_UID` and `AGENT_GID` | `id -u` and `id -g` of the user who builds |
| `CLAUDE_CODE_VERSION`, `NODE_VERSION`, `NODE_SHA256` | the same keys in `deploy/cade.env` |

The three version arguments have no default in the Dockerfile. A build without them stops in the guard layer. The
guard checks only that the three values are not empty, so the build script is what takes them from `deploy/cade.env`.

Changing a shared value, such as the Claude Code version, means changing it in `deploy/cade.env` and in the copies
below. `SharedValuesTests` fails when a copy it checks drifts from the file.

| Copy | Checked by `SharedValuesTests` |
|---|---|
| `src/Cade.Worker/appsettings.json`, `Cade:Sandbox:Image` | yes, it must equal `SANDBOX_IMAGE_NAME:CLAUDE_CODE_VERSION` |
| `src/Cade.Worker/appsettings.json`, `Cade:Docker:ProxyUrl` | yes, against `PROXY_URL` |
| `tests/Cade.Tests/Support/TestImages.cs` | yes, `Sandbox`, `FakeClaude`, `Alpine` and `Curl` |
| `src/Cade.Worker/appsettings.json`, `Cade:Docker:ProxyContainer` | yes, against `PROXY_CONTAINER` |
| `tests/Cade.Tests/Support/DockerTestEnvironment.cs`, `ProxyContainer` | yes, against `PROXY_CONTAINER` |
| `deploy/compose.yaml`, the `container_name` of the proxy | yes, against `PROXY_CONTAINER` |
| `scripts/lib/docker.sh`, the options of the probe network | yes, `RUN_NETWORK_ROLE` and `ROLE_LABEL` against `DockerRunNetworks.Role` and `DockerContainerFactory.RoleLabel` |
| `deploy/compose.yaml`, the image of `cade-postgres` | yes, against `POSTGRES_IMAGE` |

The pages under `docs/` that name the tag need the same change. `grep -rn 2.1.340` over the repository finds them and
also finds sample data that needs no change, such as `claude_code_version` in the fake agent's `.jsonl` files and in
the parser and record tests.

## Failure modes

| Symptom | Cause |
|---|---|
| The build stops in the first `RUN` and prints `build this image with scripts/build-sandbox-image.sh` | The Dockerfile was built directly, so a version build argument is empty. |
| The build stops in the Node layer with a checksum error | The downloaded tarball does not match `NODE_SHA256`. The build does not continue. |
| The build stops in the `userdel` layer | The base image no longer has the user `ubuntu`. |
| `docker run cade/sandbox:2.1.340` says the image is missing | The image was never built on this machine. Run every container of a `cade/*` image with `--pull=never`, because the `cade` namespace on Docker Hub belongs to someone else. |

## Tests

`scripts/verify-sandbox-image.sh [image]` checks an image, by default `$SANDBOX_IMAGE_NAME:$CLAUDE_CODE_VERSION` from
`deploy/cade.env`. It takes at most one argument and exits with code 2 and a usage line on stderr for more. It starts a
short-lived container per check through `run_probe_container` in `scripts/lib/docker.sh`, with `--rm`, `--pull=never` and
the label `cade.role=probe`. The check functions are in `scripts/lib/checks.sh`. The script runs fourteen checks in the order
below, prints `ok <check>` or `FAIL <check>: <detail>` per check, and exits 1 if any check failed. The detail of a failed
check holds the exit code and the output of the container. With an image that does not exist, every line is a `FAIL`
with exit 125.

| Check | Passes when |
|---|---|
| `claude version` | `claude --version` is `CLAUDE_CODE_VERSION` from `deploy/cade.env`, alone or followed by a space and more text. |
| `uid` and `gid` | `id -u` and `id -g` in the container equal the host's. |
| `node` | `node --version` is `v` followed by `NODE_VERSION` from `deploy/cade.env`. |
| `dotnet` | `dotnet --version` starts with `10.`. |
| `managed settings read-only` | The settings file is a regular file and `agent` cannot write it. |
| `node not writable by agent` | `/usr/local/bin/node` exists and neither it nor `/usr/local/bin` is writable by `agent`. The push hook runs on this Node. |
| `hooks not writable by agent` | `/etc/claude-code/hooks/block-push.sh` and `/etc/claude-code/hooks/read-command.js` exist, and neither they nor `/etc/claude-code/hooks` are writable by `agent`. |
| `hook blocks git push` | The hook exits 2 for `git push origin HEAD`. |
| `hook blocks git -C push` | The hook exits 2 for `git -C . push origin HEAD`. |
| `hook allows git status` | The hook exits 0 for `git status`. |
| `hook blocks git push split by a tab` | The hook exits 2 for `git`, a tab and `push origin HEAD`. |
| `hook blocks unreadable input` | The hook exits 2 when its input is `not json`. |
| `hook ignores agent PATH and NODE_OPTIONS` | The hook still exits 2 for `git push origin HEAD` when `agent` has put fakes of `node`, `tr` and `env` that print nothing in `/home/agent/.local/bin`, which is first on `PATH`, and set `NODE_OPTIONS`. |
