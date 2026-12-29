# Sandbox image

## Purpose

The sandbox image `cade/sandbox:2.1.356` is the container image that Claude Code runs in. It holds the .NET 10
SDK, Node, git 2.45 or later, tmux 3.8a, the pager `less`, the pinned Claude Code CLI and the managed settings, and it runs as the non-root
user `agent`.

The image carries tmux and a newer git because the tests of a target project run in it. The backend tests of Claushh
create repositories with `--ref-format=reftable`, which needs git 2.45 or later, and start tmux servers, which need
tmux 3.7 or later. Ubuntu 26.04 ships git 2.53 and tmux 3.6a, so git comes from the archive and tmux is built from source.

## How it works

`harness/image/Dockerfile` has three stages. `tmux` and `tools` start from `mcr.microsoft.com/dotnet/sdk:10.0-resolute`,
and the final stage starts from `tools`. It is built with `harness/` as the build context. `harness/.dockerignore`
excludes everything except `managed/`, so the context holds only the files the Dockerfile copies. The `tmux` stage builds
tmux and the stage `tools` copies the binary. The steps run in this order.

```mermaid
flowchart TD
    T1["stage tmux: FROM dotnet/sdk:10.0-resolute"] --> T2["apt install build packages"]
    T2 --> T3["tmux tarball from GitHub, SHA-256 checked, configure, make install"]
    A["stage tools: FROM dotnet/sdk:10.0-resolute"] --> A2["guard: Node build arguments must be set"]
    A2 --> B["apt install curl, ca-certificates, xz-utils, git, less, libevent-core, libtinfo6"]
    B --> C["Node from nodejs.org tarball, SHA-256 checked"]
    T3 -->|COPY --from=tmux| C2["tmux binary in /usr/local/bin"]
    C --> C2
    C2 --> C3["final stage: FROM tools, guard: Claude Code version must be set"]
    C3 --> D["remove user ubuntu if present, create user agent"]
    D --> E["COPY managed settings and hook with their modes"]
    E --> F["USER agent, install Claude Code 2.1.356"]
    F --> G["ENV, WORKDIR /workspace, LABEL"]
```

| Layer | What it does |
|---|---|
| Base | `mcr.microsoft.com/dotnet/sdk:10.0-resolute` for the stages `tmux` and `tools`, which is Ubuntu 26.04 with the .NET 10 SDK. |
| tmux stage | Installs `build-essential`, `bison`, `pkg-config`, `libevent-dev`, `libncurses-dev`, `curl` and `ca-certificates`, downloads the tmux 3.8a tarball, checks it against `TMUX_SHA256` with `sha256sum -c`, then runs `./configure --prefix=/usr/local`, `make` and `make install`. `bison` is there only because tmux's `configure` requires a yacc, although the tarball already holds the generated parser. None of these build packages reach the final image. The stage has its own guard for `TMUX_VERSION` and `TMUX_SHA256`. |
| Guard | A `RUN` that fails with `build this image with scripts/build-sandbox-image.sh` when a version build argument is empty. The stage `tools` checks `NODE_VERSION` and `NODE_SHA256`, the final stage checks `CLAUDE_CODE_VERSION`. |
| Packages | `curl`, `ca-certificates`, `xz-utils`, `git` and `less` from apt, without recommended packages, plus `libevent-core-2.1-7t64` and `libtinfo6`, the packages of the two libraries that `ldd` shows for the tmux binary besides libc. `ldd` also lists `libm` and `libresolv`, and the package of libc provides both. The apt lists are deleted in the same layer. `git` is 2.53 from the Ubuntu 26.04 archive. `less` is there because terminal tests of target projects, such as the alternate-screen cases of Claushh, start it and fail with `less: not found` without it. |
| Node | Node `26.12.1` from the nodejs.org tarball, unpacked into `/usr/local` as root with `tar --no-same-owner`, so everything under `/usr/local` belongs to root and `agent` cannot replace Node. The build fails if the SHA-256 of the download differs from `NODE_SHA256`. The hook in `harness/managed/hooks/block-push.sh` runs `harness/managed/hooks/read-command.js` on this Node. |
| tmux | `COPY --from=tmux /usr/local/bin/tmux /usr/local/bin/tmux`, so the binary belongs to root and `agent` cannot replace it. |
| User | `userdel -r ubuntu` when that user exists, then the group and user `agent` with `AGENT_UID` and `AGENT_GID`. If the group id already exists, the user joins that group instead of a new `agent` group being created. |
| Managed settings | `managed-settings.json`, `hooks/block-push.sh` and `hooks/read-command.js` are copied to `/etc/claude-code/` as root, with `COPY --chmod`. A `RUN mkdir -p /etc/claude-code/hooks` comes first, because `COPY --chmod` also applies its mode to a directory that the copy creates, and a directory with mode 0644 cannot be entered. The settings file and `read-command.js` get mode 0644 and the hook script mode 0755. |
| Claude Code | Installed as `agent` with the native installer, `bash -s 2.1.356`. The binary is in `/home/agent/.local/bin`, which is on `PATH`. |
| Runtime defaults | The working directory is `/workspace`. The image has the label `cade.role=sandbox-image`. |

