# Testing

## Purpose

This page describes how the tests of `tests/Apss.Tests` are organized, how to run a part of them and what the
Docker tests need on the machine.

## How it works

`tests/Apss.Tests` is one xUnit v3 project that runs on the Microsoft.Testing.Platform runner, which
`global.json` selects. The test project is an executable, as the test project of Claushh. The folders mirror the
folders of `src/Apss.Worker`, so `Sandbox/DockerSandboxRuntimeTests.cs` tests `src/Apss.Worker/Sandbox`.

### Categories

| Category | Marked with | Needs |
|---|---|---|
| Docker | `[Trait("Category", "Docker")]` | the Docker daemon, images and the network listed below |
| Everything else | no trait | nothing outside the repository |

### Commands

Run these from the repository root.

```bash
dotnet test
dotnet test --filter-class "Apss.Tests.Sandbox.DockerSandboxRuntimeTests"
dotnet test --filter-trait "Category=Docker"
dotnet test --filter-not-trait "Category=Docker"
```

The first runs everything, the second one class, the third only the Docker tests and the fourth everything
except them. The `--filter-*` options belong to xUnit v3 on Microsoft.Testing.Platform. The VSTest option
`--filter` is not used.

### What the Docker tests need

Docker tests start real containers. They never pull an image, because Docker.DotNet does not pull when it creates a container.

| Needed | Created by |
|---|---|
| Image `apss/sandbox:2.1.340` | `scripts/build-sandbox-image.sh` |
| Images `alpine:3.25.0` and `curlimages/curl:8.24.0` | `scripts/build-test-images.sh` |
| Image `apss/fake-claude:test` | `scripts/build-test-images.sh`, which needs `apss/sandbox:2.1.340` first |
| Network `apss-sandbox` | `docker compose -f deploy/compose.yaml up -d` |

Every Docker test begins with `DockerTestEnvironment.Require(...)`, which lists the images it uses. `Require`
inspects each image and the network `apss-sandbox`. When one is missing it throws an `InvalidOperationException`
that names the script above that creates it. An image whose name starts with `apss/sandbox` points to
`scripts/build-sandbox-image.sh`, any other image to `scripts/build-test-images.sh`, and the network to the
compose command.

### Support classes

| Class | Purpose |
|---|---|
| `DockerTestEnvironment` | Checks the images and the network, see above |
| `TempRepo` | A git repository with one commit on `main`, used as a source for the mirror and workspace tests |
| `HostIds` | `Uid` and `Gid` of the test process, read from `/proc/self/status`, for tests that compare them with the user inside the sandbox image |
| `FixedClock` | A `TimeProvider` whose `GetUtcNow()` returns the value given to its constructor, so a test controls the time |
| `TempDir` | A directory `apss-test-<guid>` in the system temp directory, deleted on `Dispose` |

A Docker test names its container `apss-test-<guid>` and removes it in a `finally` block, so a failed assertion
leaves nothing behind. `AgentRunnerTests` are the exception, because `AgentRunner` names the container
`apss-run-<run id>` and removes it itself.

### Fake Claude

`AgentRunnerTests` run the agent runner against `apss/fake-claude:test`, so they use no real token and make no
outbound calls. The containers still join the network `apss-sandbox`. The image is built by
`scripts/build-test-images.sh` from `tests/Apss.Tests/FakeClaude/`.

The `Dockerfile` starts `FROM apss/sandbox:2.1.340`, so the fake agent runs in the same environment as the real one.
It removes the launcher `/home/agent/.local/bin/claude`, puts `fake-claude.sh` at that path and the two scenario
files in `/opt/fake-claude/`. The script that builds the image checks first that `apss/sandbox:2.1.340` exists and
exits with `run scripts/build-sandbox-image.sh first` when it does not. It builds with `--pull=false`, because the
`apss` namespace on Docker Hub belongs to someone else and a missing local image must never be pulled.

`fake-claude.sh` records what it received and then plays a scenario.

| File in `/workspace/.git/apss-fake/` | Content |
|---|---|
| `argv` | The arguments of the call, one per line |
| `env` | The sorted names of the environment variables, never the values |
| `script` | Written by the test before the run. It names the scenario, and `success` is the default. |

These files sit inside `.git`, so they never show up as changes of the working tree.

| Scenario | Behaviour |
|---|---|
| `success` | Prints `success.jsonl`, writes `/workspace/fake-change.txt` and exits 0 |
| `nochange` | Prints `success.jsonl` and exits 0 |
| `fail` | Prints `failure.jsonl` and exits 1 |
| `hang` | Prints the first line of `success.jsonl` and then sleeps for an hour |

`success.jsonl` has five lines, which are an init line, an assistant line with one `tool_use`, a line of plain text
that is not JSON, an assistant line with text and a successful result. `failure.jsonl` has the init line and a
result with `is_error` `true` and subtype `error_during_execution`. Any other scenario name makes the script exit
with code 2.

## Configuration

| Item | Value | Where |
|---|---|---|
| Test runner | `Microsoft.Testing.Platform` | `global.json` |
| Packages | `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` | `tests/Apss.Tests/Apss.Tests.csproj` |
| Global usings | `Xunit` and `Apss.Tests.Support` | `tests/Apss.Tests/Apss.Tests.csproj` |
| Suppressed warning | `xUnit1051`, which asks to pass a cancellation token to every call | `tests/Apss.Tests/Apss.Tests.csproj` |

## Failure modes

- A missing image or network fails the test with the message from `Require` and not with a Docker error from
  inside the test.
- A Docker daemon that is not reachable fails the first Docker call of the test with an `HttpRequestException`.
- A test that is killed before its `finally` block can leave a container named `apss-test-<guid>`, and an
  `AgentRunnerTests` test that is killed can leave one named `apss-run-r<guid>`. List them with
  `docker ps -a --filter name=apss-test-` or `docker ps -a --filter name=apss-run-` and remove them by name.
