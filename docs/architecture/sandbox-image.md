# Sandbox image

## Purpose

The sandbox image `apss/sandbox:2.1.340` is the container image that Claude Code runs in. It holds the .NET 10
SDK, Node, git, the pinned Claude Code CLI and the managed settings, and it runs as the non-root user `agent`.

## How it works

`harness/image/Dockerfile` is built with `harness/` as the build context. The steps run in this order.

```mermaid
flowchart TD
    A["FROM dotnet/sdk:10.0-noble"] --> B["apt install curl, ca-certificates, xz-utils, git"]
    B --> C["Node from nodejs.org tarball, SHA-256 checked"]
    C --> D["remove user ubuntu, create user agent"]
    D --> E["COPY managed settings and hooks, fix modes"]
    E --> F["USER agent, install Claude Code 2.1.340"]
    F --> G["ENV, WORKDIR /workspace, LABEL"]
```

| Layer | What it does |
|---|---|
| Base | `mcr.microsoft.com/dotnet/sdk:10.0-noble`, which is Ubuntu 24.04 with the .NET 10 SDK. |
| Packages | `curl`, `ca-certificates`, `xz-utils` and `git` from apt, without recommended packages. The apt lists are deleted in the same layer. |
| Node | Node `26.12.1` from the nodejs.org tarball, unpacked into `/usr/local`. The build fails if the SHA-256 of the download differs from `NODE_SHA256`. The hook script in `harness/managed/hooks/block-push.sh` runs on this Node. |
| User | `userdel -r ubuntu`, then the group and user `agent` with `AGENT_UID` and `AGENT_GID`. If the group id already exists, the user joins that group instead of a new `agent` group being created. |
| Managed settings | `managed-settings.json` and the `hooks/` folder are copied to `/etc/claude-code/` as root. The settings file gets mode 0644 and the hook scripts mode 0755. |
| Claude Code | Installed as `agent` with the native installer, `bash -s 2.1.340`. The binary is in `/home/agent/.local/bin`, which is on `PATH`. |
| Runtime defaults | The working directory is `/workspace`. The image has the label `apss.role=sandbox-image`. |

### User and group ids

The base image already has the user `ubuntu` with uid 1000. The owner's uid is 1000 and gid is 1001, and `agent`
should have the same ids as the owner, who owns the bind-mounted workspace. The Dockerfile therefore removes
`ubuntu` and creates `agent` from the build arguments `AGENT_UID` and `AGENT_GID`. Their defaults in the
Dockerfile are 1000 and 1000, and `scripts/build-sandbox-image.sh` always passes `id -u` and `id -g` of the
user who builds. The image is therefore specific to the machine that built it, and another PC builds its own
copy. See [ADR 0015](../decisions/0015-sandbox-uid-from-build-arguments.md).

### Pins and environment

| Name | Value | Purpose |
|---|---|---|
| `CLAUDE_CODE_VERSION` | `2.1.340` | Version passed to the installer. It is also the image tag. |
| `NODE_VERSION` and `NODE_SHA256` | `26.12.1` and the checksum in the Dockerfile | Reproducible Node download. |
| `DISABLE_UPDATES` | `1` | Blocks every Claude Code update path, so the pinned version stays. |
| `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC` | `1` | Disables Claude Code's non-essential network traffic. |
| `DOTNET_CLI_TELEMETRY_OPTOUT` and `DOTNET_NOLOGO` | `1` | Silence .NET telemetry and the first-run banner. |

## Configuration

Build the image from the repository root.

```bash
scripts/build-sandbox-image.sh
```

The script resolves the repository root from its own path, so it runs from any directory. It needs a running
Docker daemon and network access to `mcr.microsoft.com`, `nodejs.org`, `claude.ai` and the Ubuntu package
mirrors. The tag `apss/sandbox:2.1.340` is fixed in the script. Changing the Claude Code version means changing
the version in every one of these places together.

| File | What holds the version |
|---|---|
| `harness/image/Dockerfile` | the default of the build argument `CLAUDE_CODE_VERSION` |
| `scripts/build-sandbox-image.sh` | the tag passed to `docker build` |
| `scripts/verify-sandbox-image.sh` | the image name and the expected prefix of the check `claude version` |
| `scripts/build-test-images.sh` | the `docker image inspect` check before the fake Claude image is built |
| `tests/Apss.Tests/FakeClaude/Dockerfile` | the `FROM` line |
| `tests/Apss.Tests/Sandbox/DockerSandboxRuntimeTests.cs` | the constant `SandboxImage` |
| `src/Apss.Worker/appsettings.json` | `Apss:Image` |

The pages under `docs/` that name the tag need the same change. `grep -rn 2.1.340` over the repository finds them and
also finds sample data that needs no change, such as `claude_code_version` in the fake agent's `.jsonl` files and in
the parser and record tests.

## Failure modes

| Symptom | Cause |
|---|---|
| The build stops in the Node layer with a checksum error | The downloaded tarball does not match `NODE_SHA256`. The build does not continue. |
| The build stops in the `userdel` layer | The base image no longer has the user `ubuntu`. |
| `docker run apss/sandbox:2.1.340` says the image is missing | The image was never built on this machine. Run every container of an `apss/*` image with `--pull=never`, because the `apss` namespace on Docker Hub belongs to someone else. |

## Tests

`scripts/verify-sandbox-image.sh` starts a short-lived container per check, with `--rm`, `--pull=never` and the
label `apss.role=probe`. It runs ten checks, prints `ok <check>` or `FAIL <check>: <got>` per check, and exits 1 if any check failed.

| Check | Passes when |
|---|---|
| `claude version` | `claude --version` starts with `2.1.340`. |
| `uid` and `gid` | `id -u` and `id -g` in the container equal the host's. |
| `node` | `node --version` is `v26.12.1`. |
| `dotnet` | `dotnet --version` starts with `10.`. |
| `managed settings read-only` | The settings file exists and `agent` cannot write it. |
| `hook blocks git push` | The hook exits 2 for `git push origin HEAD`. |
| `hook blocks git -C push` | The hook exits 2 for `git -C . push origin HEAD`. |
| `hook allows git status` | The hook exits 0 for `git status`. |
| `hook ignores agent PATH and NODE_OPTIONS` | The hook still exits 2 for `git push origin HEAD` when `agent` has put a fake `node` on `PATH` and set `NODE_OPTIONS`. |

## Decisions

- [ADR 0007. Rules and hooks as managed settings baked into the image](../decisions/0007-managed-settings-in-the-image.md)
- [ADR 0015. Sandbox user's uid and gid come from build arguments](../decisions/0015-sandbox-uid-from-build-arguments.md)
