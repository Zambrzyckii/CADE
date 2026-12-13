# Overview

## Purpose

This page follows one task through the `run-once` command and links the page of each part. `RunService` in
`src/Cade.Application/Runs/RunService.cs` runs one task from a prepared input to a saved record. The command line in
front of it is `src/Cade.Worker`, which composes the modules, reads the task and prints the result. Stage 0
runs one task file at a time and has no queue. The projects of the solution and the rules between them are in
[Solution](solution.md).

## How it works

A run has a preparation phase and an execution phase. The line between them is the moment the run id exists.

```mermaid
flowchart TD
    C[RunOnceCommand] -->|TaskSpec, RepositoryId, BranchName| S[RunService]
    S --> P[RunPreparation]
    P -->|secrets, instructions, template, harness version, image| S
    P -. exception, nothing created .-> X[RunCommandAsync returns 3]
    S --> R[Run.Start creates the run id]
    R --> L[RunPipeline]
    L --> S1[CreateWorkspaceStep]
    S1 --> S2[RunAgentStep]
    S2 --> S3[CommitChangesStep]
    S3 --> S4[ScanCommitStep]
    S4 --> S5[PushBranchStep]
    S5 --> S6[OpenPullRequestStep]
    S2 -. TimedOut or AgentFailed .-> F
    S3 -. NoChanges .-> F
    S4 -. SecretDetected .-> F
    S6 -->|PullRequestOpened| F[RunFinalizer]
    L -. a cancel becomes Cancelled, any other exception OrchestratorError .-> F
    F --> F1[archive or discard the workspace, delete the git directory]
    F1 --> F2[save the record with a token that cannot cancel]
    F2 --> C
```

`RunCommandAsync` validates the arguments and the configuration first. Then `RunOnceCommand` checks the task file, the
repository and the base branch, and `RunPreparation` checks the rest. Nothing is created before all of them pass. The numbers in the list below are the order of the code.

1. `RunOnceCommand` reads the task file with `TaskFile.Read` and parses the repository and the base branch. When the task file
   and the secrets file are both invalid, the error about the task file is the one reported, because the secrets file
   is not read until the next step.
2. `RunPreparation.PrepareAsync` loads the secrets file, loads `harness/projects/<project>/CLAUDE.md` and
   `harness/prompts/task.md`, reads the harness version, reads the commit author through `ICommitAuthorSource` and
   asks the sandbox runtime for the image id. A failure here throws and leaves no run id, no run directory and no
   record, so a missing git identity fails before a container starts. It returns a `PreparedRun`, which holds the author.
3. `RunService` creates the `Run` with `Run.Start`, which builds the run id from the task id and the time of its
   `TimeProvider`. It opens a log scope with the run id and the task id.
4. `RunPipeline` checks the cancellation token before each step, runs the steps in order and stops at the first one that
   finishes the run. Each step records its facts
   on the `Run` and returns `StepResult.Continue` or `StepResult.Finish(outcome)`. The order is written in one place,
   `AddCadeApplication`. A list of steps that ends without an outcome is a bug and throws `InvalidOperationException`.
5. `RunFinalizer` archives or deletes the workspace, deletes the git directory, redacts the errors, saves the record as
   `record.json` through `IRunRecordStore` and returns a `RunReport` with the outcome, the pull request, the path of the
   record and the archived workspace.

| Step | Ports it uses | Ends the run with |
|---|---|---|
| `CreateWorkspaceStep` | `IRepositoryHost.CloneUrl`, `IWorkspaceStore.CreateAsync` | nothing, it attaches the workspace to the run |
| `RunAgentStep` | `AgentRunner`, `PromptTemplate.Render` | `TimedOut`, or `AgentFailed` when the agent did not finish cleanly |
| `CommitChangesStep` | `IWorkspaceGit.CommitChanges` with `PreparedRun.Author`, `TimeProvider` | `NoChanges` when the tree equals the base |
| `ScanCommitStep` | `SecretScanPolicy.NeedlesFor`, `IWorkspaceGit.FindSecret` | `SecretDetected` with `secret found in commit: <label>` |
| `PushBranchStep` | `IRepositoryHost.PushTarget`, `IWorkspaceGit.PushBranchAsync` | nothing |
| `OpenPullRequestStep` | `PullRequestBody`, `PullRequestPublisher` | `PullRequestOpened` |