### User and group ids

The base image already has the user `ubuntu` with uid 1000. The owner's uid is 1000 and gid is 1001, and `agent`
should have the same ids as the owner, who owns the bind-mounted workspace. The Dockerfile therefore removes
`ubuntu` and creates `agent` from the build arguments `AGENT_UID` and `AGENT_GID`. Their defaults in the
Dockerfile are 1000 and 1000, and `scripts/build-sandbox-image.sh` always passes `id -u` and `id -g` of the
user who builds. The image is therefore specific to the machine that built it, and another PC builds its own
copy. The stage `tools` holds no user of CADE, so it is the same on every machine.

### The published tools

Compiling tmux is the slowest step of the build, and the tools change rarely. The pipeline therefore publishes the stage
`tools` as the public image `ghcr.io/zambrzyckii/cade-sandbox-tools` and pulls it in later runs. It holds the .NET SDK,
Node, tmux, git and `less`. Claude Code, the managed settings, the push hook and the user `agent` belong to the final
stage, so they are never published.

| Script | What it does |
|---|---|
| `scripts/lib/sandbox-tools.sh` | `sandbox_tools_image` names the image. The tag is the start of a SHA-256 over the Dockerfile, the four pins of Node and tmux and the digest of the base image, so a change of any of them names another image. |
| `scripts/find-sandbox-tools.sh` | Prints the name when the registry has the image. Otherwise it prints nothing on stdout and says why on stderr. |
| `scripts/build-sandbox-image.sh` | With `SANDBOX_TOOLS_IMAGE` set, it passes `--build-context tools=docker-image://<name>`, which replaces the stage `tools` with that image. Without it, it builds every stage. |
| `scripts/publish-sandbox-tools.sh` | Builds the stage `tools` and pushes it. It needs a Docker client that is signed in to `ghcr.io`. |

Only the pipeline sets `SANDBOX_TOOLS_IMAGE`. A build by hand makes every stage itself and needs nothing from `ghcr.io`.

### Pins and environment

| Name | Value | Purpose |
|---|---|---|
| `CLAUDE_CODE_VERSION` | `2.1.356` | Version passed to the installer. It is also the image tag. |
| `NODE_VERSION` and `NODE_SHA256` | `26.12.1` and its checksum, both in `deploy/cade.env` | Reproducible Node download. |
| `TMUX_VERSION` and `TMUX_SHA256` | `3.8a` and its checksum, both in `deploy/cade.env` | Reproducible tmux source download. |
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
`mcr.microsoft.com`, `nodejs.org`, `github.com`, `claude.ai` and the Ubuntu package mirrors. The tmux tarball is requested from
`github.com`, and GitHub redirects the release asset to its own download host, so that host must be reachable too.

### Shared values

