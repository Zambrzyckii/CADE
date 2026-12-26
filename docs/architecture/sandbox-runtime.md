# Sandbox runtime

## Purpose

The sandbox runtime starts one container for one run, hands back its output as lines, reports its exit code and
removes it. The port is `ISandboxRuntime` in `src/Cade.Application/Ports/Runs/`. `DockerSandboxRuntime` in
`src/Cade.Adapters.Docker/` is its Docker adapter, and `SandboxSpec` in `src/Cade.Application/Sandbox/` describes what
to run. The runtime knows nothing about Claude Code. It runs any image with any command, so the agent logic stays
outside it.

## How it works

The port has a name and ten methods. A container is addressed by its `SandboxName`, which is
`cade-run-<RunId>` (`RunResources.Prefix` and `SandboxName.For`) for a sandbox and
`cade-run-<RunId>-sidecar-<name>` (`SandboxName.ForSidecar`) for a sidecar and `cade-run-<RunId>-check-<name>`
(`SandboxName.ForCheck`) for a verifier container, so the caller never holds a runtime specific handle.

| Member | What it does |
|---|---|
| `Name` | The name of the runtime. `DockerSandboxRuntime` returns `docker`, and `ProvenanceFactory` writes it to `Runtime` in the run record. |
| `ResolveImageAsync(ImageReference)` | Returns a `SandboxImage` with the reference and the id of the image on the host. A missing image throws `UnavailableException` with `Sandbox image '<reference>' is not built. Run scripts/build-sandbox-image.sh.` |
| `StartAsync(SandboxSpec)` | Creates and starts the container with the name of the spec. |
| `ReadOutputAsync(SandboxName)` | Yields `OutputLine` values from the start of the container until it exits. |
| `WaitAsync(SandboxName)` | Returns the exit code. |
| `StartSidecarAsync(SidecarSpec)` | Starts a service container on the run network and returns when it is ready, see [Sidecars](#sidecars). |
| `RemoveAsync(SandboxName)` | Force removes the container and its volumes. It is not an error when the container is already gone. |
| `RemoveAllAsync()` | Removes every sandbox, verifier and sidecar the runtime created, running or not, and returns how many it removed. Only the startup sweep calls it, see [Worker](worker.md#startup-sweep). |
| `CreateNetworkAsync(RunNetworkName)` | Creates the run network and attaches the egress proxy to it, see [Run networks](#run-networks). |
| `RemoveNetworkAsync(RunNetworkName)` | Detaches the proxy and removes the network. A missing network is success. |
| `RemoveAllNetworksAsync()` | Removes every run network the runtime created and returns how many it removed. |

An `OutputLine` is an `OutputChannel` (`StdOut` or `StdErr`) and the text of one line. The runtime does not parse
or filter the lines. What a line means is the business of the caller, so another adapter, such as a planned
Kubernetes one, only has to produce the same lines.

### Failures of Docker

`DockerCalls.Guard` in `src/Cade.Adapters.Docker/DockerCalls.cs` runs every Docker.DotNet call of `DockerSandboxRuntime`,
so no Docker.DotNet exception type crosses the port. `DockerRunNetworks` and `DockerSidecarFactory` only build the
parameters of a call. A `DockerApiException` with a status of 500 or more becomes a `TransientException`, because the
daemon itself failed, and any other one an `UnavailableException`, because the machine needs an operator. The message is
`Docker answered <status>: <answer of the daemon>`, unless the call passes a message that names the fix, as the connect
of the proxy does. The `DockerApiException` stays the inner exception. A catch that handles a Docker exception on purpose
sits inside the guarded call, so it sees the Docker type first. These are the missing image of `ResolveImageAsync` and of
the sidecar create, a container that `RemoveAsync` and `RemoveAllAsync` find gone, any failure of the proxy disconnect and
a network that is already gone when a network is removed. A transport error such as `HttpRequestException` and a cancel
pass unchanged.

### The spec states intent

`SandboxSpec` says what the caller wants and nothing about how a runtime delivers it.

| Field | Meaning |
|---|---|
| `Name` | The `SandboxName` of the container |
| `Run` | The `RunId` the container belongs to |
| `Image` | The `ImageReference` to start. It must exist locally. |
| `Command` | The `SandboxCommand` with the arguments and the environment of the agent |
| `Workspace` | The `WorkspaceLocation`, a host directory that the sandbox sees at `SandboxLayout.WorkspacePath` (`/workspace`), or `null` for none. A review run has none |
| `Harness` | The `HarnessLocation`, a host directory that the sandbox sees read-only at `SandboxLayout.HarnessPath` (`/harness`), or `null` for none |
| `Limits` | `ResourceLimits` with `MemoryBytes` and `Cpus` |
| `Network` | The `RunNetworkName` of the run. The container joins this network and no other |
| `Role` | A `SandboxRole`, `Agent` for the agent's sandbox or `Verifier` for a container that runs checks |
| `Handoff` | The `HandoffLocation`, a host directory that the sandbox sees read-write at `SandboxLayout.HandoffPath` (`/handoff`), or `null` for none |

The mount targets and the `cade-run-` prefix are named constants in code and no configuration changes them.
`ImageReference.Parse` rejects empty text and text with whitespace and throws `InvalidInputException`.
`ImageReference.Tag` is the text after the last `:` that follows the last `/`, or `null`.
`WorkspaceLocation.Parse` rejects empty or whitespace only text.
`HarnessLocation.Parse` and `HandoffLocation.Parse` reject a path that is not absolute.

The spec holds no proxy and no label. Those belong to the Docker adapter, which adds them.

```mermaid
sequenceDiagram
    participant C as Caller
    participant R as DockerSandboxRuntime
    participant D as Docker daemon
    C->>R: ResolveImageAsync(image)
    R->>D: InspectImage
    D-->>R: image id
    R-->>C: SandboxImage
    C->>R: StartAsync(spec)
    R->>D: CreateContainer (image, command, env, labels, binds, limits)
    R->>D: StartContainer (by name)
    C->>R: ReadOutputAsync(name)
    R->>D: GetContainerLogs (follow, stdout, stderr)
    D-->>R: multiplexed stream
    R-->>C: OutputLine per line, until the container exits
    C->>R: WaitAsync(name)
    R->>D: WaitContainer
    D-->>R: status code
    R-->>C: exit code
    C->>R: RemoveAsync(name)
    R->>D: RemoveContainer (force)
```

### What the Docker adapter adds

`DockerContainerFactory.Create` turns a `SandboxSpec` and the `DockerSandboxOptions` into the create request. These
are all the settings it makes.

| Setting | Value |
|---|---|
| Name | `SandboxSpec.Name` |
| Image | `SandboxSpec.Image` |
| Command | `SandboxCommand.Arguments`, passed as `Cmd` |
| Mount `/workspace` | `SandboxSpec.Workspace`, read-write, only when it is set |
| Mount `/harness` | `SandboxSpec.Harness`, read-only, only when it is set |
| Mount `/handoff` | `SandboxSpec.Handoff`, read-write, only when it is set |
| Network | `SandboxSpec.Network`, the run network of the spec (see [Run networks](#run-networks)) |
| Memory | `ResourceLimits.MemoryBytes`, and the swap limit is set to the same value, so the container cannot use swap |
| CPU | `ResourceLimits.Cpus` converted to `NanoCPUs` (`Cpus` times one billion) |
| Init process | on, so a Docker init process runs as PID 1 and reaps child processes |
| Environment | each entry of `SandboxCommand.Environment` as `KEY=VALUE`, then the six proxy variables |
| Labels | `cade.run-id=<RunId>` and `cade.role`, which is `agent` for `SandboxRole.Agent` and `verifier` for `SandboxRole.Verifier` |
| TTY | off, so the daemon keeps stdout and stderr apart |

The six proxy variables come from `ProxyEnvironment.For(DockerSandboxOptions.ProxyUrl)`. `HTTPS_PROXY`, `HTTP_PROXY`,
`https_proxy` and `http_proxy` hold the proxy URL. `NO_PROXY` and `no_proxy` hold `ProxyEnvironment.NoProxy`, which is
`localhost,127.0.0.1`. They are applied after the command environment, so a variable of the same name in the command
is replaced and the command cannot point the sandbox at another proxy.

No `User` is set. The image decides who the process is, and the sandbox image runs as `agent` with the host's uid
and gid. The adapter adds no other mount, so the Docker socket and the host's home directory are never visible.

### Starting, naming and removal

Every call after `StartAsync` addresses the container by its name, which Docker accepts in place of the id.
`StartAsync` creates the container and starts it by name. When the start fails, it removes the container it just
created and rethrows the exception of the guard, so the name is free again. `RemoveAsync` treats
`DockerContainerNotFoundException` as success, so it can be called after a cancelled create and twice in a row.

`RemoveAsync` and `RemoveAllAsync` pass `Force` and `RemoveVolumes`, so a volume that the image declares goes with its
container.

`RemoveAllAsync` lists the containers once for each filter of `DockerFilters.Containers()`, which are the
label filters `cade.role=agent`, `cade.role=verifier` and `cade.role=sidecar`, with stopped ones included. For one release the sweep also removes containers with the retired `cade.role=sandbox` of an older worker. It removes
each match as described above and counts it, and a container that vanished in between is skipped. It never lists or removes a container without the label, a network, a volume or an
image. It exists for the case where a worker was killed and left its sandbox running. Any other exception reaches the
caller.

### Reading output

`ReadOutputAsync` asks the logs API for stdout and stderr with `Follow` on. The API returns the output from the
start of the container, so nothing is lost between `StartAsync` and the first read, and the stream ends when the
container exits. `DockerOutputReader` reads the multiplexed stream in blocks of 8192 bytes. Each of the two streams
has its own UTF-8 decoder, so a character split across two blocks is decoded correctly. Text is cut at `\n`, and a
final line without a newline is yielded when the stream ends. A trailing `\r` stays in the text.

### Run networks

A run network is an internal Docker network of one run. Its name is `cade-run-<RunId>`, which `RunNetworkName.For`
builds from `RunResources.Prefix`, so it has the text of the sandbox name of the same run. A network and a container are
different kinds of resource, so the two names do not clash. The port and the Docker adapter have these members.

`AgentRunner` is the caller. It opens a `RunEnvironment` for the run, which calls `CreateNetworkAsync`, and starts the
sandbox on `ActiveRunEnvironment.Network`. Disposing the `ActiveRunEnvironment` calls `RemoveNetworkAsync` with
`CancellationToken.None`, so the network is removed after a cancel too. A failure of that removal is logged as a
warning that names the network and is never thrown, because the exception that is already leaving must reach the
caller. `StartupSweep` removes the networks that a crash left behind.

`DockerRunNetworks.CreateParameters` builds the create request. These are all its settings.

| Setting | Value |
|---|---|
| Name | `RunNetworkName.Value` |
| Driver | `bridge` |
| Internal | on, so the network has no route out |
| Options | `com.docker.network.bridge.gateway_mode_ipv4` set to `isolated`, so the host has no address on the network |
| Labels | `cade.role=run-network` |

No bridge name is set. Linux limits an interface name to 15 characters and a run id is longer, so Docker names the
bridge `br-` and the first 12 characters of the network id.

`CreateNetworkAsync` creates the network and then connects the container named by `DockerSandboxOptions.ProxyContainer`.
Docker resolves the container name on the new network, so `cade-proxy` is the proxy host there. A sandbox on the
network reaches the proxy and nothing else. Two run networks are separate bridges, so a container on one cannot connect to
a container on the other. When the connect fails, the adapter removes the network again with `CancellationToken.None`,
the same way as `RemoveNetworkAsync`, so a proxy that joined late is detached first. A `DockerApiException` then becomes
an `UnavailableException` with the message `The egress proxy container '<proxy>' could not join run network '<network>'.
Start it with docker compose -f deploy/compose.yaml up -d --wait.`, or a `TransientException` with the same message for
a status of 500 or more.
Any other exception, such as a cancel or a transport error, is rethrown unchanged after the network is removed.

`RemoveNetworkAsync` disconnects the proxy with `Force` on and ignores a `DockerApiException`, because the network may
never have held it. It then deletes the network and ignores `DockerNetworkNotFoundException`, so it can be called twice
and after a failed create.

`RemoveAllNetworksAsync` lists the networks that match `DockerFilters.Networks()`, which is the single label filter
`cade.role=run-network`, and removes each the same way. It counts the networks it deleted. A network can be deleted
only when no container is attached, so the startup sweep calls it after `RemoveAllAsync`. Any other failure of the
daemon reaches the caller as a `TransientException` or an `UnavailableException`.

```mermaid
sequenceDiagram
    participant C as Caller
    participant R as DockerSandboxRuntime
    participant D as Docker daemon
    C->>R: CreateNetworkAsync(network)
    R->>D: CreateNetwork (internal, isolated, labelled)
    R->>D: ConnectNetwork (proxy container)
    Note over R,D: A DockerApiException here deletes the network and throws UnavailableException
    C->>R: RemoveNetworkAsync(network)
    R->>D: DisconnectNetwork (proxy container, force)
    R->>D: DeleteNetwork
```

### Sidecars

A sidecar is a service container that the checks of a project need, such as a database. It lives as long as the run
network and belongs to one run only. `SidecarSpec` describes it.

| Field | Meaning |
|---|---|
| `Name` | The `SandboxName` of the container, `cade-run-<RunId>-sidecar-<name>` |
| `Run` | The `RunId` the container belongs to |
| `Network` | The `RunNetworkName` of the run |
| `Alias` | The host name of the sidecar on the network, the `name` of its definition |
| `Image` | The `ImageReference` to start. It must exist locally. |
| `Environment` | The environment of the container, with the password already in place |
| `Ready` | The command that reports the service ready, as a list of arguments |
| `Tmpfs` | The container paths that are mounted as tmpfs |
| `Limits` | `ResourceLimits` with `MemoryBytes` and `Cpus` |

`RunEnvironment.OpenAsync(RunId, IReadOnlyList<SidecarDefinition>, CancellationToken)` creates the run network and
then starts the sidecars of the project in the order of the list. For each one it draws 24 bytes from
`RandomNumberGenerator` and writes them as 48 lower case hexadecimal digits. That is the password of this sidecar in this
run. It replaces `{password}` (`SidecarDefinition.PasswordPlaceholder`) in the environment values and in the connection
value, and it puts the connection value into `ActiveRunEnvironment.Variables` under the variable that the definition names.
The password is not part of the `SecretSet` and nothing logs it. The sidecar is reachable only on the run network, so the
password opens nothing once the network is removed with the run.

`AgentRunner` adds `ActiveRunEnvironment.Variables`, `CADE_PROJECT` (`SandboxLayout.ProjectVariable`) and `CADE_RUN_KIND`
(`SandboxLayout.RunKindVariable`) to the environment of the sandbox. It throws `InvalidOperationException` when the
agent command already sets one of these names. The reader
of the project files rejects a sidecar variable that starts with `CADE_`, `CLAUDE_` or `ANTHROPIC_`, ends with `_PROXY` or is
`BASH_DEFAULT_TIMEOUT_MS` or `BASH_MAX_TIMEOUT_MS`.

`RunEnvironment` starts each sidecar with a token that it cancels after `RunEnvironment.SidecarReadyTimeout`, which is 60
seconds. When the time passes it throws `InvalidOperationException` with `Sidecar <name> was not ready within 60 s.` A
cancel of the caller is not mapped and reaches the caller as it is. When a sidecar fails, `RunEnvironment` removes the
sidecars that it already started and the network before the exception leaves. `ActiveRunEnvironment.DisposeAsync` removes
every sidecar and then the network, all with `CancellationToken.None`. A failed removal is logged as a warning that
names the sidecar or the network and the removal goes on.

`DockerSidecarFactory.Create` turns a `SidecarSpec` into the create request.

| Setting | Value |
|---|---|
| Name and image | `SidecarSpec.Name` and `SidecarSpec.Image` |
| Environment | `SidecarSpec.Environment` only. The sidecar gets none of the six proxy variables. |
| Labels | `cade.run-id=<RunId>` and `cade.role=sidecar` |
| Healthcheck | `Test` is `CMD` followed by `SidecarSpec.Ready`, with an interval of 1 second, a timeout of 5 seconds and 60 retries |
| Network | `SidecarSpec.Network`, with `SidecarSpec.Alias` as the only network alias |
| Memory, CPU, init | As for a sandbox, memory and swap are equal and `Init` is on |
| Tmpfs | Each path of `SidecarSpec.Tmpfs`, with no options |

`StartSidecarAsync` creates the container, starts it and inspects it every 500 milliseconds until the health status is
`healthy`. A status of `unhealthy`, or a container that is not running, throws `UnavailableException` with
`Sidecar <alias> did not become ready: <state>`, where the state is the health status or the container status with its
exit code. Any failure, a failed create included, removes the container by name with `CancellationToken.None` and rethrows. That also removes a container of the same name that already existed, which is the right result because the name holds a leftover of the same run. A
`DockerImageNotFoundException` from the create becomes `UnavailableException` with
`Sidecar image '<image>' is not on this machine. Run docker pull <image>.` The adapter never pulls.

The Claushh sidecar covers the path that its `postgres` image declares as a volume with a tmpfs, so the database lives in
memory and no volume is created. `RemoveVolumes` is for an image whose volume path is not in `tmpfs`. Without it such a
run would leave one unnamed volume behind.

```mermaid
sequenceDiagram
    participant E as RunEnvironment
    participant R as DockerSandboxRuntime
    participant D as Docker daemon
    E->>R: CreateNetworkAsync(network)
    E->>R: StartSidecarAsync(spec)
    R->>D: CreateContainer (healthcheck, alias, tmpfs)
    R->>D: StartContainer
    loop every 500 ms until healthy
        R->>D: InspectContainer
    end
    R-->>E: ready
    Note over E,D: A failure removes the container and leaves the caller to remove the earlier sidecars and the network
    E->>R: RemoveAsync(sidecar)
    E->>R: RemoveNetworkAsync(network)
```

## Configuration

`DockerSandboxOptions` and `DockerServiceCollectionExtensions` are the only public types of `Cade.Adapters.Docker`.
`DockerSandboxRuntime` and its helpers are `internal`.

| Option | Meaning |
|---|---|
| `ProxyUrl` | Egress proxy, set in the four proxy variables |
| `ProxyContainer` | Container that `CreateNetworkAsync` attaches to every run network |

`DockerSandboxRuntime` gets an `IDockerClient`, which `AddDockerSandbox` builds with `new DockerClientBuilder().Build()`
on first use, and the options as `IOptions<DockerSandboxOptions>`. The builder resolves the endpoint like the `docker` CLI does, from
`DOCKER_HOST` first and then from the active Docker context. `AddDockerSandbox` fills the two options from `Cade:Docker:ProxyUrl` and `Cade:Docker:ProxyContainer` and validates
them when the host starts. The key `Cade:Docker:Network` is retired, see [Configuration](../operations/configuration.md#retired-keys).

## Failure modes

| Situation | What happens |
|---|---|
| The image is not on the host | `ResolveImageAsync` throws `UnavailableException` with the message that names the build script, and `StartAsync` throws `UnavailableException` with the answer of the daemon for an image that is gone by then. The adapter never pulls, which keeps a missing `cade/*` image from being replaced by a stranger's image of the same name. |
| The network of the spec does not exist | The create or the start fails, and the guard turns the `DockerApiException` into an `UnavailableException`, or a `TransientException` for a status of 500 or more. When the container was created, the adapter removes it and rethrows. |
| The Docker daemon is not reachable | The first call throws `HttpRequestException`. |
| The command exits with a non-zero code | Not an error. `WaitAsync` returns the code and the caller decides. |
| `RemoveAsync` is called twice, or after the container is gone | The second call does nothing. |
| `RemoveAllAsync` finds no labelled container | It returns 0. |
| The sidecar image is not on the host | `StartSidecarAsync` throws `UnavailableException` that names `docker pull <image>`. The run network and the sidecars that were started are removed. |
| A sidecar stops or turns unhealthy | `OpenAsync` throws `UnavailableException`, and the run network and every sidecar are removed before it leaves. |
| A sidecar is not ready within 60 seconds | `OpenAsync` throws `InvalidOperationException`, and the run network and every sidecar are removed before it leaves. |
| The proxy container does not exist when a run network is created | `CreateNetworkAsync` deletes the network and throws `UnavailableException` that names the container and the compose command. |
| The connect of the proxy is cancelled or fails on the transport | `CreateNetworkAsync` deletes the network and rethrows the exception. |
| `RemoveNetworkAsync` is called twice, or after a failed create | The second call does nothing. |
| `RemoveAllNetworksAsync` finds no labelled network | It returns 0. |
| The token passed to `ReadOutputAsync` is cancelled | Reading stops and the container keeps running. The caller stops it with `RemoveAsync`. |

## Tests

`tests/Cade.Tests/Adapters/Docker/DockerContainerFactoryTests.cs` and `ProxyEnvironmentTests.cs` need no Docker. The
container settings are checked on the create request.

| Test | What it proves |
|---|---|
| `Binds_the_workspace_writable_and_the_harness_read_only` | the binds are `<workspace>:/workspace:rw` and `<harness>:/harness:ro` |
| `Omits_the_harness_bind_without_a_harness` | without a harness there is only the workspace bind |
| `Handoff_is_mounted_writable_at_its_path` | the third bind is `<handoff>:/handoff:rw` |
| `Spec_without_a_handoff_mounts_none` | without a handoff no bind targets `/handoff` |
| `Sets_the_role_and_run_labels` | the name is `cade-run-<RunId>` and the labels are `cade.role=agent` and `cade.run-id=<RunId>` |
| `Verifier_container_is_labelled_as_a_verifier` | a spec with `SandboxRole.Verifier` gets the label `cade.role=verifier` |
| `Sandbox_without_a_workspace_mounts_no_workspace` | a spec with no workspace gives only the harness bind |
| `Container_joins_the_run_network_of_its_spec` | `NetworkMode` is the name of `SandboxSpec.Network` |
| `Adds_the_proxy_variables_to_the_command_environment` | the environment is the command variables plus the six proxy variables |
| `Proxy_variables_win_over_the_command_environment` | a proxy variable in the command is replaced by the configured value |
| `Applies_limits_without_swap_with_init` | memory and swap are equal, the CPU limit is in nano CPUs and `Init` is on |
| `Six_variables_with_the_fixed_no_proxy` | `ProxyEnvironment.For` returns the six variables with the fixed `NO_PROXY` value |

`tests/Cade.Tests/Adapters/Docker/DockerSandboxFilterTests.cs` needs no Docker and carries no trait. No test calls
`RemoveAllAsync` of `DockerSandboxRuntime`, because it would remove the sandboxes of tests that run in parallel.

| Test | What it proves |
|---|---|
| `Remove_all_filters_on_every_container_role` | `RemoveAllAsync` uses four filters, each with the one label `cade.role=agent`, `cade.role=verifier`, `cade.role=sidecar` or the retired `cade.role=sandbox` and nothing else |

`tests/Cade.Tests/Adapters/Docker/DockerSidecarFactoryTests.cs` needs no Docker and carries no trait.

| Test | What it proves |
|---|---|
| `Sidecar_has_its_alias_limits_labels_tmpfs_and_healthcheck` | the create request has the name, the image, the two labels, the healthcheck, the limits with equal swap, `Init`, the tmpfs paths and the alias on the run network |
| `Sidecar_gets_no_proxy_variables` | the environment holds only the variables of the spec |

`tests/Cade.Tests/Adapters/Docker/DockerRunNetworksTests.cs` needs no Docker and carries no trait.

| Test | What it proves |
|---|---|
| `Run_network_is_internal_isolated_and_labelled` | the create request has the driver `bridge`, `Internal` on, exactly the gateway mode option `isolated` and exactly the label `cade.role=run-network` |
| `Filter_selects_the_run_network_role` | the list filter is the one label `cade.role=run-network` and nothing else |

`tests/Cade.Tests/Adapters/Docker/DockerCallsTests.cs` fakes each Docker.DotNet exception, needs no Docker and carries
no trait.

| Test | What it proves |
|---|---|
| `Failure_of_the_daemon_is_transient` | a 500 and a 503 give `TransientException` with the status and the answer of the daemon |
| `Refusal_is_unavailable` | a 409 gives `UnavailableException` with the Docker exception inside |
| `Missing_image_is_unavailable` | a `DockerImageNotFoundException` gives `UnavailableException` |
| `Given_message_replaces_the_answer_of_the_daemon` | a message passed to the guard is the whole message, for a 404 and for a 500 |
| `Transport_failure_passes_unchanged` | an `HttpRequestException` is rethrown as it is |

`tests/Cade.Tests/Application/Sandbox/Environments/RunNetworkNameTests.cs` has `Network_is_named_after_the_run`, which
pins the name `cade-run-<RunId>`.

`tests/Cade.Tests/Application/Sandbox/Environments/RunEnvironmentTests.cs` runs `RunEnvironment` against
`ScriptedSandboxRuntime` and needs
no Docker.

| Test | What it proves |
|---|---|
| `Open_creates_the_network_of_the_run` | the only runtime call is `create-network cade-run-<RunId>` and the environment names that network |
| `Dispose_removes_the_network_after_a_cancel` | the network is removed although the token of the run was cancelled before the dispose |
| `Failed_removal_is_logged_not_thrown` | a runtime that throws on removal gives one warning that names the network and the dispose does not throw |
| `Sidecar_variable_carries_a_fresh_password` | two opens give two connection values, neither holds `{password}`, each password is 48 hex digits and the sidecar environment holds the same password as its connection value |
| `Sidecar_starts_on_the_run_network_under_its_alias` | the `SidecarSpec` has the sidecar name, the run, the run network, the alias, the image, the ready command, the tmpfs paths and the limits of the definition |
| `Sidecars_stop_before_the_network_is_removed` | the events are create network, start sidecar, remove sidecar, remove network, in that order |
| `Failed_sidecar_start_removes_what_was_created` | when the second of two sidecars throws, the first sidecar and the network are removed and the exception reaches the caller |
| `Sidecar_that_is_not_ready_in_time_fails_and_cleans_up` | a sidecar that never returns ends in `InvalidOperationException` with the timeout message and the network is removed |
| `Cancelled_open_throws_the_cancellation_and_cleans_up` | a cancel of the caller is not mapped to the timeout exception and the network is removed |
| `Password_never_reaches_the_log` | after two failed removals the log holds two entries and none contains the password |
| `Failed_sidecar_removal_does_not_keep_the_network` | a failed sidecar removal gives one warning that names the sidecar and the network is removed all the same |

`tests/Cade.Tests/Application/Sandbox/ImageReferenceTests.cs` and `SandboxNameTests.cs`, `HarnessLocationTests.cs` and
`HandoffLocationTests.cs` in `tests/Cade.Tests/Application/Sandbox/Mounts/` and
`tests/Cade.Tests/Domain/Workspaces/WorkspaceLocationTests.cs` cover the value objects of the spec.
`Sidecar_name_extends_the_run_name` in `SandboxNameTests.cs` pins the name `cade-run-<RunId>-sidecar-<name>` and
`Check_name_extends_the_run_name` the name `cade-run-<RunId>-check-<name>`.

`tests/Cade.Tests/Adapters/Docker/DockerSandboxRuntimeTests.cs` runs real containers. The class carries
`[Trait("Category", "Docker")]`, and [Testing](testing.md) says what it needs. It creates one run network in
`InitializeAsync` through `TestRunNetwork`, passes it in every spec and removes it afterwards.

| Test | What it proves |
|---|---|
| `Runs_command_and_streams_stdout_and_stderr_lines` | stdout and stderr lines arrive on the right channel, in order, and the exit code is 0 |
| `Runs_with_given_limits_and_never_as_root` | the sandbox image reports the host's uid, and the container has the requested memory and CPU limits |
| `Mounts_workspace_writable_and_harness_read_only` | a file written to `/workspace` appears on the host, and a write to `/harness` fails |
| `Applies_labels_and_name` | the container has the given name, the `cade.run-id` label and `cade.role=agent` |
| `Remove_stops_a_running_container_and_can_repeat` | a running container is removed and a second `RemoveAsync` does not throw |
| `Remove_deletes_the_anonymous_volume_of_the_container` | a container from `postgres:17.11` gets an anonymous volume from the image, and `RemoveAsync` deletes that volume |
| `Failed_start_removes_the_created_container` | with a run network that does not exist, `StartAsync` throws an `EnvironmentException` and no container with that name is left |
| `Container_has_no_swap_an_init_process_and_the_sandbox_network` | the created container has equal memory and swap limits, an init process and the run network of its spec |
| `Resolve_returns_the_local_image_id` | `ResolveImageAsync` returns the id that `docker inspect` shows |
| `Image_that_was_never_built_is_unavailable` | a missing image gives `UnavailableException` with the message that names `scripts/build-sandbox-image.sh`, and nothing is pulled |

`tests/Cade.Tests/Adapters/Docker/SidecarTests.cs` starts the sidecar of `harness/projects/claushh/sidecars.json` with a fixed
password on a real run network. The class carries `[Trait("Category", "Docker")]` and needs `cade-proxy` and the images
`postgres:17.11`, `alpine:3.25.0` and `curlimages/curl:8.24.0`.

| Test | What it proves |
|---|---|
| `Sidecar_is_ready_and_reachable_by_its_alias` | `StartSidecarAsync` returns within 60 seconds and a curl probe on the network connects to `postgres:5432` |
| `Sidecar_data_lives_in_memory` | the container has `/var/lib/postgresql/data` in `Tmpfs` and no mount of type `volume` |
| `Stopped_sidecar_fails_at_once_and_is_removed` | an `alpine:3.25.0` container that exits ends in `UnavailableException` within 10 seconds and no container is left |
| `Missing_sidecar_image_is_unavailable` | an image that is not on the host gives `UnavailableException` that names `docker pull` |

`tests/Cade.Tests/Adapters/Docker/RunNetworkTests.cs` creates real run networks and probes them with
`curlimages/curl:8.24.0` and `alpine:3.25.0` containers from `NetworkProbe`. The class carries
`[Trait("Category", "Docker")]` and needs `cade-proxy` running. No test calls `RemoveAllNetworksAsync`, for the
reason that `RemoveAllAsync` is not called. Each test removes only the networks it created.

| Test | What it proves |
|---|---|
| `Created_network_matches_the_parameters_and_holds_the_proxy` | the network is internal, has the isolated gateway mode and the role label, and holds an endpoint named `cade-proxy` |
| `Sandbox_reaches_the_proxy_on_its_run_network` | a curl probe on the network connects to `http://cade-proxy:3128` |
| `Runs_on_different_networks_cannot_reach_each_other` | a listener on one network answers a probe on the same network and a probe on another network cannot connect to it |
| `Direct_route_out_is_blocked` | a curl probe on the network cannot connect to `https://1.1.1.1` |
| `Remove_detaches_the_proxy_and_can_repeat` | after removal the network is gone, the proxy no longer lists it and a second removal does nothing |
| `Missing_proxy_leaves_no_network` | with a proxy container that does not exist, `CreateNetworkAsync` throws `UnavailableException` and the network does not exist |
| `Transport_error_while_connecting_the_proxy_leaves_no_network` | with a connect that throws `HttpRequestException`, `CreateNetworkAsync` rethrows it and the network does not exist |