`RunService` turns an `OperationCanceledException` into `Cancelled` when the cancellation token of the run is cancelled.
That outcome has no error text. Any other exception of the pipeline becomes `OrchestratorError`. The error of the run is
the message of the exception, and the exception text is logged only after the secrets are replaced by `***`. The
finalizer runs on every path once the run id exists, because it is fixed code and not a step.

### The parts

**Task file.** A markdown file whose name is the task id and whose first line is the title. It also holds a `## Kind`
section, and may hold `## Parent` and `## Depends on`, see [Task states](task-states.md). `TaskFile.Read` checks
all of them before anything is created, and the id check is what keeps the branch name `agent/<id>` safe to use in a refspec.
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
| `AgentBranch` | `agent/` followed by at least one character. `AgentBranch.For` builds it from a `TaskId` |
| `RunId` | `<task id>-<UTC yyyyMMddHHmmss>`, see [Run records](run-records.md) |

`tests/Cade.Tests/Domain` holds one test class for each identifier value object and for `TaskSpec`, and `SecretTests` and
`SecretSetTests` for the secret types. `RepositoryIdTests` includes `Rejects_names_that_leave_the_mirror_root`,
which refuses `.`, `..`, `test/.`, `test/..`, `a/b/c`, a name with a trailing newline, an empty owner or name, a space
in the owner and `_` in the owner.

**Secrets.** `SecretsFileStore` in `src/Cade.Adapters.Local/Secrets` implements the port `ISecretStore`. It reads the
keys that `AddClaudeCodeAgent` and `AddGitHubDelivery` register with `AddRequiredSecret` from a file that only the owner can access and returns them
as a `SecretSet`. `RunPreparation` loads the set, `RunAgentStep` hands it to `AgentRunner`, and
`ClaudeCodeCli.BuildCommand` takes the Claude token from it with `ClaudeCodeSecretKeys.OAuthToken`.
`GitHubRepositoryHost` takes the GitHub token with `GitHubSecretKeys.Token`. The Claude token goes into the sandbox
environment, the GitHub token is used by the orchestrator only. See [Configuration](../operations/configuration.md) and
[Setup](../operations/setup.md).

**Mirror and workspace.** `GitWorkspaceStore` implements the port `IWorkspaceStore`. Its `CreateAsync` keeps a bare
copy of the target repository up to date through `RepositoryMirror`, clones a per-run workspace from it and creates the orchestrator's own git directory for the run,
so the sandbox never reaches GitHub. See [Git delivery](git-delivery.md).

**Sandbox.** `AgentRunner` builds the `SandboxSpec` and `SandboxSession` starts the sandbox image through
`ISandboxRuntime` with the workspace at `/workspace` and the harness read-only at `/harness`. The session removes the
container before it returns. The image and its managed settings are in
[Sandbox image](sandbox-image.md) and [Managed settings](managed-settings.md). The runtime is in
[Sandbox runtime](sandbox-runtime.md), and the proxy that is the only way out is in [Egress proxy](egress-proxy.md).
How the harness folder is used is in [Harness](harness.md).

**Parser.** `AgentRunner` hands each stdout line to `IAgentCli.ParseLine`. The Claude Code adapter implements it with
`StreamJsonParser`, which turns the line into events, and `AgentEventAccumulator` keeps the session, the result and the
tool call count. See [Agent run](agent-run.md).