`deploy/cade.env` is the one source of the version pins, the image names and the network names. It holds `KEY=value`
lines only. The scripts read it through `load_shared_values` in `scripts/lib/shared-values.sh`, which reads the file line by
line and exports every key it holds, so the file itself is the list of keys. It skips lines of only whitespace, splits
each line at the first `=` and strips one pair of double quotes around the value. It stops with an error that names
the key when a value is empty, and with one that names the line number when a line has no `=`. The build script tags
the image `$SANDBOX_IMAGE_NAME:$CLAUDE_CODE_VERSION` and passes these build arguments to `docker build`.

| Build argument | Value |
|---|---|
| `AGENT_UID` and `AGENT_GID` | `id -u` and `id -g` of the user who builds |
| `CLAUDE_CODE_VERSION`, `NODE_VERSION`, `NODE_SHA256`, `TMUX_VERSION`, `TMUX_SHA256` | the same keys in `deploy/cade.env` |

The version arguments have no default in the Dockerfile. A build without them stops in a guard layer. The guards check
only that the values are not empty, so the build script is what takes them from `deploy/cade.env`.

Changing a shared value, such as the Claude Code version, means changing it in `deploy/cade.env` and in the copies
below. A test in `tests/Cade.Tests/Shared/` fails when a copy it checks drifts from the file.

| Copy | Checked by that test |
|---|---|
| `src/Cade.Worker/appsettings.json`, `Cade:Sandbox:Image` | yes, it must equal `SANDBOX_IMAGE_NAME:CLAUDE_CODE_VERSION` |
| `src/Cade.Worker/appsettings.json`, `Cade:Docker:ProxyUrl` | yes, against `PROXY_URL` |
| `tests/Cade.Tests/Support/Containers/TestImages.cs` | yes, `Sandbox`, `FakeClaude`, `Alpine`, `Curl` and `Postgres` |
| `src/Cade.Worker/appsettings.json`, `Cade:Docker:ProxyContainer` | yes, against `PROXY_CONTAINER` |
| `tests/Cade.Tests/Support/Containers/DockerTestEnvironment.cs`, `ProxyContainer` | yes, against `PROXY_CONTAINER` |
| `deploy/compose.yaml`, the `container_name` of the proxy | yes, against `PROXY_CONTAINER` |
| `scripts/lib/docker.sh`, the options of the probe network | yes, `RUN_NETWORK_ROLE` and `ROLE_LABEL` against `DockerRunNetworks.Role` and `DockerContainerFactory.RoleLabel` |
| `deploy/compose.yaml`, the image of `cade-postgres` | yes, against `POSTGRES_IMAGE` |
| `harness/projects/claushh/sidecars.json`, the image of the `postgres` sidecar | yes, against `POSTGRES_IMAGE` |

The pages under `docs/` that name the tag need the same change. `git grep` for the old version finds them. It also finds
places that keep the version they were written with, such as `claude_code_version` in the fake agent's `.jsonl` files and in
the recordings, the samples in the parser and record tests, and the pages that describe a recording or a past failure.

## Failure modes

| Symptom | Cause |
|---|---|
| A guard layer stops the build and prints `build this image with scripts/build-sandbox-image.sh` | The Dockerfile was built directly, so a version build argument is empty. The guard of the `tmux` stage checks `TMUX_VERSION` and `TMUX_SHA256`, the guard of the stage `tools` checks `NODE_VERSION` and `NODE_SHA256`, and the guard of the final stage checks `CLAUDE_CODE_VERSION`. |
| The build stops in the Node layer with a checksum error | The downloaded tarball does not match `NODE_SHA256`. The build does not continue. |
| The build stops in the tmux stage with a checksum error | The downloaded tarball does not match `TMUX_SHA256`. |
| The build stops in `configure` of tmux with `yacc not found` | `bison` is missing from the apt line of the `tmux` stage. |
| `docker run cade/sandbox:2.1.356` says the image is missing | The image was never built on this machine. Run every container of a `cade/*` image with `--pull=never`, because the `cade` namespace on Docker Hub belongs to someone else. |

## Tests

