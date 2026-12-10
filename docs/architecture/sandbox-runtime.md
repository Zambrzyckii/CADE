# Sandbox runtime

## Purpose

The sandbox runtime starts one container for one run, hands back its output as lines, reports its exit code and
removes it. The port is `ISandboxRuntime` in `src/Apss.Worker/Sandbox/` and `DockerSandboxRuntime` is its Docker
adapter. The runtime knows nothing about Claude Code. It runs any image with any command, so the agent logic
stays outside it.

## How it works

The port has four methods.

| Method | What it does |
|---|---|
| `StartAsync(SandboxSpec)` | Creates and starts the container, returns a `SandboxHandle` with the container id. |
| `ReadOutputAsync(SandboxHandle)` | Yields `OutputLine` values from the start of the container until it exits. |
| `WaitAsync(SandboxHandle)` | Returns a `SandboxExit` with the exit code. |
| `RemoveAsync(SandboxHandle)` | Force removes the container. It is not an error when the container is already gone. `ContainerId` may hold the container name, because Docker accepts either. |

An `OutputLine` is an `OutputStream` (`StdOut` or `StdErr`) and the text of one line. The runtime does not parse
or filter the lines. What a line means is the business of the caller, so another adapter, such as the Kubernetes
one planned in [ADR 0002](../decisions/0002-pluggable-sandbox-runtime.md), only has to produce the same lines.

```mermaid
sequenceDiagram
    participant C as Caller
    participant R as DockerSandboxRuntime
    participant D as Docker daemon
    C->>R: StartAsync(spec)
    R->>D: CreateContainer (image, command, env, labels, binds, limits)
    D-->>R: container id
    R->>D: StartContainer
    R-->>C: SandboxHandle
    C->>R: ReadOutputAsync(handle)
    R->>D: GetContainerLogs (follow, stdout, stderr)
    D-->>R: multiplexed stream
    R-->>C: OutputLine per line, until the container exits
    C->>R: WaitAsync(handle)
    R->>D: WaitContainer
    D-->>R: status code
    R-->>C: SandboxExit
    C->>R: RemoveAsync(handle)
    R->>D: RemoveContainer (force)
```

### Container settings

`StartAsync` creates the container with these settings and nothing else.

| Setting | Value |
|---|---|
| Mount `/workspace` | `SandboxSpec.WorkspaceHostPath`, read-write |
| Mount `/harness` | `SandboxSpec.HarnessHostPath`, read-only, only when the path is set |
| Network | `SandboxSpec.Network`, in practice `apss-sandbox` (see [Egress proxy](egress-proxy.md)) |
| Memory | `MemoryBytes`, and the swap limit is set to the same value, so the container cannot use swap |
| CPU | `Cpus` converted to `NanoCPUs` (`Cpus` times one billion) |
| Init process | on, so a Docker init process runs as PID 1 and reaps child processes |
| Environment | each `SandboxSpec.Environment` entry as `KEY=VALUE` |
| Labels | `SandboxSpec.Labels` plus `apss.role=sandbox` |
| Name | `SandboxSpec.Name` |
| TTY | off, so the daemon keeps stdout and stderr apart |

No `User` is set. The image decides who the process is, and the sandbox image runs as `agent` with the host's uid
and gid ([ADR 0015](../decisions/0015-sandbox-uid-from-build-arguments.md)). The runtime adds no other mount, so
the Docker socket and the host's home directory are never visible.

### Reading output

`ReadOutputAsync` asks the logs API for stdout and stderr with `Follow` on. The API returns the output from the
start of the container, so nothing is lost between `StartAsync` and the first read, and the stream ends when the
container exits. The multiplexed stream is read in blocks of 8192 bytes. Each of the two streams has its own UTF-8
decoder, so a character split across two blocks is decoded correctly. Text is cut at `\n`, and a final line
without a newline is yielded when the stream ends. A trailing `\r` stays in the text.

## Configuration

`SandboxSpec` is the whole configuration of one container.

| Field | Meaning |
|---|---|
| `Name` | Container name |
| `Image` | Image reference, which must exist locally |
| `Command` | Command and arguments, passed as `Cmd` |
| `WorkspaceHostPath` | Host directory mounted at `/workspace` |
| `HarnessHostPath` | Host directory mounted at `/harness`, or `null` for no mount |
| `Environment` | Environment variables |
| `Network` | Docker network to attach to |
| `MemoryBytes` | Memory limit in bytes |
| `Cpus` | CPU limit, a fraction of a core is allowed |
| `Labels` | Extra labels |

The adapter gets an `IDockerClient`, which the caller builds with `new DockerClientBuilder().Build()`. The builder
resolves the endpoint like the `docker` CLI does, from `DOCKER_HOST` first and then from the active Docker context.

## Failure modes

| Situation | What happens |
|---|---|
| The image is not on the host | `StartAsync` throws `DockerImageNotFoundException`. The adapter never pulls, which keeps a missing `apss/*` image from being replaced by a stranger's image of the same name. |
| The network does not exist | The container is created, and `StartContainerAsync` fails with a `DockerContainerNotFoundException` whose message names the network. The adapter removes the created container and rethrows. |
| The Docker daemon is not reachable | `StartAsync` throws `HttpRequestException`. |
| The command exits with a non-zero code | Not an error. `WaitAsync` returns the code and the caller decides. |
| `RemoveAsync` is called twice, or after the container is gone | The second call does nothing. |
| The token passed to `ReadOutputAsync` is cancelled | Reading stops and the container keeps running. The caller stops it with `RemoveAsync`. |

## Tests

`tests/Apss.Tests/Sandbox/DockerSandboxRuntimeTests.cs` runs real containers. The class carries
`[Trait("Category", "Docker")]`, and [Testing](testing.md) says what it needs.

| Test | What it proves |
|---|---|
| `Runs_command_and_streams_stdout_and_stderr_lines` | stdout and stderr lines arrive on the right stream, in order, and the exit code is 0 |
| `Runs_with_given_limits_and_never_as_root` | the sandbox image reports the host's uid, and the container has the requested memory and CPU limits |
| `Mounts_workspace_writable_and_harness_read_only` | a file written to `/workspace` appears on the host, and a write to `/harness` fails |
| `Applies_labels_and_name` | the container has the given name, the given label and `apss.role=sandbox` |
| `Remove_stops_a_running_container_and_can_repeat` | a running container is removed and a second `RemoveAsync` does not throw |

## Decisions

- [ADR 0002. Pluggable sandbox runtime, Docker first](../decisions/0002-pluggable-sandbox-runtime.md)
- [ADR 0015. Sandbox user's uid and gid come from build arguments](../decisions/0015-sandbox-uid-from-build-arguments.md)
