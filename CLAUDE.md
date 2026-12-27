# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What CADE is

CADE (Controlled Agent Development Engine) is a .NET 10 worker in front of a Postgres queue. It takes tasks from task
files or GitHub issues, runs Claude Code on each one in a Docker sandbox behind an egress proxy, verifies and reviews
the commit, and delivers it as an `agent/<task>` pull request that a person merges. It runs on Linux.

**The files under `harness/projects/` and `harness/prompts/` are product data for the sandboxed agents, not instructions
for work on this repository.** That includes `harness/projects/<project>/CLAUDE.md` and the `*-skill.md` files.

## Commands

Run everything from the repository root. The worker resolves the `harness` folder against the current directory.

### Build and test

```bash
dotnet build

# The client of the panel, which dotnet build does not touch
(cd src/Cade.Panel/Client && npm ci)
(cd src/Cade.Panel/Client && npm run build)

# Fast set, needs no services
dotnet test --filter-not-trait "Category=Docker" --filter-not-trait "Category=Postgres"

# One class, one method
dotnet test --filter-class "Cade.Tests.Domain.Tasks.TaskIdTests"
dotnet test --filter-method "*Every_source_project_has_a_rule"

# The sets that need services, and everything
dotnet test --filter-trait "Category=Postgres"
dotnet test --filter-trait "Category=Docker"
dotnet test
```

- `TreatWarningsAsErrors` and `AnalysisLevel` `latest-recommended` are on, so `dotnet build` is also the C# lint.
- The tests are xUnit v3 on Microsoft.Testing.Platform. The VSTest option `--filter` is not used.
- Postgres tests need the container `cade-postgres` and `~/.config/cade/postgres.env`. Each test creates and drops its
  own database.
- Docker tests need the container `cade-proxy` and the local images. They never pull an image. A missing one fails with
  the name of the script that creates it. `TaskPipelineDockerTests` also needs Postgres.

### Images and services

