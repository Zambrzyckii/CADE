# Overview

## Purpose

CADE is one worker process in front of a Postgres queue, and a [panel](panel.md), a second process that shows the work
and takes commands, stops, [actions on an issue or a pull request](panel.md#actions-of-an-item) and
[changes of the settings of the agent roles](panel.md#the-save-of-the-settings) of the owner, which he makes on its
[page Settings](panel.md#the-page-settings). The operator enqueues task
files, or opens issues in a repository that intake reads, see [Intake](intake.md). The worker claims the tasks, runs each one in a Docker sandbox
through the task pipeline and delivers the result as a pull request. This page shows
the process, the three commands, the task file and the exit codes, and then follows one run through `RunService` in
`src/Cade.Application/Runs/RunService.cs`, which runs one task from a prepared input to a saved record. The command line
and the composition root are in `src/Cade.Worker`. A run ends after the secret scan with the outcome `Committed`, and the
push and the pull request are outbox actions that `TaskPipeline` writes, see [Task pipeline](task-pipeline.md). Before delivery, the pipeline verifies the commit, asks a reviewer and starts at most two fix runs, see [Verification ladder](verification-ladder.md#how-the-stages-drive-the-ladder). Then the policy gate puts the change in a category, labels the pull request and holds a workflow change, see [Trust ladder](trust-ladder.md). The
projects of the solution and the rules between them are in [Solution](solution.md). The worker can also keep a
[repository copy](repository-copy.md), the issues, pull requests and labels of each watched repository in the database.

## How it works

```mermaid
flowchart LR
    O[Operator] -->|cade enqueue| T[(tasks in Postgres)]
    O -->|cade retry| T
    O -->|cade worker| W
    O -->|issue with the label agent| G
    subgraph W[Worker process]
        SW[Startup sweep] --> QS[Queue slots]
        QS --> TP[TaskPipeline]
        TP --> RS[RunService]
        RP[Reaper]
        OB[Outbox dispatcher]
        MO[Merge observer]
        IP[Issue poller]
        NL[Night loop]
        NL --> RS
        RC[Repository copier]
    end
    QS -->|claim, transition| T
    RP -->|take back expired leases| T
    RS -->|sandbox| D[Docker]
    OB -->|push, pull request| G[GitHub]
    OB -->|claim actions| T
    MO -->|read pull request state| G
    RC -->|read items, labels and checks| G
    MO -->|record merged or closed| T
    IP -->|read the owner's issues| G
    IP -->|enqueue, close| T
    NL -->|list open issues| G
    NL -->|write jobs and findings| J[(jobs and findings in Postgres)]
```

The worker is the only long running part that changes GitHub. `cade enqueue` and `cade retry` talk to the database and
exit. The state of the queue lives in Postgres, so a worker that stops or dies loses nothing, see
[Task queue](task-queue.md) and [Worker](worker.md).

The panel is not part of the diagram. It is the process of `src/Cade.Panel`, started on its own, and a second reader of
`Cade:Postgres` and of `Cade:Kafka`. It reads the database and the run events that the worker sends to Kafka. It writes
to the database in four places, which are a command, a stop, an action on an item and the rows of `role_settings`, see
[Commands and the stop](panel.md#commands-and-the-stop), [Actions of an item](panel.md#actions-of-an-item) and
[The save of the settings](panel.md#the-save-of-the-settings). It holds no token and never calls GitHub. It changes
GitHub only through an outbox action that the worker carries out.

### The commands

| Command | What it does |
|---|---|
| `cade worker` | Applies the database migrations, records the values of the five agent roles, starts the startup sweep, the queue slots, the reaper, the outbox dispatcher and the merge observer, and the issue poller and the night loop when `Cade:Intake:Repositories` lists a repository, with the repository copier beside them when `Cade:RepositoryCopy:PollSeconds` is above 0. It runs until Ctrl+C or SIGTERM |
| `cade enqueue --repo <owner/name> --task <file> --base <branch> [--priority <n>]` | Checks the task file, the repository, the base branch and the harness files, and inserts the task. It prints `task <id> (<row id>): queued`, or `task <id> (<row id>): already exists, <state>` when the id is known |
| `cade retry <task>` | Moves a task from `needs_human` back to `queued` with three more attempts. It prints `task <id>: queued again`, `no task <id>` or `task <id> is <state>, only needs_human can be retried` |

`cade` stands for `dotnet run --project src/Cade.Worker --`. The steps to run each command are in
[Setup](../operations/setup.md). The command line is `CommandArguments.TryParse` in `src/Cade.Worker/CommandLine`. A
command that is not one of the three, or an option that is missing, repeated or unknown, prints the usage line and exits
with 2 before any configuration is read.

### The task file

A task is one markdown file. Its name without `.md` is the task id, which is lowercase words joined by `-`, and its first
line is the title. Five sections follow, `TaskSpec.Parse` in `src/Cade.Domain/Tasks` reads them, and `TaskFile.Read` checks
the file name and passes the text on.

| Section | Required | Holds |
|---|---|---|
| `## Goal` | yes | What the change is for |
| `## Acceptance criteria` | yes | What must be true when the task is done |
| `## Kind` | yes | One of `spec`, `feature`, `fix`, `chore` and `epic` |
| `## Parent` | no | The id of the parent task |
| `## Depends on` | no | One `- <task id>` line for each task that must be merged first |

Each heading may also be written `### <Name>`, and a section that holds only `_No response_` is empty.

The priority is not part of the file. It is the `--priority` option of `cade enqueue`, and a higher number is claimed
first.

### Exit codes

| Exit code | Meaning |
|---|---|
| 0 | `worker` was stopped with Ctrl+C or SIGTERM, `enqueue` queued or found the task, `retry` queued it again |
| 1 | `retry` found no such task, or the task is not in `needs_human` |
| 2 | The command line is not one of the three commands |
| 3 | An input check failed, a configuration key is retired or invalid, or the worker could not start. Errors that the operator can fix print one line and no stack trace |

### A run

A run has a preparation phase and an execution phase. The line between them is the moment the run id exists. The
`running` stage of the task pipeline, `RunningStage`, starts it for each claimed attempt.

```mermaid
flowchart TD
    C[RunningStage] -->|TaskSpec, RepositoryId, BranchName| S[RunService]
    S --> P[RunPreparation]
    P -->|secrets, rendered prompt, harness version, image| S
    P -. exception, nothing created .-> X[the pipeline queues the task again]
    S --> R[Run.Start creates the run id]
    R --> L[RunPipeline]
    L --> S1[CreateWorkspaceStep]
    S1 --> S2[RunAgentStep]
    S2 --> S3[KeepDocumentStep]
    S3 --> S4[CommitChangesStep]
    S4 --> S5[ScanCommitStep]
    S5 --> S6[FinishCommittedStep]
    S1 -. BranchMoved .-> F
    S2 -. TimedOut or AgentFailed .-> F
    S4 -. NoChanges .-> F
    S5 -. SecretDetected .-> F
    S6 -->|Committed| F[RunFinalizer]
    L -. a cancel becomes Cancelled, any other exception OrchestratorError .-> F
    F --> F1[archive or discard the workspace, delete the git directory unless Committed]
    F1 --> F2[save the record with a token that cannot cancel]
    F2 --> C
```

`RunningStage` passes the task, the repository and the base branch of the claimed task to `RunService`, and
`RunPreparation` checks the rest. Nothing is created before all of them pass. The numbers in the list below are the order
of the code.

1. `RunningStage` builds an `ImplementRequest` from the claimed task, or a `ContinueRequest` when the task continues an
   open pull request. `cade enqueue` read the task file with `TaskFile.Read`
   and parsed the repository and the base branch when the task was queued, so a run reads no task file. `RunService`
   then reads the values of the role of the request once, see [Role settings](role-settings.md#a-run).
2. `RunPreparation.PrepareAsync` loads the secrets file, loads `harness/projects/<project>/CLAUDE.md`,
   `verifiers.json` and `sidecars.json` of the same folder, resolves the `RunKindDefinition` that serves the request, loads
   the prompt template of its `PromptKind` and, for a review, `review-skill.md`, for a plan, `plan-skill.md` or, for a sweep, `sweep-skill.md`, renders the prompt, reads the harness
   version, reads the commit author through `ICommitAuthorSource` and
   asks the sandbox runtime for the image id. A failure here throws and leaves no run id, no run directory and no
   record, so a missing git identity fails before a container starts. A prompt over the byte limit stops right after the
   render with the same result but without an exception, as `RunPreparationResult.OversizedPrompt`, which `RunService`
   passes on as `RunServiceResult.OversizedPrompt`. Otherwise it returns `RunPreparationResult.Prepared` with a
   `PreparedRun`, which holds the author, the verification files and the sidecars.
3. `RunService` creates the `Run` with `Run.Start`, which builds the run id from the task id and the time of its
   `TimeProvider`. The `RunKind` of the run is the one that the definition records, its sequence is the `Sequence` of the
   request, and the `RunContext` carries the `AgentProfile` that `ProfileFrom` of the definition builds and the
   `RunKindShape` of the definition. It opens a log scope with the run id and the task id. The `RunContext` also carries
   the `RunEventPublisher` of the run, and `RunService` publishes the start and the end of the run through it, see
   [Run events](run-events.md).
4. `RunPipeline` picks the `Steps` of the same definition, checks the cancellation token before each step, runs the
   steps in order and stops at the first one that finishes the run. Each step records its facts on the `Run` and returns
   `StepResult.Continue` or `StepResult.Finish(outcome)`. The order is written in one place, the definition of the kind
   in its folder under `src/Cade.Application/Runs/Kinds/`. A list of steps that ends without an outcome is a bug and
   throws `InvalidOperationException`.
5. `RunFinalizer` archives or deletes the workspace, deletes the git directory unless the outcome is `Committed`,
   redacts the errors, saves the record as `record.json` through `IRunRecordStore` and returns a `RunReport` with the
   outcome, the record, `SaveResult.Saved` with the location of the record or `SaveResult.NotSaved` with the reason,
   the workspace, the commit and the archived workspace.

| Step | Ports it uses | Ends the run with |
|---|---|---|
| `CreateWorkspaceStep` | `IRepositoryHost.CloneUrl`, `IWorkspaceStore.CreateAsync` | nothing, it attaches the workspace to the run. A continuation ends with `BranchMoved` when its branch no longer exists on the remote, when the branch no longer holds the last pushed commit because the mirror does not know that commit or the tip is neither that commit nor a descendant of it, or when git cannot find a branch, commit or object while the workspace store creates the workspace |
| `RunAgentStep` | `AgentRunner`, `IHandoffStore.Create` | `TimedOut`, or `AgentFailed` when the agent did not finish cleanly |
| `KeepDocumentStep` | `IAgentDocumentStore.Keep` | nothing, it records how a [document of the agent](run-records.md#the-document-of-an-agent) ended |
| `CommitChangesStep` | `IWorkspaceGit.CommitChanges` with `PreparedRun.Author`, `TimeProvider` | `NoChanges` when the tree equals the base |
| `ScanCommitStep` | `SecretScanPolicy.NeedlesFor`, `IWorkspaceGit.FindSecret` | `SecretDetected` with `secret found in commit: <label>` |
| `FinishCommittedStep` | none | `Committed` |

`RunService` turns an `OperationCanceledException` into `Cancelled` when the cancellation token of the run is cancelled.
That outcome has no error text. Any other exception of the pipeline becomes `OrchestratorError`. The error of the run is
the message of the exception, and the exception text is logged only after the secrets are replaced by `***`. The
finalizer runs on every path once the run id exists, because it is fixed code and not a step.

### The parts

**Task file.** A markdown file whose name is the task id and whose first line is the title. It also holds a `## Kind`
section (or `### Kind`), and may hold `## Parent` and `## Depends on`, see [Task states](task-states.md). `cade enqueue` checks
all of them through `TaskFile.Read` before anything is inserted, and the id check is what keeps the branch name `agent/<id>` safe to use in a refspec.
See [Run records](run-records.md).

**Input rules.** The identifiers a run starts from are value objects in `src/Cade.Domain`. `TaskId`, `TaskTitle`,
`RepositoryId`, `BranchName` and `AgentBranch` are created through `Parse`, which checks the text and keeps it
unchanged. `AgentBranch.For` and `RunId.For` build their text from a `TaskId`. `TaskSpec` holds a parsed task file.
A failed check throws `InvalidInputException` with the value and the rule. `TaskId`, `RepositoryId` and `BranchName`
test one character at a time, so a trailing newline in an id, a repository or a branch is refused. A line break there
would end up in a path, a refspec or a clone URL.

| Type | Rule |
|---|---|
| `RepositoryId` | `<owner>/<name>` with exactly one `/`. The owner has ASCII letters, digits and `-`. The name adds `_` and `.` and is never `.` or `..`, so it cannot leave the mirror folder |
| `BranchName` | Not empty, and without whitespace or control characters |
| `AgentBranch` | `agent/` followed by a task id. `AgentBranch.For` builds it from a `TaskId` |
| `RunId` | `<task id>-<UTC yyyyMMddHHmmss>`, see [Run records](run-records.md) |

`tests/Cade.Tests/Domain` holds one test class for each identifier value object and for `TaskSpec`, and `SecretTests`,
`SecretSetTests` and `SecretPatternsTests` for the secret types. `RepositoryIdTests` includes `Rejects_names_that_leave_the_mirror_root`,
which refuses `.`, `..`, `test/.`, `test/..`, `a/b/c`, a name with a trailing newline, an empty owner or name, a space
in the owner and `_` in the owner.

**Secrets.** `SecretsFileStore` in `src/Cade.Adapters.Local/Secrets` implements the port `ISecretStore`. It reads the
keys that `AddClaudeCodeAgent` and `AddGitHubDelivery` register with `AddRequiredSecret` from a file that only the owner can access and returns them
as a `SecretSet`. `RunPreparation` loads the set, `RunAgentStep` hands it to `AgentRunner`, and
`ClaudeCodeCli.BuildCommand` takes the Claude token from it with `ClaudeCodeSecretKeys.OAuthToken`.
`GitHubRepositoryHost` and `GitHubItemHost` take the GitHub token with `GitHubSecretKeys.Token`. The Claude token goes into
the sandbox environment, the GitHub token is used by the orchestrator only. `ISecretStore.TryRead` is the one entry point for a
caller with a fallback. Those callers are `SecretRedaction.For`, `GatedStage`, `OutboxDispatcher` and `FailureText` of
the [panel](panel.md#a-request-that-fails).
`SecretsFileStore.TryRead` returns false with the message of a file that is missing, that group or others can access or
that cannot be read, or of a key that is missing or set twice, and any other exception still throws. See
[Configuration](../operations/configuration.md) and [Setup](../operations/setup.md).

**Mirror and workspace.** `GitWorkspaceStore` implements the port `IWorkspaceStore`. Its `CreateAsync` keeps a bare
copy of the target repository up to date through `RepositoryMirror`, clones a per-run workspace from it and creates the orchestrator's own git directory for the run,
so the sandbox never reaches GitHub. See [Git delivery](git-delivery.md).

**Sandbox.** `AgentRunner` creates the run network and starts the sidecars of the project on it, builds the `SandboxSpec`
and `SandboxSession` starts the sandbox image through `ISandboxRuntime` on that network, with the workspace at `/workspace`
the harness read-only at `/harness` and the handoff folder of the run at `/handoff`. The session removes the container before it returns, and the runner then removes
the sidecars and the network. The image and its managed settings are in
[Sandbox image](sandbox-image.md) and [Managed settings](managed-settings.md). The runtime is in
[Sandbox runtime](sandbox-runtime.md), and the proxy that is the only way out is in [Egress proxy](egress-proxy.md).
How the harness folder is used is in [Harness](harness.md).

**Parser.** `AgentRunner` hands each stdout line to `IAgentCli.ParseLine`. The Claude Code adapter implements it with
`StreamJsonParser`, which turns the line into events, and `AgentEventAccumulator` keeps the session, the result and the
tool call count. See [Agent run](agent-run.md).

**Commit, push and pull request.** The commit runs only after the container is gone. It uses the orchestrator's git
directory and never opens the agent's `.git`. `IWorkspaceGit.CommitChanges` makes the one commit from the files of the
workspace and `FindSecret` checks it. The run ends there. When the task reaches `delivering`, `TaskPipeline` writes a
push action, a pull request action and three gate actions, and `OutboxDispatcher` runs them later. The push publishes
`agent/<id>` from the commit. `PullRequestPublisher` finds the open pull request of the branch, updates its body when it
differs and creates a pull request only when there is none. The gate actions label the pull request `agent:routine` or
`agent:needs-decision` and post the gate comment. A change under `.github/workflows/` is never pushed. See
[Git delivery](git-delivery.md), [Task pipeline](task-pipeline.md) and [Trust ladder](trust-ladder.md).

**Run record.** `RunFinalizer` builds a `RunRecord` of four parts and hands it to `IRunRecordStore.SaveAsync`.
`FileRunRecordStore` stores it as `record.json` in `<DataRoot>/runs/<runId>/`, next to `transcript.jsonl` and
`stderr.log`, and returns the path. See [Run records](run-records.md).

### Outcome

The steps run in the order of the table and the first match wins. `KeepDocumentStep` runs behind `RunAgentStep` and has
no row, because it never ends a run.

| Step | Check | Outcome | Workspace |
|---|---|---|---|
| `RunAgentStep` | The agent timed out | `TimedOut` | archived |
| `RunAgentStep` | The exit code is not 0, there is no result line, or the result has `is_error` | `AgentFailed` | archived |
| `CommitChangesStep` | `CommitChanges` returns `null` | `NoChanges` | deleted, or archived when the delete fails |
| `ScanCommitStep` | `FindSecret` returns a needle | `SecretDetected` with `secret found in commit: <label>`, nothing pushed | archived |
| `FinishCommittedStep` | The commit passed the scan | `Committed`, the git directory stays for the push action | deleted, or archived when the delete fails |
| any step | The cancellation token is cancelled, see [Failure modes](#failure-modes) | `Cancelled` with no error text | archived once it exists |
| any step | An exception, except a cancel | `OrchestratorError` with the exception message | archived once it exists, so a failed mirror fetch or clone leaves none |

`RunFinalizer` archives the workspace of every outcome that `ArchivesWorkspace` to `<DataRoot>/kept/<runId>.tar` and deletes the folder. The
archive is a plain tar file, so listing it runs no code. If the archive fails, the folder stays and the message is added
to the errors of the record as `could not archive the workspace: <message>`. After that it deletes the orchestrator's git
directory of the run, except after `Committed`, where the push action still needs it. A failure
there is added as `could not delete the git directory: <message>` and changes nothing else. See
[Git delivery](git-delivery.md).

A failure to delete the workspace of a run that ended with `Committed` or `NoChanges` does not change the outcome.
`RunFinalizer` keeps the outcome and adds `could not delete the workspace: <message>` to the errors of the record. It
then archives the leftover workspace like any other. The task goes on as usual.

`TaskPipeline` maps the outcome onto the next state of the task, see [Task pipeline](task-pipeline.md#outcomes).

### Composition

`src/Cade.Worker/Program.cs` is the composition root of the worker and holds no logic. It creates a host with
`Host.CreateEmptyApplicationBuilder`, calls `AddCommand` on the builder and then one extension method on
`IServiceCollection` for each module, in this order.

| Extension | Project |
|---|---|
| `AddCadeApplication`, `AddCadeQueue`, `AddCadeIntake`, `AddCadeRepositoryCopy` | `Cade.Application` |
| `AddClaudeCodeAgent` | `Cade.Adapters.ClaudeCode` |
| `AddDockerSandbox` | `Cade.Adapters.Docker` |
| `AddFileStorage`, `AddGitWorkspaces` | `Cade.Adapters.Local` |
| `AddMirrorLock` | `Cade.Application` |
| `AddGitHarness` | `Cade.Adapters.Local` |
| `AddGitHubDelivery` | `Cade.Adapters.GitHub` |
| `AddPostgres` | `Cade.Adapters.Postgres` |
| `AddOpenTelemetryExport` | `Cade.Adapters.OpenTelemetry` |
| `AddKafkaRunEvents` | `Cade.Adapters.Kafka` |

`AddCommand` registers `AddWorkerLoops`, the four hosted services of the worker and two more, for intake and for the night, when a
repository is configured, and one for the repository copy when its poll time is above 0 too, only for `cade worker`, so `enqueue` and `retry` start no loop. `RunCommandAsync` then runs the command on the built host. The adapter types are `internal`, so the
Worker can reach them only through these extensions. Each extension binds and validates its own section of the
configuration, see [Configuration](../operations/configuration.md).

The command line lives in `src/Cade.Worker/CommandLine`. `CommandArguments.TryParse` checks the arguments before any
configuration is read, so a usage error always wins. `RunCommandAsync` in `src/Cade.Worker/Hosting/` does these
steps in order.

1. A usage error prints the usage line and returns 2. A malformed or unreadable `appsettings.json` prints its message
   and returns 3.
2. Every retired configuration key prints its new name, one line each, and returns 3.
3. `IStartupValidator` validates the options before the host starts, so the host has nothing to log. A bad value prints
   its message and returns 3, and so does a value that cannot be converted to its type.
4. For `worker`, `ISchemaMigrator.MigrateAsync` runs before `IHost.StartAsync`, so no hosted service sees a database
   without its tables. `RoleProfiles.RecordDefaultsAsync` follows it and writes the values that the file gives each
   agent role, see [Role settings](role-settings.md#the-start-of-the-worker). Ctrl+C or SIGTERM during these two returns
   0. `IHost.StartAsync` then lets `ConsoleLifetime` take Ctrl+C, SIGTERM and SIGQUIT.
5. `WorkerCommand` waits until the host is stopping and returns 0. When `QueueWorkerService` recorded a failed startup
   sweep in `WorkerFailure`, the command throws it instead, see [Worker](worker.md#failure-modes).
6. `EnqueueCommand` and `RetryCommand` check their input, apply the migrations and call `ITaskQueue`. They return 0, or
   1 for a refused retry.
7. Any other exception prints its message and returns 3. An exception that is not a `CadeException` is also logged with
   its stack trace.
8. `IHost.StopAsync` runs in a `finally`.

The exit codes are the members of the internal enum `ExitCode`. Logs go to stderr at every level, so stdout holds only
the lines of `enqueue` and `retry`. The levels come from the `Logging` section, and the console formatter includes the
log scopes, so a line shows the task, the attempt and during a run the run id.

## Failure modes

| Situation | Result |
|---|---|
| The task file does not exist, cannot be read or is invalid, or a harness file for the repository is missing or invalid | `cade enqueue` prints one line on stderr and exits with 3. Nothing is inserted, see [Setup](../operations/setup.md#enqueue-a-task) |
| The repository argument is not `<owner>/<name>` or the base branch is empty or has whitespace or control characters | `RepositoryId.Parse` or `BranchName.Parse` throws `InvalidInputException` before anything is inserted. The command prints the message on stderr and exits with 3 |
| An option has a bad value, a retired key is set, or `appsettings.json` is malformed or unreadable | The command prints the message on stderr, one line for each retired key, and exits with 3 before it reads the task file, see [Configuration](../operations/configuration.md) |
| The secrets file is invalid, the git identity is missing, or Docker cannot name the image, at the start of an attempt | `RunPreparation` throws before the run id exists, and `TaskPipeline` queues the task again after 60 seconds, see [Task pipeline](task-pipeline.md#failure-modes). No container, run id or record exists |
| Any other exception of a step, such as a failed mirror fetch | The record has `OrchestratorError` and the message, with both tokens replaced by `***`. The workspace is archived once it exists. |
| Ctrl+C, SIGTERM or SIGQUIT while the worker runs | `ConsoleLifetime` cancels the `ApplicationStopping` token, which stops every slot. The attempt is cancelled through the token of its lease keeper, `RunPipeline` checks it before each step, and `SandboxSession` removes the container when the agent is running. The mirror fetch and the clone observe the token while data is transferred, and each checks it before it starts. The commit and the secret scan take no token, so a cancel during them takes effect before the next step. A step that has already finished the run keeps its outcome, so a cancel that arrives after the agent exited with `TimedOut`, `AgentFailed`, `NoChanges` or `SecretDetected` changes nothing. A cancelled run has the outcome `Cancelled` with no error text, its workspace is archived and the task returns to `queued` without spending an attempt, see [Worker](worker.md#slots-and-leases) |
| `IRunRecordStore.SaveAsync` throws (for example `IOException` or `UnauthorizedAccessException`) after the run started | `RunFinalizer` catches it, adds the error `could not save the run record: <message>` to the record and returns a report with `SaveResult.NotSaved` and that text as its reason. The task goes to `needs_human` with that reason, although a container may have run. `record.json` is missing, so check `<DataRoot>/runs/<runId>/` |

## Tests

The scenarios in `tests/Cade.Tests/Application/Runs/RunScenarioTests.cs` are the executable specification of a run. Each
name is a sentence about a run, and each body sets the world up, runs one task and checks the result. They run
the real `RunService`, the real Local adapters and a `ScriptedSandboxRuntime`, so they need no Docker. The driver is
`RunScenario`, see [Testing](testing.md). `RunScenarioDockerTests` runs six of the same cases against the image
`cade/fake-claude:test` and carries `[Trait("Category", "Docker")]`. A run pushes nothing and opens no pull request, and
`FakeRepositoryHost` stands in for GitHub. The command line has its own tests, see [Testing](testing.md).
`RunPreparationTests` uses `SpyRuntime`, which throws when a container is started.

| Test | What it proves |
|---|---|
| `Invalid_secrets_fail_before_any_container_starts` | a secrets file without `CADE_GITHUB_TOKEN` throws, no container starts and `<DataRoot>/runs` stays empty |
| `Missing_project_harness_fails_before_any_container_starts` | a repository whose project has no `CLAUDE.md` throws with the same result |
| `Fix_request_renders_the_fix_template`, `Review_request_renders_the_review_template_with_the_review_skill` | `RunPreparation` renders the template of the request with its input |
| `Continuation_without_a_request_renders_as_today` | a continuation whose request is null renders the same prompt as one with an empty request, the owner's ask for a new attempt |
| `Broken_template_fails_before_the_run_exists`, `Prompt_over_the_argument_limit_fails_before_the_run_exists` | an unknown placeholder throws `InvalidInputException` and a prompt over 120 000 bytes gives `RunPreparationResult.OversizedPrompt`, no container starts and `<DataRoot>/runs` stays empty |
| `Implement_kind_definition`, `Fix_kind_definition_serves_fix_and_continue`, `Review_kind_definition` | the registered definition that serves each request records `Implement`, `Fix` or `Review`, has the writer or the reviewer role, builds from the values of its section an `AgentProfile` that asks for a verdict only in a review run, gives the `PromptKind` of the request and holds its steps. A `FixRequest` and a `ContinueRequest` resolve to one `FixKind`, which holds the step list of `ImplementKind` itself |
| `A_run_whose_agent_edits_the_readme_commits_it_and_keeps_its_git_directory` | the outcome is `Committed`, no draft goes out, the remote has no agent branch, the git directory of the run holds `agent/<id>` with one commit over the base commit by the given author, the saved record reads back equal to `record.json` at the returned path, the transcript has 5 lines and the workspace is gone |
| `A_run_starts_its_sandbox_on_its_own_network_and_removes_it` | the started spec has the run network of the run and the role `Agent`, and the events are `create-network`, `start`, `remove` and `remove-network` in that order |
| `A_run_mounts_its_handoff_folder_and_keeps_what_the_agent_wrote` | the started spec mounts `<DataRoot>/runs/<runId>/handoff`, and `IHandoffStore.Read` returns the handoff that the scripted agent wrote there |
| `A_run_without_sidecars_starts_none` | the sample project has no `sidecars.json`, so no `start-sidecar` event is recorded |
| `A_run_with_a_sidecar_starts_it_before_the_sandbox_and_passes_its_variable` | with a `sidecars.json` the sidecar starts after the network and before the sandbox, the sandbox gets `CADE_PROJECT` and the connection variable without `{password}`, and the sidecar is removed before the network |
| `A_run_whose_agent_changes_nothing_ends_with_NoChanges_and_deletes_its_workspace` | `NoChanges`, no draft, no agent branch on the remote, workspace deleted |
| `A_run_whose_agent_fails_ends_with_AgentFailed_and_archives_its_workspace` | `AgentFailed` with exit code 1, no draft, the workspace archived in `kept/` and its git directory gone |
| `A_run_whose_agent_never_finishes_ends_with_TimedOut` | `TimedOut` with no exit code, the container removed, the workspace archived |
| `A_run_whose_agent_commits_a_token_pushes_nothing` | `SecretDetected` with `secret found in commit: CLAUDE_CODE_OAUTH_TOKEN`, no draft, nothing pushed |
| `A_run_whose_workspace_cannot_be_created_records_the_error_without_the_token` | the error of the record holds `***` where the message held the GitHub token |
| `A_run_that_fails_after_it_started_still_writes_its_record` | `record.json` exists, the outcome is `OrchestratorError` and `baseCommit` is empty |
| `A_run_whose_workspace_cannot_be_archived_records_why` | the archive failure follows the earlier error in the joined `error` field and the folder stays |
| `A_run_whose_git_directory_cannot_be_deleted_keeps_its_outcome_and_records_why` | for a run with `NoChanges`, the outcome stays and the record says why the git directory is still there |
| `A_run_whose_workspace_cannot_be_deleted_keeps_its_outcome_and_records_why` | the outcome `Committed` stays, the record says why the workspace could not be deleted and the leftover is archived |
| `A_cancelled_run_removes_its_sandbox_and_archives_its_workspace` | a cancel after the first line of agent output removes the container and archives the workspace. The outcome is `Cancelled` |
| `A_run_cancelled_between_steps_starts_no_further_step` | a cancel right after the workspace is created gives `Cancelled` with no error text, no container is started and the workspace is archived |
| `A_cancel_exception_without_a_cancel_request_is_an_orchestrator_error` | a `TaskCanceledException` thrown by the sandbox runtime while the run token is not cancelled gives `OrchestratorError` with the exception message in the record, not `Cancelled` |
| `Fake_success_ends_with_a_commit_and_a_record` | the Docker run of the first scenario, with the same checks |
| `Agent_without_changes_commits_nothing` | the Docker run of the no change scenario |
| `Failed_agent_keeps_workspace_and_records_AgentFailed` | the Docker run of the failing agent |
| `Commit_with_a_secret_is_not_pushed` | the Docker run of the leaking agent, `SecretDetected` naming `CLAUDE_CODE_OAUTH_TOKEN` and not its value |

`RunTests` in `tests/Cade.Tests/Domain/Runs` covers the `Run` entity, and `RunPipelineTests` and `ProvenanceFactoryTests`
in `tests/Cade.Tests/Application/Runs` cover the step lists and the provenance values. The task pipeline has its own tests, see
[Task pipeline](task-pipeline.md#tests).
