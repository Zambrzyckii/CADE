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
| `HostIds` | `Uid` and `Gid` of the test process, read from `/proc/self/status`, for tests that compare them with the user inside the sandbox image |
| `TempDir` | A directory `apss-test-<guid>` in the system temp directory, deleted on `Dispose` |

A Docker test names its container `apss-test-<guid>` and removes it in a `finally` block, so a failed assertion
leaves nothing behind.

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
- A test that is killed before its `finally` block can leave a container named `apss-test-<guid>`. List them with
  `docker ps -a --filter name=apss-test-` and remove them by name.