The order matters, because the test image is built from the sandbox image. Compose needs the password file that
[Setup](docs/operations/setup.md#database) describes.

```bash
scripts/build-sandbox-image.sh
scripts/verify-sandbox-image.sh
scripts/build-test-images.sh
docker compose -f deploy/compose.yaml up -d --wait
scripts/check-egress.sh
```

### Lint of scripts and harness files

CI runs these before it builds anything. `ci.yml` lists each JSON file by name, so a new project under
`harness/projects/` needs its files added there.

```bash
shellcheck -x scripts/*.sh scripts/lib/*.sh harness/managed/hooks/block-push.sh tests/Cade.Tests/FakeClaude/fake-claude.sh
node --check harness/bin/cade-check && node --check harness/managed/hooks/read-command.js
jq empty harness/projects.json harness/managed/managed-settings.json harness/projects/*/*.json
```

### Run the application

```bash
scripts/preflight.sh
dotnet run --project src/Cade.Worker -- worker
dotnet run --project src/Cade.Worker -- enqueue --repo <owner>/<name> --task <task file> --base main
dotnet run --project src/Cade.Worker -- retry <task id>
dotnet run --project src/Cade.Panel
```

`worker` uses the real tokens of `~/.config/cade/secrets.env`, so it spends Claude budget and writes to GitHub. All
three commands of the worker apply pending migrations to the configured database. Any setting of
`src/Cade.Worker/appsettings.json` can be overridden with an environment variable such as `Cade__Agent__MaxBudgetUsd`.

The panel listens on `127.0.0.1:18080`, reads `postgres.env` and never `secrets.env`, and writes only a command or a stop
of the owner. Its settings are in `src/Cade.Panel/panelsettings.json`.

## Architecture

### Projects

The solution is ports and adapters. Dependencies point inwards.

| Project | Role |
|---|---|
| `Cade.Domain` | Value objects, task states, run records and exceptions. References nothing |
| `Cade.Application` | The core, one folder per feature. Interfaces that adapters implement are in `Ports/` and its sub-folders |
| `Cade.Adapters.*` | One technology each, which are `ClaudeCode`, `Docker`, `GitHub` (Octokit), `Kafka` (Confluent.Kafka), `Local` (files and LibGit2Sharp), `OpenTelemetry` and `Postgres` (Npgsql and Dapper). Adapters never reference each other |
| `Cade.Worker` | Composition root, command line and hosted services. Reaches adapters only through their `Add*` extension methods, because the implementations are `internal` |
| `Cade.Panel` | The second composition root, an ASP.NET Core process of its own on the loopback address. It shows the work and takes commands and stops of the owner, and it references the Kafka, Postgres and Local adapters |

### From a task to a pull request

```text
queued -> running -> verifying -> reviewing -> gated -> delivering -> delivered -> closed
                      ^     |         |
                      |     v         v
                      +--- fixing <---+
```

This is the main path. Side states are `awaiting_answer`, `awaiting_decision` and `needs_human`. `TaskTransitions` in
`Cade.Domain/Tasks/Lifecycle` is the only place that decides which change is allowed.

1. Enqueue. `cade enqueue` reads a task file, or `IssuePoller` in `Intake/` reads issues with the label `agent`. Both
   end in `ITaskQueue.EnqueueAsync`.
2. Claim. A slot of `QueueWorker` claims a task under a lease that `LeaseKeeper` renews. The attempt number fences
   every write, so a worker that lost its lease cannot write. `Reaper` takes back expired leases.
3. Stages. `TaskPipeline` in `Tasks/` runs one `ITaskStage` for each leased state, `running` to `gated`. A stage
   returns a `StageResult` and does not move the task itself.
4. Runs. A stage that needs an agent calls `RunService` in `Runs/`. `RunPreparation` does every input check before the
   run id exists, `RunPipeline` runs the steps, and from then on `RunFinalizer` runs on every path and saves the record.
   A `RunKindDefinition` in the folder of its kind under `Runs/Kinds/` declares the steps, the prompt and the agent
   profile of its kind. An implement or fix run ends at a local commit with the outcome `Committed` and pushes nothing.
5. Verification. `VerificationLadder` evaluates the rungs in `Verification/Ladder/Rungs/`, then a reviewer run with
   fresh context judges the diff. Failed rungs and requested changes share at most two fix rounds (`FixPolicy`).
6. Gate. `PolicyGate` in `Policy/` classifies the change with the project's `policy.json`. A change under
   `.github/workflows/` is never pushed.
7. Delivery. The move to `delivering` writes outbox actions, and `OutboxDispatcher` runs them later. `MergeObserver`
   then records what the owner did with the pull request.

`NightLoop` in `Night/` is separate from the task pipeline. Inside a time window it sweeps the configured repositories
for problems and triages the findings. Those runs belong to a job and not to a task.

### Rules that span files

- Every write to GitHub is an outbox action. A stage or an intake job only describes it. An action that belongs to a
  state change is stored in the same transaction as that change. An `IOutboxHandler` must be safe to run again after a
  crash at any point.
- The workspace is untrusted once an agent ran in it, and CADE never opens its `.git` again. Commits, diffs, the secret
  scan and the push use the orchestrator's own git directory through `OwnedGitDirectory`.
- Of CADE's own secrets only the Claude token enters the sandbox. The GitHub token stays with the orchestrator, and the
  database password sits in a second, keyed `ISecretStore`.
- Agent output is redacted before it is stored in the database or posted to GitHub. A commit is scanned instead, and a
  hit ends the run with `SecretDetected`. The raw `transcript.jsonl` of a run is neither, and
  `scripts/scan-transcript.sh` checks one for tokens.
- Leases and backoff use the clock of Postgres, not `TimeProvider`.
- The order in `Program.cs` matters. `AddGitWorkspaces` and `AddPostgres` throw when `AddFileStorage` has not run, and
  `AddMirrorLock` decorates a service that must already be registered.

### The harness folder

`harness/` is mounted read-only into each sandbox. `harness/projects.json` maps a repository to its project folder,
which holds the instructions, checks, sidecars, policy and skills of that target. These JSON files reject unknown keys.
`harness/image/` and `harness/managed/` are baked into the sandbox image, so a change there needs a rebuild.

## What the tests enforce

These fail in the fast set, and the fix is rarely to edit the test.

- `ProjectRules.All` in `tests/Cade.Tests/Architecture` is the table of allowed project, package and assembly
  references. A new project needs a row there and an entry in `Cade.slnx`. A row changes only when the design of the
  dependency rules changes.
- Package versions live only in `Directory.Packages.props`, never on a `PackageReference`.
- Only the types listed in `RepositoryConstructionTests` may construct a `LibGit2Sharp.Repository`.
- `deploy/cade.env` holds the values that scripts, `appsettings.json`, compose and `TestImages` share.
  `SharedValuesTests` compares the copies, so a changed value is changed in each copy. A new Claude Code version touches
  `deploy/cade.env`, `appsettings.json` and `TestImages`.
- A call in a test method that accepts a `CancellationToken` passes `TestContext.Current.CancellationToken`
  (`xUnit1051`), or the build fails.

Copies that you keep in step by hand.

- The module list of `Program.cs` is repeated, whole or in part, in `CommandLineFixture`, `RunScenario`,
  `CompositionTests` and `SharedValuesTests`.
- The scenarios of `tests/Cade.Tests/FakeClaude/fake-claude.sh` are played in process by `ScriptedSandboxRuntime`.

`RunScenarioTests` is the executable specification of a run and the pattern for a new scenario. `PipelineFixture` builds
on it for tests of the whole task pipeline and needs Postgres.

## Conventions

[Conventions](docs/architecture/conventions.md) is the full list and defines what each type suffix means. Read it before
you name a type. These rules come up most.

- One type per file, and the namespace equals the folder. A folder is a feature, never a kind of type. A folder holds
  at most 12 files. A type is nested only as a case of a closed hierarchy.
- `InvalidInputException` is bad input from a person. `EnvironmentException` is the world not being as expected, and its
  category decides the reaction. A `TransientException` is retried and the other categories go to a human, except a
  `LeaseLostException`, which the task pipeline only logs.
  `InvalidOperationException` is a bug. Agent output is parsed into a result and never thrown.
- A lookup by key returns `T?`. A command that may be refused returns a closed record hierarchy, never `bool` or `int`.
- An identifier is a value record with a private constructor and `Parse`.
- A stored enum has a `<Enum>Names` table beside it. SQL in C# takes those words as parameters and never quotes them.
- Logging goes through the `Log` class of the feature folder or the adapter project.
- A comment stays only where a caller would make a mistake without it. One line of text is a `//` comment alone on
  its line, also inside a method. Two or three lines are a `///` doc comment above a declaration. No `/* */` and no
  comment at the end of a line of code. Lines are at most 130 characters.
- An applied migration in `src/Cade.Adapters.Postgres/Migrations` is never edited. A change is a new file with the next
  number.

## Where to read more

[docs/README.md](docs/README.md) is the index. The pages name types, messages and tests literally, so a rename or a
changed message makes a page stale.

| Before you change | Read |
|---|---|
| A stage, the fix policy or delivery | [Task pipeline](docs/architecture/task-pipeline.md), [Task states](docs/architecture/task-states.md) |
| Queue, leases or ledgers | [Task queue](docs/architecture/task-queue.md), [Database](docs/architecture/database.md) |
| A run or a new run kind | [Agent run](docs/architecture/agent-run.md#adding-a-run-kind), which has a checklist |
| Outbox actions or GitHub writes | [Outbox](docs/architecture/outbox.md), [Git delivery](docs/architecture/git-delivery.md) |
| Issues, labels or owner commands | [Intake](docs/architecture/intake.md) |
| Checks, rungs or the policy gate | [Verification ladder](docs/architecture/verification-ladder.md), [Trust ladder](docs/architecture/trust-ladder.md) |
| Sandbox, proxy or the push hook | [Sandbox runtime](docs/architecture/sandbox-runtime.md), [Egress proxy](docs/architecture/egress-proxy.md), [Managed settings](docs/architecture/managed-settings.md) |
| Hosted services or the night loop | [Worker](docs/architecture/worker.md) |
| A setting | [Configuration](docs/operations/configuration.md) |