`scripts/verify-sandbox-image.sh [image]` checks an image, by default `$SANDBOX_IMAGE_NAME:$CLAUDE_CODE_VERSION` from
`deploy/cade.env`. It takes at most one argument and exits with code 2 and a usage line on stderr for more. It starts a
short-lived container per check through `run_probe_container` in `scripts/lib/docker.sh`, with `--rm`, `--pull=never` and
the label `cade.role=probe`. The check functions are in `scripts/lib/checks.sh`. The script runs thirty checks in the order
below, prints `ok <check>` or `FAIL <check>: <detail>` per check, and exits 1 if any check failed. The detail of a failed
check holds the exit code and the output of the container. With an image that does not exist, every line is a `FAIL`
with exit 125.

| Check | Passes when |
|---|---|
| `claude version` | `claude --version` is `CLAUDE_CODE_VERSION` from `deploy/cade.env`, alone or followed by a space and more text. |
| `uid` and `gid` | `id -u` and `id -g` in the container equal the host's. |
| `node` | `node --version` is `v` followed by `NODE_VERSION` from `deploy/cade.env`. |
| `dotnet` | `dotnet --version` starts with `10.`. |
| `tmux` | `tmux -V` is `tmux ` followed by `TMUX_VERSION` from `deploy/cade.env`. |
| `git 2.45 or later` | `git --version` is 2.45 or higher, compared with `sort -V` inside the container. |
| `tmux starts a server` | `tmux -S /tmp/check.sock new-session -d` and then `kill-server` both succeed. |
| `less` | `command -v less` finds the pager. |
| `managed settings read-only` | The settings file is a regular file and `agent` cannot write it. |
| `node not writable by agent` | `/usr/local/bin/node` exists and neither it nor `/usr/local/bin` is writable by `agent`. The push hook runs on this Node. |
| `hooks not writable by agent` | `/etc/claude-code/hooks/block-push.sh` and `/etc/claude-code/hooks/read-command.js` exist, and neither they nor `/etc/claude-code/hooks` are writable by `agent`. |
| `hook blocks git push` | The hook exits 2 for `git push origin HEAD`. |
| `hook blocks git -C push` | The hook exits 2 for `git -C . push origin HEAD`. |
| `hook allows git status` | The hook exits 0 for `git status`. |
| `hook blocks git push split by a tab` | The hook exits 2 for `git`, a tab and `push origin HEAD`. |
| `hook blocks unreadable input` | The hook exits 2 when its input is `not json`. |
| `hook ignores agent PATH and NODE_OPTIONS` | The hook still exits 2 for `git push origin HEAD` when `agent` has put fakes of `node`, `tr` and `env` that print nothing in `/home/agent/.local/bin`, which is first on `PATH`, and set `NODE_OPTIONS`. |
| `hook blocks git push in double quotes` | The hook exits 2 for `git "push" origin HEAD`. |
| `hook blocks git push with a backslash` | The hook exits 2 for `git pu\sh origin HEAD`. |
| `hook blocks git push in ANSI-C quotes` | The hook exits 2 for `git $'push' origin HEAD`. |
| `hook blocks git push after an assignment` | The hook exits 2 for `FOO=1 git push origin HEAD`. |
| `hook blocks git push after env` | The hook exits 2 for `env git push origin HEAD`. |
| `hook blocks git push in bash -c` | The hook exits 2 for `bash -c "git push origin HEAD"`. |
| `hook blocks git push on a second line` | The hook exits 2 for `true`, a newline and `git push origin HEAD`. |
| `hook blocks git --git-dir push` | The hook exits 2 for `git --git-dir .git push origin HEAD`. |
| `hook blocks git push after a here-string` | The hook exits 2 for `cat <<< "EOF"`, a newline and `git -C . push origin HEAD`. |
| `hook allows git log then cat push.log` | The hook exits 0 for `git log && cat push.log`. |
| `hook allows a heredoc holding don't` | The hook exits 0 for `cat <<EOF`, a newline, `don't stop`, a newline and `EOF`. |
| `hook allows a comment holding it's` | The hook exits 0 for `git status # it's fine`. |