**Commit, push and pull request.** These run only after the container is gone. They use the orchestrator's git
directory and never open the agent's `.git`. `IWorkspaceGit.CommitChanges` makes the one commit from the files of the
workspace, `FindSecret` checks it, `PushBranchAsync` publishes `agent/<id>` from that commit. `OpenPullRequestStep` then hands the draft to `PullRequestPublisher`, which finds the open pull request of the branch,
updates its body when it differs and creates a pull request only when there is none. See [Git delivery](git-delivery.md).

**Run record.** `RunFinalizer` builds a `RunRecord` of four parts and hands it to `IRunRecordStore.SaveAsync`.
`FileRunRecordStore` stores it as `record.json` in `<DataRoot>/runs/<runId>/`, next to `transcript.jsonl` and
`stderr.log`, and returns the path. See [Run records](run-records.md).

### Outcome

The steps run in the order of the table and the first match wins.

| Step | Check | Outcome | Workspace |
|---|---|---|---|
| `RunAgentStep` | The agent timed out | `TimedOut` | archived |
| `RunAgentStep` | The exit code is not 0, there is no result line, or the result has `is_error` | `AgentFailed` | archived |
| `CommitChangesStep` | `CommitChanges` returns `null` | `NoChanges` | deleted, or archived when the delete fails |
| `ScanCommitStep` | `FindSecret` returns a needle | `SecretDetected` with `secret found in commit: <label>`, nothing pushed | archived |
| `OpenPullRequestStep` | Push and pull request succeed | `PullRequestOpened` with the URL | deleted, or archived when the delete fails |
| any step | The cancellation token is cancelled, see [Failure modes](#failure-modes) | `Cancelled` with no error text | archived once it exists |
| any step | An exception, except a cancel and a failed `IRunRecordStore.SaveAsync` | `OrchestratorError` with the exception message | archived once it exists, so a failed mirror fetch or clone leaves none |

`RunFinalizer` archives the workspace of every kept outcome to `<DataRoot>/kept/<runId>.tar` and deletes the folder. The
archive is a plain tar file, so listing it runs no code. If the archive fails, the folder stays and the message is added
to the errors of the record as `could not archive the workspace: <message>`. After that, for every outcome, it deletes
the orchestrator's git directory of the run. A failure there is added as `could not delete the git directory:
<message>` and changes nothing else. See [Git delivery](git-delivery.md).

A failure to delete the workspace of a run that ended with `PullRequestOpened` or `NoChanges` does not change the
outcome. `RunFinalizer` keeps the outcome and the pull request URL and adds `could not delete the workspace: <message>`
to the errors of the record. It then archives the leftover workspace like any kept one. The command still exits with 0.

The command exits with 0 for `PullRequestOpened` and `NoChanges` and with 1 for the rest.
[Setup](../operations/setup.md) shows the output.

### Composition

`src/Cade.Worker/Program.cs` is the composition root and holds no logic. It creates a host with
`Host.CreateEmptyApplicationBuilder`, calls `AddRunOnceCommand` on the builder and then one extension method on
`IServiceCollection` for each module, in this order.

| Extension | Project |
|---|---|
| `AddCadeApplication` | `Cade.Application` |
| `AddClaudeCodeAgent` | `Cade.Adapters.ClaudeCode` |
| `AddDockerSandbox` | `Cade.Adapters.Docker` |
| `AddFileStorage`, `AddGitWorkspaces`, `AddGitHarness` | `Cade.Adapters.Local` |
| `AddGitHubDelivery` | `Cade.Adapters.GitHub` |

`RunCommandAsync` then runs the command on the built host. The adapter types are `internal`, so the Worker can reach
them only through these extensions. Each extension binds and validates its own section of the configuration, see
[Configuration](../operations/configuration.md).

The command line lives in `src/Cade.Worker/CommandLine`. `RunOnceArguments.TryParse` checks the arguments before any
configuration is read, so a usage error always wins. `RunCommandAsync` does these steps in order.

1. A usage error prints the usage line and returns 2. A malformed or unreadable `appsettings.json` prints its message
   and returns 3.
2. A retired configuration key prints its new name and returns 3.
3. `IStartupValidator` validates the options before the host starts, so the host has nothing to log. A bad value prints
   its message and returns 3. `IHost.StartAsync` then lets `ConsoleLifetime` take Ctrl+C, SIGTERM and SIGQUIT.
4. `RunOnceCommand` runs with the `ApplicationStopping` token as its cancellation token and returns 0 or 1.
5. Any other exception prints its message and returns 3. An exception that is not a `CadeException` is also logged with
   its stack trace.
6. `IHost.StopAsync` runs in a `finally`.

The exit codes are the members of the internal enum `ExitCode`. Logs go to stderr at every level, so stdout holds only
the `outcome:`, `pull request:` and `record:` lines. The levels come from the `Logging` section.

## Failure modes

| Situation | Result |
|---|---|
| The secrets file, the task file or a harness file is invalid, the git identity is missing, or Docker cannot name the image | `RunService.RunAsync` or `TaskFile.Read` throws, `RunCommandAsync` prints the message on stderr and exits with 3. No container, run id or record exists. |
| The repository argument is not `<owner>/<name>` or the base branch is empty or has whitespace or control characters | `RepositoryId.Parse` or `BranchName.Parse` throws `InvalidInputException` before anything is created. `RunCommandAsync` prints the message on stderr and exits with 3. No container, run id or record exists. |
| An option has a bad value, a retired key is set, or `appsettings.json` is malformed or unreadable | The command prints the message on stderr and exits with 3 before the task file is read, see [Configuration](../operations/configuration.md) |
| Any other exception of a step, such as a failed mirror fetch | The record has `OrchestratorError` and the message, with both tokens replaced by `***`. The workspace is archived once it exists. |
| Ctrl+C, SIGTERM or SIGQUIT while the command runs | `ConsoleLifetime` cancels the `ApplicationStopping` token that `RunOnceCommand` passes to `RunService.RunAsync`. A cancel during the input checks (the image id) reaches `RunCommandAsync`, which exits with 3 and writes no record. Once the run id exists, the record has `Cancelled` with no error text and the command exits with 1. `RunPipeline` checks the token before each step, so no step starts after a cancel. `SandboxSession` removes the container when the agent is running. The mirror fetch, the clone and the push observe the token while data is transferred, and each checks it before it starts. The commit and the secret scan take no token, so a cancel during them takes effect before the next step. A step that has already finished the run keeps its outcome, so a cancel that arrives after the agent exited with `TimedOut`, `AgentFailed`, `NoChanges` or `SecretDetected` changes nothing. A cancel during the pull request request stops the wait for GitHub's answer, so the record has `Cancelled` with the `agent/` branch pushed and a pull request that may still have been created. The workspace is archived once it exists. |
| The remote refuses the push | `PushBranchAsync` throws `PushRejectedException`, so the record has `OrchestratorError` and the workspace is archived |
| `IRunRecordStore.SaveAsync` throws (for example `IOException` or `UnauthorizedAccessException`) after the run started | It is the only exception that escapes `RunService.RunAsync` after the run id exists. `RunCommandAsync` prints the message on stderr and exits with 3, although a container may have run and a pull request may exist. `record.json` is missing, so check `<DataRoot>/runs/<runId>/` and the remote |

## Tests

The scenarios in `tests/Cade.Tests/Application/RunScenarioTests.cs` are the executable specification of a run. Each
name is a sentence about a run, and each body sets the world up, runs one task and checks the result. They run
the real `RunService`, the real Local adapters and a `ScriptedSandboxRuntime`, so they need no Docker. The driver is
`RunScenario`, see [Testing](testing.md). `RunScenarioDockerTests` runs four of the same cases against the image
`cade/fake-claude:test` and carries `[Trait("Category", "Docker")]`. It pushes to a bare repository in a temporary
directory and opens no real pull request, because `FakeRepositoryHost` stands in for GitHub.
`RunPreparationTests` uses `SpyRuntime`, which throws when a container is started.

| Test | What it proves |
|---|---|
| `Invalid_secrets_fail_before_any_container_starts` | a secrets file without `CADE_GITHUB_TOKEN` throws, no container starts and `<DataRoot>/runs` stays empty |
| `Missing_project_harness_fails_before_any_container_starts` | a repository whose project has no `CLAUDE.md` throws with the same result |
| `A_run_whose_agent_edits_the_readme_opens_a_pull_request_and_deletes_its_workspace` | the outcome is `PullRequestOpened`, one draft goes out with the agent branch and the base `main`, the remote has `agent/<id>` with one commit over `main` by the given author, the saved record reads back equal to `record.json` at the returned path, the transcript has 5 lines and the workspace is gone |
| `A_run_whose_agent_changes_nothing_ends_with_NoChanges_and_deletes_its_workspace` | `NoChanges`, no draft, no agent branch on the remote, workspace deleted |
| `A_run_whose_agent_fails_ends_with_AgentFailed_and_archives_its_workspace` | `AgentFailed` with exit code 1, no draft, the workspace archived in `kept/` and its git directory gone |
| `A_run_whose_agent_never_finishes_ends_with_TimedOut` | `TimedOut` with no exit code, the container removed, the workspace archived |
| `A_run_whose_agent_commits_a_token_pushes_nothing` | `SecretDetected` with `secret found in commit: CLAUDE_CODE_OAUTH_TOKEN`, no draft, nothing pushed |
| `A_run_for_a_branch_with_an_open_pull_request_reuses_it` | the URL of the open pull request is the result and no draft is created |
| `A_run_whose_workspace_cannot_be_created_records_the_error_without_the_token` | the error of the record holds `***` where the message held the GitHub token |
| `A_run_that_fails_after_it_started_still_writes_its_record` | `record.json` exists, the outcome is `OrchestratorError` and `baseCommit` is empty |
| `A_run_whose_workspace_cannot_be_archived_records_why` | the archive failure follows the earlier error in the joined `error` field and the folder stays |
| `A_run_whose_git_directory_cannot_be_deleted_keeps_its_outcome_and_records_why` | the outcome and the pull request URL stay, the record says why the git directory is still there |
| `A_run_whose_workspace_cannot_be_deleted_keeps_its_outcome_and_records_why` | the outcome and the pull request URL stay, the record says why the workspace could not be deleted and the leftover is archived |
| `A_cancelled_run_removes_its_sandbox_and_archives_its_workspace` | a cancel after the first line of agent output removes the container and archives the workspace. The outcome is `Cancelled` |
| `A_run_cancelled_between_steps_starts_no_further_step` | a cancel right after the workspace is created gives `Cancelled` with no error text, no container is started and the workspace is archived |
| `A_cancel_exception_without_a_cancel_request_is_an_orchestrator_error` | a `TaskCanceledException` thrown by the pull request lookup while the run token is not cancelled gives `OrchestratorError` with the exception message in the record, not `Cancelled` |
| `Fake_success_ends_with_a_pull_request_and_a_record` | the Docker run of the first scenario, with the same checks |
| `Agent_without_changes_opens_no_pull_request` | the Docker run of the no change scenario |
| `Failed_agent_keeps_workspace_and_records_AgentFailed` | the Docker run of the failing agent |
| `Commit_with_a_secret_is_not_pushed` | the Docker run of the leaking agent, `SecretDetected` naming `CLAUDE_CODE_OAUTH_TOKEN` and not its value |

`RunTests` in `tests/Cade.Tests/Domain` covers the `Run` entity, and `RunPipelineTests` and `ProvenanceFactoryTests` in
`tests/Cade.Tests/Application` cover the step loop and the provenance values.
