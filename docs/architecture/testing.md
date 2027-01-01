# Testing

## Purpose

This page describes how the tests of `tests/Cade.Tests` and `tests/Cade.EndToEnd` are organized, how to run a part of
them and what the Docker tests need on the machine.

## How it works

`tests/Cade.Tests` is one xUnit v3 project that runs on the Microsoft.Testing.Platform runner, which
`global.json` selects. The test project is an executable, as the test project of Claushh. The folders mirror the
projects under `src/`, so `Adapters/Local` tests `Cade.Adapters.Local` and `Application` tests `Cade.Application`.
Below such a folder a test lies in the folder of the type it tests, so `Application/Tasks/Stages` tests the types of
`src/Cade.Application/Tasks/Stages`, and a test of several types lies with their feature. A helper type that one test
class uses has a file of its own beside that class, or in a sub-folder when the class has many
(`Application/Intake/IntakeJobs`, `Application/Tasks/ScriptedStages` and `Application/Tasks/FailingPorts`). `Support`
holds the helpers that several test classes share, in one folder for each concern.
`tests/Cade.EndToEnd` is a second project of the same kind. It starts a program of CADE as a process of its own, see
[The worker program](#the-worker-program). It references `Cade.Tests` for the helpers in `Support`.

`Architecture` tests no project code, `Shared` tests files that two parts of the repository must agree on, and
`Journeys` tests the worker as a whole.

| Folder | Tests |
|---|---|
| `Domain` | `src/Cade.Domain`, such as the identifiers, the task spec, the task transitions, the secret types, the run, the review verdict and the `<Enum>Names` tables, those of `Cade.Application` included. The tests need no file, no Docker and no network |
| `Application` | `src/Cade.Application`, from the run flow, the task pipeline and the verification ladder to the outbox, intake, the night and the texts that CADE posts. Most tests need nothing, those that use a database carry the Postgres trait, those that run real containers carry the Docker trait, and the Docker test of the pipeline carries both, see [Task pipeline](task-pipeline.md#tests), [Outbox](outbox.md#tests), [Worker](worker.md#tests) and [Repository copy](repository-copy.md#tests) |
| `Adapters/ClaudeCode` | `src/Cade.Adapters.ClaudeCode`, its command line, its parser and the recorded runs, which the test project copies from `Adapters/ClaudeCode/Recordings/*.jsonl` to its output. No test needs Docker |
| `Adapters/Docker` | `src/Cade.Adapters.Docker`. The tests of the container and network settings, the filters, the errors and the options need no Docker and carry no trait, and those of the sandbox runtime, the run network and the sidecars run real containers and carry the Docker trait |
| `Adapters/GitHub` | `src/Cade.Adapters.GitHub`, its clone URL, push target, pull requests, issues, items, checks and errors. The API answers from a `StubGitHubServer` on the loopback address, so no test needs Docker or network |
| `Adapters/Kafka` | `src/Cade.Adapters.Kafka`, that the module extension replaces the port only with servers, that a broker that is away holds no caller and the wire format. They need no Docker and no broker |
| `Adapters/Local` | `src/Cade.Adapters.Local`, the secrets file, the files of a run, the paths, the harness, the git mirrors and workspaces with their commit, scan and push, and the package lock comparison. The tests work on temporary directories and a `TempRepo` and need no Docker and no network |
| `Adapters/OpenTelemetry` | `src/Cade.Adapters.OpenTelemetry`, the registration of the SDK and the export of finished spans to the span store, which a failing or hanging store must not hold up, see [Telemetry](telemetry.md). They need no Docker and no network |
| `Adapters/Postgres` | `src/Cade.Adapters.Postgres`. The tests of the module extension, of the two codecs and of the Npgsql errors need no database, and those of the migrator, the queue, the ledgers, the stores and the reads run against `cade-postgres` and carry the Postgres trait, see [Database](database.md#tests), [Task queue](task-queue.md#tests) and [Outbox](outbox.md#tests) |
| `Worker` | `src/Cade.Worker`, its command line, task file, options and composition, which mostly need no database. The worker loops, the three commands and one `enqueue` with a valid configuration run against `cade-postgres` and carry the Postgres trait, see [Worker](worker.md#tests) |
| `Panel` | `src/Cade.Panel`, the guards of the host, what each route serves, writes and refuses, and a few rules of the answers that need no database. The other tests run against `cade-postgres` and carry the Postgres trait, see [Panel](panel.md#tests) |
| `Journeys` | The worker as a whole, from an issue on GitHub to a merged pull request and from a night sweep to a filed issue. The tests run against `cade-postgres` and carry the Postgres trait, see [Journeys](#journeys) |
| `Shared` | The values of `deploy/cade.env` and their copies, the agreement of the shell scripts with the worker on secrets files and token patterns (needs `bash` and `base64`), the push hook reader (needs `node`), the real `harness/` files, the issue form, the pull request template and `cade-check`. The test of `cade-check` runs it in a `cade/fake-claude:test` container and carries the Docker trait |
| `Architecture` | no worker code. It holds the solution rules, see below |

### Cancellation tokens

The xUnit analyzer `xUnit1051` is on, and `TreatWarningsAsErrors` turns its warning into a build error. It flags a
call inside a test method that accepts a `CancellationToken` and leaves it out. Such a call passes
`TestContext.Current.CancellationToken`, for example `File.ReadAllTextAsync`, `Task.WaitAsync`, the Docker.DotNet
inspect calls and the test helper `RunScenario.RunTaskAsync`. The token ends the call when the test run is cancelled or
the test times out.

The analyzer does not check a token that the call passes explicitly, and it does not check code outside test methods,
such as `DockerTestEnvironment`. Those tokens stay as written. Many tests pass `CancellationToken.None`, for example
to the sandbox runtime and to the stores, and a test that checks cancellation passes its own token source.

### Categories

| Category | Marked with | Needs |
|---|---|---|
| Docker | `[Trait("Category", "Docker")]` | the Docker daemon, images and the network listed below |
| Postgres | `[Trait("Category", "Postgres")]` | the service `cade-postgres` and the password file, see below |
| Everything else | no trait | nothing outside the repository |

### Commands

Run these from the repository root.

```bash
dotnet test
dotnet test --filter-namespace "Cade.Tests.Adapters.Docker"
dotnet test --filter-trait "Category=Docker"
dotnet test --filter-trait "Category=Postgres"
dotnet test --filter-not-trait "Category=Docker"
dotnet test --project tests/Cade.EndToEnd/Cade.EndToEnd.csproj --explicit on
```

The first runs everything but the test of the worker program, the second the tests of one folder, the third only the
Docker tests, the fourth only the Postgres tests, the fifth everything except the Docker tests and the sixth the test of
[the worker program](#the-worker-program). The first four start containers, so the sixth must not run beside them. The
`--filter-*` options belong to xUnit v3 on Microsoft.Testing.Platform. The VSTest option `--filter` is not used.

### What the Docker tests need

Docker tests start real containers. They never pull an image, because Docker.DotNet does not pull when it creates a container.

| Needed | Created by |
|---|---|
| Image `cade/sandbox:2.1.356` | `scripts/build-sandbox-image.sh` |
| Image `alpine:3.25.0` | `scripts/build-test-images.sh` |
| Image `curlimages/curl:8.24.0` | `scripts/build-test-images.sh` |
| Image `postgres:17.11` | `docker compose -f deploy/compose.yaml up -d --wait`, because the service `cade-postgres` pulls it |
| Image `cade/fake-claude:test` | `scripts/build-test-images.sh`, which needs `cade/sandbox:2.1.356` first |
| Container `cade-proxy`, for the run networks of the Docker tests | `docker compose -f deploy/compose.yaml up -d --wait` |

Every Docker test calls `DockerTestEnvironment.Require(...)`, which lists the images it uses. A scenario test calls it
through `RunScenario.RunTaskAsync`, and a pipeline test through `RunScenario.Services`. `Require`
inspects each image and the container `cade-proxy`. When an image or the container is missing, or the container is not
running, it throws an `InvalidOperationException` that names the script or command above that fixes it. An image whose
name starts with `cade/sandbox` points to `scripts/build-sandbox-image.sh`, `postgres:17.11` and the proxy container to
the compose command, and any other image to `scripts/build-test-images.sh`.

### What the Postgres tests need

A Postgres test needs the service `cade-postgres` and the file `postgres.env`. Both come from the section "Database" of
[Setup](../operations/setup.md#database) and `docker compose -f deploy/compose.yaml up -d --wait`. Every such test gets
its own database from `PostgresTestDatabase`, so no test sees the rows of another and the order does not matter. The
class creates `cade_test_<32 hex digits>`, migrates it and drops it with `drop database ... with (force)` when the test
ends. When the password file does not exist it throws an `InvalidOperationException` that names the section
"Database" of the setup page. When the server refuses the connection it throws one that names
`docker compose -f deploy/compose.yaml up -d --wait`. A wrong password is not turned into either message, and the
`PostgresException` with state `28P01` reaches the test.

The run network tests use the curl image for their probes, and `scripts/check-egress.sh` needs it too. That script
pulls the image when it is missing, and `scripts/build-test-images.sh` also pulls it.

### Support classes

| Class | Purpose |
|---|---|
| `DockerTestEnvironment` | Checks the images and the proxy container, see above. `ProxyContainer` is the name `cade-proxy` that the run network tests and the command line fixtures set |
| `TestImages` | The constants `Sandbox`, `FakeClaude`, `Alpine`, `Curl` and `Postgres`. Every Docker test names an image through them and never spells the image string |
| `NetworkProbe` | Runs one container `cade-probe-<guid>` with the label `cade.role=probe` on a run network, with no proxy variables. `RunAsync` waits for it, removes it and returns the exit code and the stdout. `StartAsync` returns the running probe, which removes itself on dispose and reports its address on a network |
| `TestRunNetwork` | Creates a run network for a fresh run id through a real `DockerSandboxRuntime` and removes it on dispose. `NewRuntime` and `NewName` build a runtime with a given proxy container and a fresh network name |
| `RepositoryRoot` | `Path` is the folder that holds `Cade.slnx`, found by walking up from `AppContext.BaseDirectory`. It throws an `InvalidOperationException` when no parent holds that file |
| `TempRepo` | A git repository whose `HEAD` points at `main`, used as a source for the mirror and workspace tests. `TempRepo.Create()` makes one commit (`README.md`) and `TempRepo.Create(bare: true)` makes a repository with no commit. `Commit` and `CreateBranch` add more |
| `HostIds` | `Uid` and `Gid` of the test process, read from `/proc/self/status`, for tests that compare them with the user inside the sandbox image |
| `FixedClock` | A `TimeProvider` whose `GetUtcNow()` returns the value given to its constructor, so a test controls the time. Its timers are real, so a timeout of one second takes one second |
| `TestStorage` | Builds a `StorageLayout` under a data root, a `WorkspaceRequest` for a source repository, with the origin `FromBase` unless the test gives another, and a ready `Workspace` through `GitWorkspaceStore`, for the tests that need a workspace |
| `PostgresTestDatabase` | A fresh migrated database on `cade-postgres` for one test, see above. `DataSource` is built through `PostgresDataSourceFactory.Create`, so Dapper maps underscored column names whichever test runs first. `CreateAsync(migrate: false)` leaves the database empty for the migrator tests, and `ConnectionString` names the database for a host that is built from settings |
| `TempDir` | A directory `cade-test-<guid>` in the system temp directory, deleted on `Dispose` |
| `SpyRuntime` | An `ISandboxRuntime` named `spy`. It records the name of every call and throws `InvalidOperationException` on each one, except `ResolveImageAsync`, which returns the image id `sha256:spy` and is not counted as a start, `RemoveAllAsync`, which returns `RemovableSandboxes` (0 unless a test sets it), and `RemoveAllNetworksAsync`, which returns `RemovableNetworks` (0 unless a test sets it). `StartCalls` counts the starts, so a test proves that no container was started |
| `FixedCommitAuthor` | An `ICommitAuthorSource` that returns the `CommitAuthor` given to its constructor, so `RunScenario` needs no git config |
| `StubRunKind` | A `RunKindDefinition` with the `RunKind` and the steps given to its constructor. It serves the requests whose runs record its kind and has the shape that `StubRunKind.ShapeOf` gives that kind, the shape of `ReviewKind` for `RunKind.Review`, the shape of `PlanKind` for `RunKind.Plan`, the shape of `SweepKind` for `RunKind.Sweep`, the shape of `TriageKind` for `RunKind.Triage` and the shape of `ImplementKind` for every other kind. It throws `NotSupportedException` when asked for a prompt. The tests of the step lists use it, the tests of the intake jobs build their `HarnessPreflight` from one for each of the six registered kinds, and the tests of the step lists and of the agent runner take the shape of a `RunContext` from `ShapeOf` |
| `FakeRoleSettingsStore` | An `IRoleSettingsStore` that keeps rows and defaults in memory by the rules of [the contract of the port](role-settings.md#the-contract-of-the-port). `Add(role, values)` stores a row without a basis. The run scenarios and the tests of the night runs put it in with `ConfigureServices` |
| `RecordingJobLedger` | An `IJobLedger` that records the budget of each run start in `StartedBudgets` and the budget and the cost of each recorded cost in `Costs`. It runs the action given to its constructor when a run start is recorded and throws `NotSupportedException` from every other member. The tests of the night runs use it |
| `SampleRun` | Builds a `RunIdentity`, a `RunProvenance`, an `AgentTelemetry`, a `RunResult` and a `RunRecord` with fixed values, so the record and pull request body tests share one sample run. `Record` takes an outcome and the errors, and its default outcome is `Committed`. `Report` wraps a record in a `RunReport` with or without an agent result, and with `SaveResult.Saved` or, when `recordSaved` is false, `SaveResult.NotSaved` whose reason is the last of the given errors. `Task`, `Workspace`, `NewRun` and `Prepared` build the inputs of a run for the entity, pipeline and provenance tests, and `Request(kind)` builds an `ImplementRequest`, or a `FixRequest` or `ReviewRequest` of round 1 with sample input. `Profile()` is the `AgentProfile` that the pipeline tests put on their `RunContext`. `Lease()` is the lease of a request built by hand, and `Events()` is a `RunEventPublisher` that publishes nothing. `VerifiersJson` is the sample `verifiers.json` that the harness repositories of `RunScenario` and `CommandLineFixture` commit, and `Verification()` is the `VerificationRules` that `Prepared` carries, with no sidecars |
| `ScriptedSandboxRuntime` | An `ISandboxRuntime` named `scripted` that plays a scenario of `fake-claude.sh` in process, see [Run scenarios](#run-scenarios) |
| `CommittedWorkspace` | `CreateAsync(services, file, content, ct)` creates a workspace of `test/sample` through the `IWorkspaceStore` of a `RunScenario`, writes the file and commits it through `IWorkspaceGit`. It returns the workspace and the commit, for the tests of the verifier runner and of the push |
| `LadderSamples` | Builds a `FileChange`, a `CheckResult` and a `LadderEvidence` with defaults, for the tests of the ladder rungs. The evidence carries `SampleRun.Task()` and `SampleRun.Verification()` unless a test gives its own `task` or `project`, and the pending scenario text at the base and at the head when a test gives `pendingAtBase` and `pendingAtHead` |
| `CapturingLogger<T>` | An `ILogger<T>` that keeps the level, the formatted message and the exception of every entry in `Entries`, for a test that checks what was logged |
| `RecordingRunEvents` | An `IRunEvents` that keeps every event in `Published`, and throws instead for an event that the function given to its constructor picks |
| `ScriptedSpanStore` | An `ISpanStore` that keeps every batch it was given in `Batches`, safe for several threads, and then does what the function given to its constructor does |
| `MovableClock` | A `TimeProvider` whose `GetUtcNow()` returns the start given to its constructor until `Advance` moves it, so a test passes a pause without waiting. Its timers are real |
| `CommandLineFixture` | The driver of the command line tests, see [Command line](#command-line) |
| `RunScenario`, `ScenarioResult`, `WorkspaceState` | The driver of the run scenarios, see [Run scenarios](#run-scenarios) |
| `PipelineFixture` | The driver of the task pipeline tests, see [Task pipeline](#task-pipeline) |
| `PanelFixture` | A panel started as `Program.cs` starts it, on a free port with a fresh `PostgresTestDatabase`, a secrets file path that does not exist, a client folder with an `index.html` and a script, and settings that would move the listener. `Client` is an `HttpClient` on the panel, `ClientRoot` the client folder and `Database` the trial database, see [Panel](panel.md#tests) |
| `JourneyFixture`, `RunningWorker`, `ShiftedClock`, `GitHubStandIn` | The driver of the journeys, see [Journeys](#journeys) |
| `TestCertificate`, `SandboxLeftovers` | A certificate for a `GitHubStandIn` that answers over https, and the search for sandboxes that a starting worker would remove, see [The worker program](#the-worker-program) |
| `StubGitHubServer` | An `HttpListener` on `http://127.0.0.1:<free port>/` that stands in for the GitHub API in adapter tests. Octokit sends every request for a base address other than github.com under `/api/v3/`, so the stub removes that prefix. `Start()` returns it, `BaseAddress` is what a test gives to `GitHubOptions.ApiBaseUrl`, and the host is built directly because only the module checks for https. `Answer(method, path, status, json)` registers a route, keyed by the method and the unescaped path after the prefix, such as `/user`. Every request is kept in `Requests` as a `StubRequest` with the method, the path, the raw query, the `Authorization` header, the body and the raw target, which is the target as it came over the wire with the prefix and the query. A request for an unknown route or for a path outside `/api/v3/` gets a 404 with `{"message":"Not Found"}`. `DisposeAsync` closes the listener |
| `FakeRepositoryHost` | An `IRepositoryHost` over a remote path given to its constructor. `CloneUrl` and `PushTarget` return that path with no credentials. It keeps its open pull requests by head and base. `FindOpenPullRequestAsync` returns the first pull request with the head, and with the base when one is given, that has no state other than open, or `null`. `CreatePullRequestAsync` keeps the draft in `Created` and the GitHub token it received in `CreateTokens`, numbers the pull requests from the shared counter, which starts at 1, returns `https://example.invalid/pr/<n>` and opens it with the body of the draft. `UpdatePullRequestBodyAsync` replaces the body and adds the number and the new body to `Updated`. `BodyOf(head)` returns the body of the open pull request of an agent branch. The issue members keep their state in memory. `TokenUser` is the user that `IdentityAsync` returns and defaults to `HostUser(1, "owner")`. `AddIssue` adds an issue under the number it carries and moves the counter that pull requests also use past it, so an issue and a pull request never share a number, and with no issue added the first pull request is number 1. `SetIssueState` closes or reopens an issue. `AddComment` adds a comment as if it were on GitHub, and `AddReview` and `AddReviewComment` do the same for a review and a review comment of a pull request, which `ListReviewsAsync` and `ListReviewCommentsAsync` return. `Comments(number)` returns the bodies that `CreateCommentAsync` was asked to post, markers included, and a posted comment is also found by `FindCommentAsync` and `ListCommentsAsync`. `LabelsOf(number)` returns the labels of an issue or a pull request, which `AddLabelsAsync` and `RemoveLabelsAsync` change. `CreateIssueAsync` adds an open issue with the next number of the shared counter, the `TokenUser` as its author and the labels of the draft, keeps it in `CreatedIssues` and returns its number. `CloseIssueAsync` closes the issue and adds its number to `ClosedIssues`. `ListOpenIssuesAsync` keeps the open issues with the label and the login of the creator, or every one with the label when `IgnoreCreatorFilter` is set, so a test can check the author check of the caller. Its overload without a label and a creator keeps every open issue. `FindIssueByMarkerAsync` returns the lowest number of an issue of `TokenUser` whose body contains the marker, open or closed, and skips a pull request. `Calls(member)` counts the calls of an issue member or of `FindOpenPullRequestAsync` by its name, such as `nameof(IRepositoryHost.ListOpenIssuesAsync)`, and `Fail(member, repository, message)` makes that member throw an `InvalidOperationException` for the repository, or for `IdentityAsync` with a `null` repository. `IssueOf(number)` gives an issue with its labels and counts no call, which `FakeItemHost` reads. A test needs no GitHub |
| `FakeItemHost` | An `IItemHost` over the `FakeRepositoryHost` given to its constructor. `Add(repository, item)` keeps an item of a repository and adds it to that host as an issue, so its state and labels are those of the host and a close or a label through either double shows through both. A merged item stays merged. `MergePullRequestAsync` makes the item merged and closes it in the host, whose `PullRequestSnapshotAsync` then answers merged with the given head, which the double does not compare with the head of the item. `FailMerge(message)` makes the next merge throw `StateChangedException` with the message. `ClosePullRequestAsync` closes the item, and for one with a detail `PullRequestSnapshotAsync` then answers closed. `AddOwnerLabelsAsync`, `RemoveOwnerLabelsAsync` and `AddStartLabelAsync` change the labels of the host without regard to case. The host keys its issues by number alone, so two repositories of one test use different numbers. `ListOpenItemsAsync` and `ListChangedItemsAsync` give a pull request without its detail, and `ListOpenPullRequestsAsync` and `FindItemAsync` keep it. `LastChangedSince` is the time that `ListChangedItemsAsync` was last asked from. `SetLabels` sets the labels of a repository. `ChecksOfAsync` gives the status of `SetChecks`, `none` for a commit without one, and throws `UnavailableException` after `FailChecks`. `Calls(member)` counts the calls of a member, and `Fail(member, repository, message)` makes it throw an `InvalidOperationException` for that repository, or for every repository with `null` |
| `FixedStateLedger` | An `IDeliveryLedger` in `tests/Cade.Tests/Application/Outbox/PullRequests/` for the handlers of a pull request. `FindTaskStateAsync` answers with its `State`, which is null until a test sets it, and every other member throws `NotSupportedException` |

Every Docker test that starts a container names it after its run id. An agent container is `cade-run-<run id>` from
`SandboxName.For`, a check container is `cade-run-<run id>-check-<name>` from `SandboxName.ForCheck` and a sidecar
container is `cade-run-<run id>-sidecar-<name>` from `SandboxName.ForSidecar`, which the Docker tests of the verifier
start. The run id of an agent run is `<task id>-<UTC yyyyMMddHHmmss>`. The task id is `t<guid>` in the tests of the
sandbox runtime, `r<guid>` in the tests of the agent runner, the id of the task file in the Docker run scenarios and
`pipeline-docker` in the Docker test of the pipeline. The Docker tests of the verifier run verifier runs of the task
`t1` from `SampleRun.Task()`, whose ids end in `-verify-1` (`<task id>-<UTC yyyyMMddHHmmss>-verify-<n>`), and
`SandboxSession` removes their check containers. The tests of the sandbox runtime remove their containers in a
`finally` block, so a failed assertion leaves nothing behind. In the tests of the agent runner and in the Docker run
scenarios, `SandboxSession` removes the container itself.

### Architecture

`tests/Cade.Tests/Architecture` checks the project layout of the solution, one rule of the local adapter, the paths that
the docs name and the readability rules of the code. The dependency rules compare every project file under `src/` and
every compiled assembly with the table `ProjectRules.All`. No project may set a package version, the shared build files
declare no references and `Cade.slnx` lists every project. The rule of the local adapter is described below. Every path
which `CLAUDE.md` or a page under `docs/` names must exist. The tests under `tests/Cade.Tests/Architecture/Readability`
keep the readability rules that the Conventions state under
[Structure and folders](conventions.md#structure-and-folders) and [Comments](conventions.md#comments) for every project
of `ProjectRules.All`, for `tests/Cade.Tests` and for `tests/Cade.EndToEnd`. They keep the first three rules under
[Statements](conventions.md#statements) for the projects of `ProjectRules.All` only. These tests have no Docker trait,
so they run in the fast set. A row of `ProjectRules.All` changes only when the dependency rules change, never to make
a build pass. The rules, the table and the tests are described in [Solution](solution.md).

### Workspace git trust

The agent can write the workspace's `.git`, so nothing in `Cade.Adapters.Local` opens it, and only `OwnedGitDirectory` opens
an orchestrator git directory. Two tests keep that rule, see [Git delivery](git-delivery.md).

The first is the trust theory in `tests/Cade.Tests/Adapters/Local/WorkspaceGit/`. It has 6 rows, the violations
`core_worktree`, `git_file`, `symlinked_git_directory`, `alternates`, `commondir` and `symlink_inside_git`.
Each row changes the agent's `.git` of a workspace that has a pending file and expects `CommitChanges`, `FindSecret` and
`PushBranchAsync` to work on the true files. It checks the commit, the secret scan and the ref on the remote. It then
compares a snapshot of `HEAD`, `packed-refs` and `refs/` of the agent's git directory and of the repositories the
violation points at with the snapshot from before the call.

The second, in `tests/Cade.Tests/Architecture`, reads the compiled IL of `Cade.Adapters.Local` with framework
reflection. For every type (nested and compiler generated types included) and every method and constructor declared on
it, it walks the bytes
with a table built from `System.Reflection.Emit.OpCodes`, skips each operand by its type and resolves each method token
with `Module.ResolveMethod`. A `LibGit2Sharp.Repository` constructor adds the outermost declaring type, so a lambda or
an async method counts for the type that wrote it. The test fails and names each type that is not one of the five
allowed ones. It sees every source form of a construction, and it does not see a construction through reflection or
which path an allowed type passes. A test beside it requires the scan to find `OwnedGitDirectory`, so a scan that sees
nothing cannot pass.

### Shared values

`deploy/cade.env` holds the values that scripts, the worker settings, the panel settings and the tests must agree on.
The tests of shared values in `tests/Cade.Tests/Shared` parse it and compare it with the copies. Each assertion message
names the file and both values, for example `appsettings.json has <a>, deploy/cade.env has <b>`. They have no Docker
trait, so they run in the fast set.

| Copies | What is compared |
|---|---|
| Sandbox image | `Cade:Sandbox:Image` in `src/Cade.Worker/appsettings.json` with `SANDBOX_IMAGE_NAME` and `CLAUDE_CODE_VERSION` joined by a colon |
| Proxy | `Cade:Docker:ProxyUrl` with `PROXY_URL`, and `Cade:Docker:ProxyContainer` and `DockerTestEnvironment.ProxyContainer` with `PROXY_CONTAINER` |
| Test images | the five `TestImages` constants with the sandbox image, `FAKE_CLAUDE_IMAGE`, `ALPINE_IMAGE`, `CURL_IMAGE` and `POSTGRES_IMAGE` |
| Proxy container of compose | `deploy/compose.yaml` must contain the line `container_name: <PROXY_CONTAINER>` and no `cade-sandbox` |
| Probe network of the scripts | `scripts/lib/docker.sh` must contain `--driver bridge`, `--internal`, the gateway option of `DockerRunNetworks` with its value and `--label "$ROLE_LABEL=$RUN_NETWORK_ROLE"`, and `RUN_NETWORK_ROLE` and `ROLE_LABEL` must equal `DockerRunNetworks.Role` and `DockerContainerFactory.RoleLabel` |
| tmux pin | `TMUX_VERSION` in `deploy/cade.env` looks like a tmux release, `TMUX_SHA256` is 64 lowercase hex digits |
| Image stages | the stages `tmux` and `tools` of `harness/image/Dockerfile` start from `mcr.microsoft.com/dotnet/sdk:10.0-resolute`, and the final stage starts from `tools` |
| Postgres image of compose | `deploy/compose.yaml` must contain the line `image: <POSTGRES_IMAGE>` |
| Claushh verification files | `harness/projects/claushh/verifiers.json` and `sidecars.json` read through `GitHarness` give the four check names, no architecture checks, no specification and one sidecar with the variable `CLAUSHH_TEST_DATABASE` |
| Claushh sidecar image | the image of the Claushh sidecar in `harness/projects/claushh/sidecars.json` with `POSTGRES_IMAGE` |
| Secret keys | the keys of the `RequiredSecret` registrations of a host composed with the module extensions with `CADE_SECRET_KEYS` |
| Offered models | the `Model` of each of the five role sections in `appsettings.json` of the worker with `RoleValueChecks.OfferedModels` |
| Database of the panel | `Cade:Postgres:ConnectionString` in `src/Cade.Panel/panelsettings.json` with the one in `appsettings.json` of the worker |
| Panel port | `Cade:Panel:Port` in `panelsettings.json` with `PANEL_PORT` |
| Night run limit | `Cade:Panel:NightRunLimitSeconds` with the larger `TimeoutSeconds` of `Cade:Sweep` and `Cade:Triage` in `appsettings.json` |

`Cade:Panel:NightRunLimitSeconds` is the lower bound of the [night run limit](panel.md#the-night-run-limit). The two
files still agree, because on a database where no worker recorded its values the panel has only that key to go by.

### Command line

`CommandLineFixture` builds a content root with a valid nested `appsettings.json` whose paths point into temporary
directories, a secrets file, a database password file with a fake password, a task file, a harness repository and a bare
remote that holds `main`. The harness repository holds the project instructions, `verifiers.json`, `policy.json`, the six prompt templates, the review skill and the plan skill of `test/sample`, and `WriteHarnessFile` replaces a file of it on disk. The connection string points at a database that does not exist, so the tests that stay away
from the database never connect. `UseDatabase` points it at a `PostgresTestDatabase` and at the real password file. `Set` changes one
key of the settings file and `WriteAppsettings` replaces the whole file, so a test never sets an environment variable.
The console logger is switched off in that file, so the test output stays clean. `RunAsync(args, replace)` builds the
host the way `Program.cs` does, from `Host.CreateEmptyApplicationBuilder`, with the same list of modules. Copies of that
list live in the fixture, in the composition test in `tests/Cade.Tests/Worker/` and in the test of the secret keys in
`tests/Cade.Tests/Shared/`, so a new module needs a line in each. It then replaces the sandbox runtime with a
`ScriptedSandboxRuntime`, the repository host with a `FakeRepositoryHost`, the commit author with a `FixedCommitAuthor`
and the `CommandOutput` with two `StringWriter`s. The `replace` action runs last and can swap any of them. The result is
the exit code and the text of stdout and stderr.

| Area | What is checked |
|---|---|
| Arguments | the options of the three commands, the priority that defaults to 0 and must be an integer, and a repeated option |
| Exit codes and output | exit 2 with the usage line, also with a malformed `appsettings.json`, exit 3 for a malformed or unreadable file, every retired key, a value that cannot be converted, a missing or an invalid task file with one stderr line and no stack trace, the console logger on stderr, the two configuration sources, which must be the only ones, and a `LeaseLostException` printed as one line. These need no database |
| A broken harness | `enqueue` with a harness file that breaks a rule exits with 3, prints one stderr line that names the file and stops before the migrator runs, so it needs no database |
| The commands on a database | `enqueue` printing `queued` and then `already exists`, storing the priority and the base branch, and refusing what would not run with nothing inserted, `retry` for each of its three answers, and `worker` migrating an empty database, recording the values of its roles there and exiting with 3 when its startup sweep fails. Each test uses a database of its own |
| Options | a bad value exits with 3 and names the key, several bad values are all reported, and `enqueue` with a valid configuration runs against a test database |
| Composition | every port resolves from the module extensions including the Postgres ones, the worker loops are registered only for the command `worker`, and `AddGitWorkspaces` without `AddFileStorage` fails at composition |

### Fake Claude

The tests of the agent runner and the Docker run scenarios run the agent against `cade/fake-claude:test`, so they use
no real token and make no outbound calls. Each container joins the run network of its run. The image is built by
`scripts/build-test-images.sh` from `tests/Cade.Tests/FakeClaude/`.

The `Dockerfile` starts `FROM ${SANDBOX_IMAGE}`, and the build script passes `SANDBOX_IMAGE` as a build argument, so
the fake agent runs in the same environment as the real one. It removes the launcher `/home/agent/.local/bin/claude`, puts `fake-claude.sh` at that path and the
files `success.jsonl`, `failure.jsonl`, `review-approve.jsonl`, `review-findings.jsonl`, `plan-split.jsonl`,
`sweep-findings.jsonl`, `slow.jsonl`, `document.md`, `document-hostile.md`, `document-token.md` and `paging.png` in
`/opt/fake-claude/`. The script that builds the image checks first that `cade/sandbox:2.1.356` exists and
exits with `build-test-images.sh: run scripts/build-sandbox-image.sh first` when it does not. It builds with `--pull=false`, because the
`cade` namespace on Docker Hub belongs to someone else and a missing local image must never be pulled.

`fake-claude.sh` first reads `CADE_RUN_KIND`, which every agent sandbox carries next to `CADE_PROJECT` with the name of
the run kind, `implement`, `fix`, `review`, `plan`, `sweep` or `triage`, see [Agent run](agent-run.md#runner). For `plan` it prints
`plan-split.jsonl` and exits 0 before it touches `/workspace`. For `sweep` it copies `sweep-findings.jsonl` to
`/handoff/findings.jsonl`, prints `success.jsonl` and exits 0, also without touching `/workspace`. For `triage`
it reads the ids from the lines `### Finding <id>` of its prompt, because the database gives them. It files the first
finding with a fixed issue and rejects the others, puts these verdicts into the result line of `success.jsonl` and exits 0.
Then it looks for
`--json-schema` among its arguments, as the fallback for a review run without the variable. A run that asks for a verdict is
a review run, which has no workspace, so the script then prints a recorded review and exits 0 before it touches
`/workspace`. Every other call
records what it received and then plays a scenario. The name `CADE_RUN_KIND` shows up in the `env` file of an implement
or fix run.

| File in `/workspace/.git/cade-fake/` | Content |
|---|---|
| `argv` | The arguments of the call, one per line |
| `env` | The sorted names of the environment variables, never the values |
| `script` | Written by the test before the run. It names the scenario. |

These files sit inside `.git`, so they never show up as changes of the working tree.

The scenario comes from `/workspace/.git/cade-fake/script` first. When that file does not exist, it comes from
`/workspace/.cade-fake-script`. When that does not exist either, it comes from the first line of the prompt that is
exactly `cade-fake-script: <word>`, and it is `success` when the prompt holds no such line. The second file exists because
`RunService` creates the workspace itself, so `RunScenario` cannot write into its `.git` before the run. It commits
`.cade-fake-script` to the source repository instead, and the clone brings it into the workspace. It is tracked in the
base commit, so it never counts as a change.

The line of the prompt picks a scenario for one task, with no file in its repository. The task, fix and continue
templates show the text of the task with its own lines, so a trial writes that line into the text of the issue.

A review run has no workspace to read a scenario from, so its prompt picks the answer. `fake-claude.sh` prints
`review-findings.jsonl` when the prompt, which is the argument of `-p`, holds a line that is exactly
`cade-fake-review: findings`, and `review-approve.jsonl` otherwise. The review template shows the text of the task with its
own lines, so a trial writes that line into the text of the issue.

| Scenario | Behaviour |
|---|---|
| `success` | Prints `success.jsonl`, writes one line that names the branch to `/workspace/fake-change.txt` and exits 0 |
| `nochange` | Prints `success.jsonl` and exits 0 |
| `question` | Prints `success.jsonl`, writes a question of two lines to `/handoff/question.md` and exits 0. It changes nothing in the workspace and asks again in every later run |
| `many` | Prints `success.jsonl`, writes one line that names the branch and the run kind to each of the seven files `/workspace/fake-change-1.txt` to `/workspace/fake-change-7.txt` and exits 0. The seven files break a size limit of six production files, the limit of the sample project and of Claushh, and the limit of five of the playground |
| `leak` | Writes the value of `$CLAUDE_CODE_OAUTH_TOKEN` to `/workspace/leak.txt`, prints `success.jsonl` and exits 0. It makes the secret scan find a token in the commit |
| `fail` | Prints `failure.jsonl` and exits 1 |
| `hang` | Prints the first line of `success.jsonl` and then sleeps for an hour |
| `slow` | Prints the nine lines of `slow.jsonl` with five seconds between two lines, writes the file of `success` and exits 0 |
| `document` | Does what `success` does, copies `document.md` to `/handoff/document.md` and copies `paging.png` to `/handoff/pictures/paging.png` |
| `document-hostile` | Does what `success` does and copies `document-hostile.md` to `/handoff/document.md`. Its text holds tags, links, pictures and diagrams that name other hosts |
| `document-token` | Does what `success` does and writes `document-token.md` to `/handoff/document.md`, with `@CLAUDE_TOKEN@` and `@MADE_UP_TOKEN@` replaced as in `slow` |
| `document-large` | Does what `success` does and writes a `/handoff/document.md` of 70,000 bytes, each the letter `a` |
| `document-other-kind` | Does what `success` does, copies `document.md` to `/handoff/document.md` and writes the line `this is no picture` to `/handoff/pictures/paging.png` |
| `document-link` | Does what `success` does, copies `document.md` to `/handoff/document.md` and makes `/handoff/pictures/paging.png` a link to `/etc/hostname` |

Both players, `fake-claude.sh` and `ScriptedSandboxRuntime`, know the six `document` scenarios.

The script reads the branch from `/workspace/.git/HEAD`. The content differs where a second run has to change something.

- Two tasks with `success` write different lines, because each task has its own branch. The second one still changes the
  file when its base already holds the merged file of the first.
- A later run on the same branch with `success` writes the same line, so a continuation of a pull request changes nothing.
- An implement run and a fix run with `many` write different lines on the same branch, because the line names
  `CADE_RUN_KIND`. The fix round then makes a commit and the size limit stops the task. With equal lines the task would
  end with `fix round 1 made no changes`.

`review-approve.jsonl` is the recording of a real review run, with the verdict `approve`. `review-changes.jsonl` is the same
recording with the verdict `request_changes` and the reason `Add the missing test for the empty list`, and `review-none.jsonl` is the same recording with no `structured_output`.
`review-findings.jsonl` is the same recording with one finding, `The readme names a command that no longer exists`, and the
path `README.md`. `review-approve.jsonl` and `review-findings.jsonl` are copied into the image. The other two are read by
`ScriptedSandboxRuntime` only. `plan-split.jsonl` is the
same recording with a split as the answer, in the `StructuredOutput` tool call, in `result` and in `structured_output`.
The split has two `chore` children for the playground, `Add a greeting line to the readme` and
`Add a farewell line to the readme`, each with a goal and two criteria, and the second depends on the first. It is copied
into the image.

`sweep-findings.jsonl` is no recording. It is a findings file with two lines, as [Harness](harness.md#the-findings-file)
describes it. The first is a finding on the readme with a path. The second has no path, and its text holds a line
`### Goal`, which must open no section when the text reaches an issue.

`success.jsonl` has five lines, which are an init line, an assistant line with one `tool_use`, a line of plain text
that is not JSON, an assistant line with text and a successful result. `failure.jsonl` has the init line and a
result with `is_error` `true` and subtype `error_during_execution`. Any other scenario name makes the script exit
with code 2.

`slow.jsonl` is no recording. It has nine lines, which are the init line of `success.jsonl`, a text, a `Bash` call with a
`command`, its result, a text, an `Edit` call with a `file_path`, its failed result, a text and the result line of
`success.jsonl`. The first text holds `@CLAUDE_TOKEN@`, which is replaced by the value of `CLAUDE_CODE_OAUTH_TOKEN`
when the scenario plays. The command holds `@MADE_UP_TOKEN@`, which is replaced by a made-up value in the form of a
classic GitHub token. The script and `ScriptedSandboxRuntime` each join that value from two parts, so no file holds it
as one string that a secret scan matches.

### Run scenarios

The run scenarios in `tests/Cade.Tests/Application/Runs/` are the executable specification of a run. Each test name is
a sentence about a run, and each body has three parts. It sets up one `RunScenario`, runs one task and checks the
`ScenarioResult`. No Gherkin package is used. The scenarios run the real `RunService`, the real steps, the Local
adapters and the Claude Code adapter on temporary directories, and replace only the sandbox, the repository host and
the commit author, so the core suite needs no Docker.

```csharp
await using var scenario = RunScenario.InProcess().AgentChangesNothing();

var run = await scenario.RunTaskAsync();

Assert.Equal(RunOutcome.NoChanges, run.Outcome);
Assert.Equal(WorkspaceState.Deleted, run.Workspace);
```

`RunScenario` holds the setup. It creates a harness repository with the six prompt templates, the project instructions, the review skill, the plan skill, `policy.json` and `verifiers.json`
of `test/sample`, a secrets file with the two test tokens, in Docker a committed copy of `harness/bin/cade-check`, the task `update-readme-file`, a data root, a seed
repository and a bare remote that receives its `main`. The clock is a `FixedClock`. `RunTaskAsync` registers the
module extensions of `Program.cs` in a `ServiceCollection` over an in-memory configuration with the same keys as
`appsettings.json`. It then replaces the commit author source, the repository host and, in process, the sandbox
runtime, and it wraps the workspace store and the run record store in decorators. It resolves `RunService`, runs the
task on `test/sample` from `main` and reads the saved `record.json` back as a `RunRecordDocument`. The list of modules
is a copy of the one in `Program.cs`, so a new module needs a line in both.

| Member | Meaning |
|---|---|
| `InProcess()`, `InDocker()` | A `ScriptedSandboxRuntime` with no Docker, or `DockerSandboxRuntime` with `ClaudeCodeCli` on the image `cade/fake-claude:test` |
| `AgentEditsTheReadme()`, `AgentChangesNothing()`, `AgentWorksSlowly()`, `AgentFails()`, `AgentNeverFinishes()`, `AgentCommitsTheClaudeToken()` | The agent scenarios `success`, `nochange`, `slow`, `fail`, `hang` and `leak`. `AgentNeverFinishes` sets a timeout of one second, or the number of seconds it is given. In Docker each method commits `.cade-fake-script` to the seed |
| `AgentWritesADocument()`, `AgentWritesAHostileDocument()`, `AgentWritesADocumentWithTokens()`, `AgentWritesALargeDocument()`, `AgentWritesADocumentWithAnotherFile()`, `AgentWritesADocumentWithALink()` | The agent scenarios `document`, `document-hostile`, `document-token`, `document-large`, `document-other-kind` and `document-link` |
| `WorkspaceCannotBeCreated`, `WorkspaceCannotBeArchived`, `WorkspaceCannotBeDeleted`, `GitDirectoryCannotBeDeleted` | The real `IWorkspaceStore` is wrapped in a decorator that fails only `CreateAsync`, `Archive`, `DeleteWorkspace` or `DeleteGitDirectory` with the given message. A failed `Archive` returns `ArchiveResult.NotArchived` with that `Failure` and leaves the folder |
| `CancelledAfterTheWorkspaceIsCreated` | The same decorator cancels the token source of the run right after `CreateAsync` returns, so the run is cancelled between two steps |
| `WithRunEvents(events)` | Registers the given `IRunEvents` in place of `NoRunEvents`, so a test sees the [run events](run-events.md) of a run |
| `ConfigureServices(configure)` | An action that runs last when the service provider is built, after every override of the scenario. `PipelineFixture` uses it to add the Postgres module and the test database |
| `Services` | The service provider. It publishes the seed repository and builds the provider once, and in Docker it checks the image and the proxy container first |
| `GitDirectoryOf(run)`, `RunDirectoryOf(run)`, `WorkspaceStateOf(run)` | The path of the git directory and of the run directory of a run id, and whether its workspace is deleted, archived or still on disk |
| `WithRuntime`, `WithSecrets`, `ForRepository`, `GitIdentityIsMissing`, `WithHarnessFile` | They swap in another runtime such as `SpyRuntime`, write another secrets file, ask for another repository, make the commit author source throw `InvalidInputException` with the given message or commit another content for a file of the harness repository |
| `WithTaskText(markdown)` | Gives the task of the scenario another text. In Docker a line `cade-fake-script: <word>` in it picks the scenario when the workspace holds no script file |
| `WithVerifiers(json)` | Commits another `verifiers.json` for the sample project. Only the pipeline tests use it, through `PipelineFixture` |
| `WithSeedFile(path, content)`, `AgentChangesThePackageLock()`, `AgentBreaksThePackageLock()` | Commits a file into the source repository before it is published, so it is in the base commit. The two agent scenarios `lock-change` and `lock-broken`. The pipeline tests use them for the lock summary in the reviewer's diff |
| `Host`, `Sandbox`, `Remote` | `FakeRepositoryHost`, the `ScriptedSandboxRuntime` (`null` in Docker) and the bare remote |
| `SavedRecord`, `SavedRecordLocation` | The `RunRecord` and the path that `IRunRecordStore.SaveAsync` received and returned |
| `RunAsync(request)`, `FixRequest(head, failure, handoff, sequence)`, `ReviewRequest(commit, diff, handoff, sequence)` | `RunAsync` runs any `RunRequest` through the same services. `RunTaskAsync` is `RunAsync` of an `ImplementRequest`. The other two build a `FixRequest` that continues from the workspace and commit of an earlier `ScenarioResult`, and a `ReviewRequest`, with `sequence` as their `Round` |
| `ScenarioResult` | The `RunReport`, the outcome, the record as read back from `record.json`, a `WorkspaceState` of `Deleted`, `Archived` or `StillOnDisk`, and whether the remote has `agent/<task id>` |

The source repository of every scenario also holds `tests/a.test` with the line `Assert.True(x)`, which the scenario `delete-test` removes.

`ScriptedSandboxRuntime(scenario)` plays the scenarios of `FakeClaude/fake-claude.sh` without a container. `Then(scenario)`
queues another one. Agent sandboxes take the queued scenarios in order and the last one repeats. A sandbox whose command holds
`--json-schema` takes the queued `review-` scenarios the same way and answers `review-approve` when none is queued, so a
pipeline with the default scenario gets an approving verdict. The scenarios `fix-success` (appends a line with a counter
to `fix-change.txt` and writes a handoff, so every round changes the tree), `two-files` (writes `a.txt` and `b.txt`) and
`delete-test` (deletes `tests/a.test`) and `binary-pending` (writes a binary `pending.txt`) exist only here, and so do `lock-change` and `lock-broken`, which write `web/package-lock.json` as a changed lock file and as text that is not JSON, and `review-approve`, `review-changes`, `review-findings` and `review-none` print the
file of the same name. No line of the prompt picks `review-findings` here, a test queues it. The scenario `review-leak` prints `review-changes.jsonl` with a first reason of 190 characters, a space
and the text of the property `LeakedSecret`, so a secret crosses character 200 of the reason. Only a review scenario runs without a workspace. An agent scenario whose spec has no workspace throws `InvalidOperationException`. An agent scenario writes
the same files into the workspace of the spec, `fake-change.txt` for `success`, with a line that names no branch, and
`leak.txt` with the Claude token from the command environment for `leak`, and it yields the lines of `FakeClaude/success.jsonl` or `failure.jsonl`,
which it reads through `RepositoryRoot`. For `slow` it writes what it writes for `success` and yields the lines of `slow.jsonl`
with both placeholders replaced and without the pauses. For each `document` scenario it writes what it writes for
`success` and puts into the handoff folder what the script puts there, with the three documents and the picture read
from `FakeClaude/`. It returns exit code 0, or 1 for `fail`. For `hang` it yields the first line,
completes `FirstLineSent` and then waits until its token is cancelled. `Started` lists the container names it was asked to
start, `StartedSpecs` the specs, and `Removed` the names it was asked to remove. `NetworkRemovalFailure`, when set, makes
`RemoveNetworkAsync` throw, and `RemoveNetworkAsync` throws `OperationCanceledException` for a cancelled token. `Events` holds both in order as `start <name>` and `remove <name>`, together with `create-network <name>` and `remove-network <name>` for the run networks. `StartedSidecars` lists the `SidecarSpec` of every sidecar it started, and `StartSidecarAsync` adds the event `start-sidecar <name>`. `FailingSidecar`, when set to an alias, makes that sidecar throw `InvalidOperationException`. `HangingSidecar` makes a sidecar wait until its token is cancelled. `SidecarRemovalFailure`, when set, makes `RemoveAsync` throw for the name of a sidecar. A spec with the role `Verifier` is not a scenario. The runtime adds it to `VerifierSpecs` and to `Events` as `start <name>`, and writes nothing into its workspace. `Check(name, passes)` scripts a check with one `ScriptedCheck(ExitCode, Lines)` for each pass, counted per name and with the last one repeating. Its lines are stdout lines. A check that is not scripted exits 0 with `ok <name> (0 s)`. `FailingCheck`, when set to a check name, makes the start of that check throw `InvalidOperationException`. `RemoveAllAsync` and `RemoveAllNetworksAsync` remove nothing and return 0. `BeforeRemoveAll`, when set, runs inside `RemoveAllAsync`, which is the first step of the startup sweep. The runtime guards its lists and dictionaries with one lock, because two queue slots of a worker host test start sandboxes and checks at the same time. The scenario names are a copy of the script, so a new scenario in `fake-claude.sh` needs a case in this
class. The answers that the script picks by `CADE_RUN_KIND`, for a plan, a sweep and a triage, are no scenarios. `ScriptedRoles`
plays them before the runtime takes a queued scenario. It reads the same files, and its verdicts of the triage are a copy
of those in the script. `SweepRunsOutOfTurns`, when set, makes the
sweep write no finding, end with the subtype `error_max_turns` and exit with 1, which the script cannot do.
The line of the prompt that picks a scenario is no scenario either and has no case there.

To add a scenario, add a method to `RunScenario` that changes one thing of the world, write the test in
`tests/Cade.Tests/Application/Runs/` with the usual three parts and name it as a sentence. A scenario that needs a new
agent behavior needs a case in `fake-claude.sh` and in `ScriptedSandboxRuntime`. The Docker run scenarios repeat four
of the cases against the real container. They add a review run, a run whose task picks the scenario `question` and two
runs with a document.

### Task pipeline

`PipelineFixture` in `tests/Cade.Tests/Support/Pipeline/PipelineFixture.cs` is built on `RunScenario`. `CreateAsync(scenario)`
creates a test database and calls `ConfigureServices`, so the scenario also composes `AddPostgres` over the test data
source. `PostgresRunRecordStore` then decorates the record store of the scenario and every run writes its `runs` row.
`AddPostgres` registers `PostgresTaskQueue` and the two ledgers, and `AddCadeApplication` registers `TaskPipeline` and
the task stages, so
the fixture registers none of them. The scenario itself never composes Postgres, so the run scenarios stay
database-free.

`EnqueueAsync` inserts a task of the scenario's task file under a slug the test chooses and `ClaimAsync` claims it as
`w1`. `Pipeline` is the composed `TaskPipeline`. `ActionsAsync` reads the outbox rows back through `OutboxPayloadCodec`.
`WithVerifiers(json)` forwards to the scenario and must run before the first call that builds the services, such as `EnqueueAsync`. `FixRunIdOf(slug, sequence)` gives the id of a fix run. `Scalar` and `Execute` run SQL against the test database. `DisposeAsync` disposes the scenario before the database. A
test passes its own services action to change a part, for example to decorate `IRunRecordStore` or to replace the
`ITaskStage` list.

The worker host tests add `AddCadeQueue`, `AddWorkerLoops` and `AddMirrorLock` in the services action, one of them
also adds `AddOpenTelemetryExport` with one kept day, and they take the hosted services from `Scenario.Services` and
run them in a real host, see [Worker](worker.md#tests).

Every test uses a slug of its own, because the run id comes from the fixed clock. Two classes that run in parallel with
the same slug would start the same container name in Docker.

### Journeys

A journey runs the worker through a whole day or night and asserts what the owner sees on GitHub and what the database
holds. Its loops, its adapter for GitHub, its database and its git repositories are real. `ScriptedSandboxRuntime` plays
the agent, so a journey needs no Docker.

`JourneyFixture.StartAsync(agent, night, policy)` in `tests/Cade.Tests/Support/Journeys/JourneyFixture.cs` builds on
`PipelineFixture`, adds the queue, the intake and the worker loops for the repository `test/sample`, and starts them in
a `RunningWorker`. Every loop but the reaper polls each second. The validators of the intake and the night refuse that,
and the one of the GitHub adapter demands https, so the fixture gives these three options without them. A journey
without a night of its own gets one that starts in twelve hours. `NightIn(delay)` gives a night of four hours that
starts after the delay, or already started when the delay is negative.

`GitHubStandIn` is a server on a free port of `127.0.0.1` that answers the calls of the GitHub adapter below `/api/v3/`.
`StandInRepository` holds its issues, pull requests, labels and comments. A test acts on it as a person does, with
`OpenIssue`, `Comment`, `AddLabel` and `Merge`, which makes a real merge commit in the bare repository. The head of a
pull request is the commit that the worker pushed there. A request that `StandInRoutes` does not know gets a 501. It
fails the next wait of the test, or its end when no wait follows, with the name of the request.

- **Wait for a fact on GitHub.** A label, a comment or an issue leaves through the outbox after the task has its new
  state. `WaitForCommentAsync`, `WaitForLabelAsync`, `WaitForPullRequestAsync` and `WaitForItemAsync` poll for it, and
  each wait ends after 30 seconds with the states of the tasks and the last warnings of the log.
- **Move the clock instead of waiting.** `Clock` is a `ShiftedClock`, the system time plus every `Advance`. Only the
  worker reads it. The database and the stand-in stamp with the system time, as Postgres and GitHub do in production.
- **Let the owner comment through `OwnerComments`.** It moves the clock by two seconds first, because the id of a run
  holds the second of its start.

The stand-in differs from GitHub. Its times hold fractions of a second, where GitHub sends whole seconds. It has no rate
limit, no second page and no permissions, and the reviews and review comments of a pull request are always empty. Every
item belongs to the user of the token, and only the words `Closes #<number>` close an issue at a merge.

### The worker program

`WorkerProgramTests` in `tests/Cade.EndToEnd` starts the built `Cade.Worker` with the command `worker` and follows one
issue from its label `agent` to the recorded merge of its pull request. The containers, the database and the git
repositories are real. The fake Claude plays the agent, and a `GitHubStandIn` answers for GitHub over https. The test
proves that `Program.cs`, `appsettings.json`, the sandbox and the delivery work together.

- **It runs only on request.** The startup sweep of a worker removes every sandbox and run network on the host, those of
  another test included. The test has `Explicit = true`, so `dotnet test` counts it as skipped, and CI runs it in a job
  of its own. The project ignores the exit code 8 of a run without tests, so a filter that names a class of `Cade.Tests`
  still ends with 0.
- **It refuses to start beside another worker.** Right before the start, `SandboxLeftovers` asks Docker with the filters
  of the sweep. The test fails when it finds a container or a run network, when a process `Cade.Worker` runs, or when
  the tests ask another Docker than the socket `/var/run/docker.sock`. A run that begins a moment later still loses its
  sandbox, so start no worker and no Docker test beside this one.
- **The program inherits nothing.** It starts from its own output folder with an empty environment, and
  `WorkerEnvironment` lists every variable. Every other setting comes from the `appsettings.json` of the worker. With
  `SSL_CERT_FILE` on the test certificate and `SSL_CERT_DIR` on an empty folder the program trusts the stand-in and no
  other server.
- **It starts with an empty database**, which the program migrates itself.
- **A wait ends early** when the program is gone, when the stand-in got a request that it does not know, or when the
  task is in `needs_human`. It then prints the task, those requests and the last 40 lines of the program, without the
  frames of stack traces.
- **A good run ends clean.** The program stops on SIGTERM with exit code 0, and it has logged no warning and no error.

`EndToEndTypeFileRuleTests` runs the two rules about types and files on `Cade.EndToEnd`, because `Cade.Tests` cannot
load that assembly.

### Trial of a day

The trial runs the whole path from an epic to its merged pull requests on the real GitHub, with the fake agent in the
sandbox. It spends no Claude tokens. The scenarios A to D also run as journeys, see [Journeys](#journeys). The trial
shows what no test covers, because no test calls GitHub and only one task runs through a real sandbox and a real worker
program, see [The worker program](#the-worker-program). The repository is `Zambrzyckii/cade-playground`, see
[The playground project](harness.md#the-playground-project).

#### What the trial needs

- Everything that a worker needs, see [Setup](../operations/setup.md#run-the-worker), and the image
  `cade/fake-claude:test`, built from the current `fake-claude.sh` with `scripts/build-test-images.sh`.
- The playground repository with the default branch `main`, the solution `playground.slnx` that builds, and the six
  labels of [Enable intake for a repository](../operations/setup.md#enable-intake-for-a-repository).
- The token `CADE_GITHUB_TOKEN` with access to the playground, with Contents, Issues and Pull requests set to read and
  write.
- `gh` logged in as the user of that token. CADE takes issues and commands only from that account.
- No other worker on the host. The startup sweep removes every sandbox and run network on the host, whichever worker
  started it, see [Worker](worker.md#startup-sweep). Stop the other worker first, and run no Docker tests during the trial.

#### Prepare the trial

Set `trial` to the absolute path of a new empty folder outside the CADE repository. Run every command from the root of
the CADE repository.

1. Create the trial database. The worker migrates it.

   ```bash
   docker exec cade-postgres psql -U cade -d cade -c "create database cade_trial"
   ```

2. Copy the harness into a git repository of its own.

   ```bash
   git init "$trial/cade"
   cp -a harness "$trial/cade/harness"
   gh api user --jq .id
   ```

   Put the printed id into `externalReviewers` of `$trial/cade/harness/projects/playground/policy.json`. The trial has no
   second account, so the owner plays the review bot in scenario D. The committed policy never lists him. Then commit the
   copy.

   ```bash
   git -C "$trial/cade" add harness
   git -C "$trial/cade" commit -m "Add trial harness"
   ```

   The commit is needed because `GitHarness.ReadVersion` stamps each run with the harness folder at `HEAD` of the
   repository that holds it, and refuses a folder that is not committed there.

3. Start the worker with these settings.

   ```bash
   export Cade__Postgres__ConnectionString='Host=127.0.0.1;Port=55432;Database=cade_trial;Username=cade'
   export Cade__Storage__DataRoot="$trial/data"
   export Cade__Harness__Path="$trial/cade/harness"
   export Cade__Sandbox__Image=cade/fake-claude:test
   export Cade__Intake__Repositories__0__Repository=Zambrzyckii/cade-playground
   export Cade__Intake__Repositories__0__BaseBranch=main
   export Cade__Delivery__ExternalReviewWindowMinutes=2
   dotnet run --project src/Cade.Worker -- worker 2> "$trial/worker.log"
   ```

   The data root must be a scratch folder. The startup sweep archives every workspace under it and removes every git
   directory that the trial database does not know, so the default folder would lose the work of the real worker. Leave
   `Cade__Storage__SecretsFile` and `Cade__Storage__PostgresEnvFile` unset, so both files keep their default paths.

The log names the account with `Intake acts for <login> (<id>)`. A line `Intake of Zambrzyckii/cade-playground failed` means
that the token or the repository is not ready. The poller and the merge observer each run once a minute, so most steps
below take a minute or two. This command shows the tasks. The tables `decisions`, `issues` and `review_rounds` hold the
rest, see [Database](database.md).

```bash
docker exec cade-postgres psql -U cade -d cade_trial -c "select slug, kind, status, attempt, status_reason, continuation_source, merge_state from tasks order by id"
```

Write each issue with the sections of the issue form, see [Templates](harness.md#templates), and add the label `agent`.
The scenarios can run in any order. Scenario C changes `main` for every implement run while it lasts, so finish it before
another one starts. The owner is a listed reviewer in the trial, so a plain comment he writes on an open pull request
within the window starts a round in every scenario.

#### Scenario A, a whole day

It shows that one epic and one comment become two merged pull requests, in the order of their dependency.

1. Open an issue of kind `epic`. The planner answers with the split of `plan-split.jsonl`. The task waits in
   `awaiting_decision` with an open `approve_split` decision, and the epic has a comment with two children and the label
   `agent:awaiting-owner`.
2. Comment `/approve` on the epic. The task is `closed` with the reason `split approved`. Two issues exist with the label
   `agent`. Each has the marker of CADE as its first line and the epic under `### Parent`, and the second names the first
   under `### Depends on`. Their `issues` rows have `created_by` `cade` and the id of the comment.
3. The first child opens a pull request and the second stays `queued`. Merge the pull request with
   `gh pr merge <number> --repo Zambrzyckii/cade-playground --merge`. Its decision becomes `merged_as_is`, and the second
   child runs and opens its own pull request. Merge that one too.
4. CADE closes the epic with a comment that lists both children.

#### Scenario B, two rejections

It shows that the owner's reason starts a second plan and that a second rejection stops the epic.

1. Open another epic and wait for the proposal.
2. Comment `/reject the split is too fine`. The planner runs again and a second proposal appears. It is the same split,
   because the fake planner has only one.
3. Comment `/reject still too fine`. The task goes to `needs_human` with
   `split rejected twice, write the issues yourself or /retry with a hint`, and the failure report on the epic says so.
4. Close the epic. Its task is `closed`.

#### Scenario C, a change that stays too large

It shows that a change over the size limit after a fix round comes back as a proposed epic.

1. Merge a pull request of your own that adds the file `.cade-fake-script` with the line `many` to `main`.
2. Open an issue of kind `chore`. The implement run changes seven files, the size limit fails, and the fix round changes
   the same seven files again. The task goes to `needs_human` with a reason that starts with
   `change is over the size limit after a fix round, split the task`.
3. CADE opens an issue with the label `agent:proposed`, the title `Split issue #<n> into smaller changes` and
   the quoted text of the first issue. The failure report on the first issue names it.
4. Add the label `agent` to the proposed epic. CADE removes `agent:proposed`, and the planner runs and posts a proposal.
5. Close both issues, and merge a pull request that removes `.cade-fake-script`.

#### Scenario D, the external review round

It shows that a comment of a listed reviewer starts one continuation and that a round without a change returns the pull
request to the owner.

1. Open an issue of kind `chore` and wait for its pull request.
2. Within two minutes after the delivery, write the plain comment `Please rename the file` on the pull request. It holds no
   command, so the poller applies nothing and the log has no line `Comment <id> applied as` for it.
3. After the window ends, a `review_rounds` row has `started` set, the label `agent:awaiting-owner` is gone, CADE comments
   that it started one fix round, and the task runs with `continuation_source` `external_review`.
4. The fake agent writes the same line on the same branch, so the run changes nothing. The task is `delivered` again, the
   label is back and CADE comments that it changed nothing.
5. Merge the pull request. Its decision becomes `merged_as_is`.

#### After the trial

Stop the worker as in [Setup](../operations/setup.md#stop-the-worker) and unset the variables, or close the shell. Keep the
log and the database for as long as you need the evidence, then drop the database and delete the trial folder.

```bash
docker exec cade-postgres psql -U cade -d cade -c "drop database cade_trial"
```

### The client of the panel

The client in `src/Cade.Panel/Client` has no tests and no test runner. CI builds it, and the Angular compiler checks the
types of its code and of its templates, see [CI](#ci). `dotnet build` and `dotnet test` do not touch it.

### CI

`.github/workflows/ci.yml` runs on every push to `main` and on every pull request, with the permission `contents: read`.
Three jobs run at the same time on `ubuntu-latest`, each with a limit of 40 minutes. Every test of `Cade.Tests` has the
trait `Docker` or does not have it, so `Tests` and `Sandbox tests` together run each of them once. `End to end` runs
those of `Cade.EndToEnd`. Each job builds the one test project that it runs, with every project that it references,
because a job starts on an empty machine.

The job `Tests` does these steps in order.

| Step | Why |
|---|---|
| `actions/checkout` | the source |
| `shellcheck -x` over `scripts/`, `scripts/lib/`, the push hook and `fake-claude.sh` | lints every shell script, and any finding fails the job |
| `node --check` on `cade-check` and `read-command.js` | a syntax error in either fails the job before it builds anything |
| `jq empty` on the eight JSON files | a broken JSON file fails the job before it builds anything |
| `actions/setup-dotnet` for `10.0.x` | the SDK |
| `dotnet build` of `Cade.Tests` in the background | restores and builds it while the next steps run, and any warning fails the build |
| `actions/setup-node` for Node `26`, with the npm cache keyed by `src/Cade.Panel/Client/package-lock.json` | Node for the client of the panel |
| `npm ci` and `npm run build` in `src/Cade.Panel/Client`, with `NG_CLI_ANALYTICS` set to `false` | installs what the lock file pins and builds the client, so a type error in a template fails the job |
| three `git grep` searches of the client sources | the job fails when they set HTML, name an `http` or `https` address other than the namespace of SVG, or turn a text into markup or code through `DOMParser`, `createContextualFragment`, `srcdoc`, `document.write`, `new Function` or `eval` |
| write `~/.config/cade/postgres.env` | a random `POSTGRES_PASSWORD` from `openssl rand -hex 24` with mode 600, which compose and the Postgres tests read |
| `docker compose -f deploy/compose.yaml -f deploy/compose.ci.yaml up -d --wait cade-postgres` | starts the database and returns when it is healthy |
| `wait` for the build | a build that failed fails the job here |
| `dotnet test --no-build` of `Cade.Tests` with `--filter-not-trait "Category=Docker"` | runs the tests that need no container of their own |

The job `Sandbox tests` does these.

| Step | Why |
|---|---|
| `actions/checkout`, `actions/setup-dotnet` | as in `Tests` |
| `dotnet build` of `Cade.Tests` in the background | as in `Tests`, while the next steps make the images |
| `scripts/find-sandbox-tools.sh` | looks up the [published tools](sandbox-image.md#the-published-tools) of the sandbox image, so the next step does not compile tmux again |
| `scripts/build-sandbox-image.sh` | builds `cade/sandbox:2.1.356`, on top of the published tools when they were found |
| `scripts/verify-sandbox-image.sh` | runs the checks on the image, such as the managed settings and the push hook |
| `scripts/build-test-images.sh` | pulls `alpine` and `curl`, then builds `cade/fake-claude:test` from the sandbox image |
| `wait` for the build | as in `Tests`. The egress check comes after it, because its time limits are short and a build keeps the processors busy |
| write `~/.config/cade/postgres.env` | as in `Tests` |
| `docker compose -f deploy/compose.yaml -f deploy/compose.ci.yaml up -d --wait` | starts the proxy and the database and returns when both are healthy |
| `scripts/check-egress.sh` | creates a probe run network and checks that it reaches only the allowlisted hosts |
| `dotnet test --no-build` of `Cade.Tests` with `--filter-trait "Category=Docker"` | runs the Docker tests |

The job `End to end` has the steps of `Sandbox tests` without `scripts/verify-sandbox-image.sh` and
`scripts/check-egress.sh`, and it builds `Cade.EndToEnd`. Its last step runs that project with `--explicit on` and
`--minimum-expected-tests 3`, so a run that finds fewer tests fails. A skipped test counts for that number, so the
option `--explicit on` must stay.

The fourth job, `Publish the sandbox tools`, runs only on `main`, when the three jobs passed and `Sandbox tests` found
no published tools. It builds and pushes them with `scripts/publish-sandbox-tools.sh`. It is the only job with the
permission `packages: write`, so a job that runs tests cannot change a package. A pull request that changes the tools
builds them in each of its runs until it is merged, and never pushes them. The same happens to every pull request after
Microsoft refreshes the base image, until the next run on `main` publishes the tools again.

All three actions are pinned by commit SHA, with the tag in a trailing comment. A tag can be moved to other code, a SHA cannot.
The workflow relies on `shellcheck`, `node` and `jq` being installed on the `ubuntu-latest` runner image.

`deploy/compose.ci.yaml` changes only `cade-postgres`, and only CI uses it. The data of the database lies in memory on a
`tmpfs` mount, and `fsync`, `synchronous_commit` and `full_page_writes` are off. Every Postgres test creates and drops a
database of its own, which makes Postgres wait for the disk each time. On the development PC the Postgres tests took
82 seconds on disk and 45 seconds in memory. A crash of the server would lose the data, and the database of a job is
thrown away anyway. Its health check asks over TCP. While the image creates the database, it runs a server that
answers only on its socket, and a test that started then would find no connection.

CI has no secrets apart from the token that GitHub gives each job. Every test uses the fake Claude image, a stand-in for
GitHub and local repositories, so no test talks to Anthropic or GitHub, and the secrets file of a test holds fake
values. The database password of the job is random and exists only on the runner.

`scripts/check-egress.sh` needs a Docker Engine that supports the network option
`com.docker.network.bridge.gateway_mode_ipv4: isolated`, which `deploy/compose.yaml` sets. Docker lists that mode as
new in Engine 28.0.0, under "Port publishing in bridge networks" in the
[Docker Engine 28 release notes](https://docs.docker.com/engine/release-notes/28/). The workflow does not pin the Docker
Engine of the runner. On the development PC the check was verified with Docker 29.9.2.

## Configuration

| Item | Value | Where |
|---|---|---|
| Test runner | `Microsoft.Testing.Platform` | `global.json` |
| Packages | `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` | `tests/Cade.Tests/Cade.Tests.csproj`, `tests/Cade.EndToEnd/Cade.EndToEnd.csproj` |
| Package versions | One `PackageVersion` per package, and no `Version` or `VersionOverride` on a `PackageReference` | `Directory.Packages.props` |
| Global usings | `Xunit` and one namespace for each folder of `Support`, `Cade.Tests.Support.CommandLine` to `Cade.Tests.Support.Workspaces` | `tests/Cade.Tests/Cade.Tests.csproj` |
| Global usings of the end-to-end tests | `Xunit`, its own `Support` and the five namespaces of `Cade.Tests.Support` that it needs | `tests/Cade.EndToEnd/Cade.EndToEnd.csproj` |
| Analysis level | `latest-recommended`, with `CA1707` off for the files under `tests/`, see [Solution](solution.md#analyzers) | `Directory.Build.props`, `.editorconfig` |
| Doc comments | The build reads every doc comment, and `CS1591` is off, see [Solution](solution.md#analyzers) | `Directory.Build.props` |

## Failure modes

- A test of the worker program that is killed leaves its process `Cade.Worker`, which goes on with its task. The next
  run refuses to start and names the process. End it, then remove the containers and networks that the test names.
- A missing image or network fails the test with the message from `Require` and not with a Docker error from
  inside the test.
- A Docker daemon that is not reachable fails the first Docker call of the test with an `HttpRequestException`.
- A Postgres test that is killed before it drops its database leaves `cade_test_<32 hex digits>` behind. List the
  leftovers with `docker exec cade-postgres psql -U cade -d cade -tAc "select datname from pg_database where datname like 'cade_test_%'"`
  and drop each one with `drop database <name> with (force)`.
- A Docker test that is killed before its container is removed can leave one named `cade-run-t<guid>-<timestamp>`,
  `cade-run-r<guid>-<timestamp>` or `cade-run-<task id>-<timestamp>`. List them with
  `docker ps -a --filter name=cade-run-` and remove them by name.
