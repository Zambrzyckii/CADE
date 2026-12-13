# Sandbox runtime

## Purpose

The sandbox runtime starts one container for one run, hands back its output as lines, reports its exit code and
removes it. The port is `ISandboxRuntime` in `src/Cade.Application/Ports/`. `DockerSandboxRuntime` in
`src/Cade.Adapters.Docker/` is its Docker adapter, and `SandboxSpec` in `src/Cade.Application/Sandbox/` describes what
to run. The runtime knows nothing about Claude Code. It runs any image with any command, so the agent logic stays
outside it.

## How it works

The port has a name and nine methods. A container is addressed by its `SandboxName`, which is
`cade-run-<RunId>` (`SandboxName.Prefix` and `SandboxName.For`), so the caller never holds a runtime specific
handle.

| Member | What it does |
|---|---|
| `Name` | The name of the runtime. `DockerSandboxRuntime` returns `docker`, and `ProvenanceFactory` writes it to `Runtime` in the run record. |
| `ResolveImageAsync(ImageReference)` | Returns a `SandboxImage` with the reference and the id of the image on the host. A missing image throws `InvalidInputException` with `Sandbox image '<reference>' is not built. Run scripts/build-sandbox-image.sh.` |
| `StartAsync(SandboxSpec)` | Creates and starts the container with the name of the spec. |
| `ReadOutputAsync(SandboxName)` | Yields `OutputLine` values from the start of the container until it exits. |
| `WaitAsync(SandboxName)` | Returns the exit code. |
| `RemoveAsync(SandboxName)` | Force removes the container. It is not an error when the container is already gone. |
| `RemoveAllAsync()` | Removes every sandbox the runtime created, running or not, and returns how many it removed. Only the startup sweep calls it, see [Worker](worker.md#startup-sweep). |
| `CreateNetworkAsync(RunNetworkName)` | Creates the run network and attaches the egress proxy to it, see [Run networks](#run-networks). |
| `RemoveNetworkAsync(RunNetworkName)` | Detaches the proxy and removes the network. A missing network is success. |
| `RemoveAllNetworksAsync()` | Removes every run network the runtime created and returns how many it removed. |

An `OutputLine` is an `OutputChannel` (`StdOut` or `StdErr`) and the text of one line. The runtime does not parse
or filter the lines. What a line means is the business of the caller, so another adapter, such as a planned
Kubernetes one, only has to produce the same lines.

### The spec states intent

`SandboxSpec` says what the caller wants and nothing about how a runtime delivers it.

| Field | Meaning |
|---|---|
| `Name` | The `SandboxName` of the container |
| `Run` | The `RunId` the container belongs to |
| `Image` | The `ImageReference` to start. It must exist locally. |
| `Command` | The `SandboxCommand` with the arguments and the environment of the agent |
| `Workspace` | The `WorkspaceLocation`, a host directory that the sandbox sees at `SandboxLayout.WorkspacePath` (`/workspace`) |
| `Harness` | The `HarnessLocation`, a host directory that the sandbox sees read-only at `SandboxLayout.HarnessPath` (`/harness`), or `null` for none |
| `Limits` | `ResourceLimits` with `MemoryBytes` and `Cpus` |
| `Network` | The `RunNetworkName` of the run. The container joins this network and no other |
| `Role` | A `SandboxRole`, `Agent` for the agent's sandbox or `Verifier` for a container that runs checks |

The mount targets and the `cade-run-` prefix are named constants in code and no configuration changes them.
`ImageReference.Parse` rejects empty text and text with whitespace and throws `InvalidInputException`.
`ImageReference.Tag` is the text after the last `:` that follows the last `/`, or `null`.
`WorkspaceLocation.Parse` rejects empty or whitespace only text.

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
| Mount `/workspace` | `SandboxSpec.Workspace`, read-write |
| Mount `/harness` | `SandboxSpec.Harness`, read-only, only when it is set |
| Network | `SandboxSpec.Network`, the run network of the spec (see [Run networks](#run-networks)) |
| Memory | `ResourceLimits.MemoryBytes`, and the swap limit is set to the same value, so the container cannot use swap |
| CPU | `ResourceLimits.Cpus` converted to `NanoCPUs` (`Cpus` times one billion) |
| Init process | on, so a Docker init process runs as PID 1 and reaps child processes |
| Environment | each entry of `SandboxCommand.Environment` as `KEY=VALUE`, then the six proxy variables |
| Labels | `cade.run-id=<RunId>` and `cade.role`, which is `sandbox` for `SandboxRole.Agent` and `verifier` for `SandboxRole.Verifier` |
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
created and rethrows the original exception, so the name is free again. `RemoveAsync` treats
`DockerContainerNotFoundException` as success, so it can be called after a cancelled create and twice in a row.

`RemoveAllAsync` lists the containers once for each filter of `DockerSandboxRuntime.ContainerFilters()`, which are the
label filters `cade.role=sandbox` and `cade.role=verifier`, with stopped ones included. It force removes each match and
counts it, and a container that vanished in between is skipped. It never lists or removes a container without the label, a network, a volume or an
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
builds from `SandboxName.Prefix`, so it has the text of the sandbox name of the same run. A network and a container are
different kinds of resource, so the two names do not clash. The port and the Docker adapter have these members.

`AgentRunner` is the caller. It opens a `RunEnvironment` for the run, which calls `CreateNetworkAsync`, and starts the
sandbox on `OpenRunEnvironment.Network`. Disposing the `OpenRunEnvironment` calls `RemoveNetworkAsync` with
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
a container on the other. When the connect fails with a `DockerApiException`, the adapter deletes the network again
with `CancellationToken.None` and throws `InvalidInputException` with the message
`The egress proxy container '<proxy>' could not join run network '<network>'. Start it with docker compose -f deploy/compose.yaml up -d --wait.`

`RemoveNetworkAsync` disconnects the proxy with `Force` on and ignores a `DockerApiException`, because the network may
never have held it. It then deletes the network and ignores `DockerNetworkNotFoundException`, so it can be called twice
and after a failed create.

`RemoveAllNetworksAsync` lists the networks that match `DockerRunNetworks.Filter()`, which is the single label filter
`cade.role=run-network`, and removes each the same way. It counts the networks it deleted. A network can be deleted
only when no container is attached, so the startup sweep calls it after `RemoveAllAsync`. Any other Docker exception
reaches the caller.

```mermaid
sequenceDiagram
    participant C as Caller
    participant R as DockerSandboxRuntime
    participant D as Docker daemon
    C->>R: CreateNetworkAsync(network)
    R->>D: CreateNetwork (internal, isolated, labelled)
    R->>D: ConnectNetwork (proxy container)
    Note over R,D: A DockerApiException here deletes the network and throws InvalidInputException
    C->>R: RemoveNetworkAsync(network)
    R->>D: DisconnectNetwork (proxy container, force)
    R->>D: DeleteNetwork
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
| The image is not on the host | `ResolveImageAsync` throws `InvalidInputException` with the message that names the build script, and `StartAsync` throws the Docker exception for an image that is gone by then. The adapter never pulls, which keeps a missing `cade/*` image from being replaced by a stranger's image of the same name. |
| The network of the spec does not exist | The create or the start fails with a `DockerApiException`. When the container was created, the adapter removes it and rethrows. |
| The Docker daemon is not reachable | The first call throws `HttpRequestException`. |
| The command exits with a non-zero code | Not an error. `WaitAsync` returns the code and the caller decides. |
| `RemoveAsync` is called twice, or after the container is gone | The second call does nothing. |
| `RemoveAllAsync` finds no labelled container | It returns 0. |
| The proxy container does not exist when a run network is created | `CreateNetworkAsync` deletes the network and throws `InvalidInputException` that names the container and the compose command. |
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
| `Sets_the_role_and_run_labels` | the name is `cade-run-<RunId>` and the labels are `cade.role=sandbox` and `cade.run-id=<RunId>` |
| `Verifier_container_is_labelled_as_a_verifier` | a spec with `SandboxRole.Verifier` gets the label `cade.role=verifier` |
| `Container_joins_the_run_network_of_its_spec` | `NetworkMode` is the name of `SandboxSpec.Network` |
| `Adds_the_proxy_variables_to_the_command_environment` | the environment is the command variables plus the six proxy variables |
| `Proxy_variables_win_over_the_command_environment` | a proxy variable in the command is replaced by the configured value |
| `Applies_limits_without_swap_with_init` | memory and swap are equal, the CPU limit is in nano CPUs and `Init` is on |
| `Six_variables_with_the_fixed_no_proxy` | `ProxyEnvironment.For` returns the six variables with the fixed `NO_PROXY` value |

`tests/Cade.Tests/Adapters/Docker/DockerSandboxFilterTests.cs` needs no Docker and carries no trait. No test calls
`RemoveAllAsync` of `DockerSandboxRuntime`, because it would remove the sandboxes of tests that run in parallel.

| Test | What it proves |
|---|---|
| `Remove_all_filters_on_every_container_role` | `RemoveAllAsync` uses two filters, each with the one label `cade.role=sandbox` or `cade.role=verifier` and nothing else |

`tests/Cade.Tests/Adapters/Docker/DockerRunNetworksTests.cs` needs no Docker and carries no trait.

| Test | What it proves |
|---|---|
| `Run_network_is_internal_isolated_and_labelled` | the create request has the driver `bridge`, `Internal` on, exactly the gateway mode option `isolated` and exactly the label `cade.role=run-network` |
| `Filter_selects_the_run_network_role` | the list filter is the one label `cade.role=run-network` and nothing else |

`tests/Cade.Tests/Application/RunNetworkNameTests.cs` has `Network_is_named_after_the_run`, which pins the name
`cade-run-<RunId>`.

`tests/Cade.Tests/Application/RunEnvironmentTests.cs` runs `RunEnvironment` against `ScriptedSandboxRuntime` and needs
no Docker.

| Test | What it proves |
|---|---|
| `Open_creates_the_network_of_the_run` | the only runtime call is `create-network cade-run-<RunId>` and the environment names that network |
| `Dispose_removes_the_network_after_a_cancel` | the network is removed although the token of the run was cancelled before the dispose |
| `Failed_removal_is_logged_not_thrown` | a runtime that throws on removal gives one warning that names the network and the dispose does not throw |

`tests/Cade.Tests/Application/ImageReferenceTests.cs`, `SandboxNameTests.cs` and
`tests/Cade.Tests/Domain/WorkspaceLocationTests.cs` cover the value objects of the spec.

`tests/Cade.Tests/Adapters/Docker/DockerSandboxRuntimeTests.cs` runs real containers. The class carries
`[Trait("Category", "Docker")]`, and [Testing](testing.md) says what it needs. It creates one run network in
`InitializeAsync` through `TestRunNetwork`, passes it in every spec and removes it afterwards.

| Test | What it proves |
|---|---|
| `Runs_command_and_streams_stdout_and_stderr_lines` | stdout and stderr lines arrive on the right channel, in order, and the exit code is 0 |
| `Runs_with_given_limits_and_never_as_root` | the sandbox image reports the host's uid, and the container has the requested memory and CPU limits |
| `Mounts_workspace_writable_and_harness_read_only` | a file written to `/workspace` appears on the host, and a write to `/harness` fails |
| `Applies_labels_and_name` | the container has the given name, the `cade.run-id` label and `cade.role=sandbox` |
| `Remove_stops_a_running_container_and_can_repeat` | a running container is removed and a second `RemoveAsync` does not throw |
| `Failed_start_removes_the_created_container` | with a run network that does not exist, `StartAsync` throws a `DockerApiException` and no container with that name is left |
| `Container_has_no_swap_an_init_process_and_the_sandbox_network` | the created container has equal memory and swap limits, an init process and the run network of its spec |
| `Resolve_returns_the_local_image_id` | `ResolveImageAsync` returns the id that `docker inspect` shows |
| `Image_that_was_never_built_is_invalid_input` | a missing image gives `InvalidInputException` with the message that names `scripts/build-sandbox-image.sh`, and nothing is pulled |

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
| `Missing_proxy_leaves_no_network` | with a proxy container that does not exist, `CreateNetworkAsync` throws `InvalidInputException` and the network does not exist |
