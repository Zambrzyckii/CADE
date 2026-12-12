# Overview

## Purpose

This page follows one task through the `run-once` command and links the page of each part. `RunOnce` in
`src/Cade.Worker/Runs/RunOnce.cs` wires the parts together, and `src/Cade.Worker/Program.cs` is the command line in
front of it. Stage 0 runs one task file at a time and has no queue. The projects of the solution and the rules
between them are in [Solution](solution.md).

## How it works

```mermaid
flowchart TD
    T[Task file] --> R[RunOnce]
    X[Secrets file] --> R
    R --> M[Bare mirror]
    M --> W[Workspace]
    W --> S[Sandbox]
    S -->|stream-json| P[Parser]
    S -. egress .-> Q[Proxy]
    P --> R
    R --> C[Commit]
    C --> G[Push]
    G --> PR[Pull request]
    R --> D[Run record]
```

`RunOnce.ExecuteAsync` checks its inputs first (task file, secrets file, repository, base branch, harness files) and only then creates
anything. The numbers in the list below are the order of the code.

1. It loads the secrets file and the task file, checks the repository and the base branch, loads
   `harness/projects/<project>/CLAUDE.md` and `harness/prompts/task.md`, reads the harness version and asks the sandbox runtime
   for the image id. A failure here throws and leaves no run id, no run
   directory and no record.
2. It creates the run id and the run directory, fetches the mirror, clones the workspace and renders the prompt.
3. It runs the agent and gets the transcript, the stderr file and an `AgentTelemetry`.
4. It picks the outcome and, only for a clean finish, commits, scans, pushes and opens the pull request.
5. It saves the record as `record.json` through `IRunRecordStore` and returns the record and the path of the file.

### The parts

**Task file.** A markdown file whose name is the task id and whose first line is the title. `TaskFile.Read` checks
both before anything is created, and the id check is what keeps the branch name `agent/<id>` safe to use in a refspec.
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
keys that `Program.cs` registers from a file that only the owner can access and returns them as a `SecretSet`.
`RunOnce` passes the set to `AgentRunner`, and `ClaudeCodeCli.BuildCommand` takes the Claude token from it with
`ClaudeCodeSecretKeys.OAuthToken`. `GitHubRepositoryHost` takes the GitHub token with `GitHubSecretKeys.Token`. The Claude token goes
into the sandbox environment, the GitHub token is used by the orchestrator only. See
[Configuration](../operations/configuration.md) and [Setup](../operations/setup.md).

**Mirror and workspace.** `GitWorkspaceStore` implements the port `IWorkspaceStore`. Its `CreateAsync` keeps a bare
copy of the target repository up to date through `RepositoryMirror` and clones a per-run workspace from it, so the
sandbox never reaches GitHub. See [Git delivery](git-delivery.md).

**Sandbox.** `AgentRunner` builds the `SandboxSpec` and `SandboxSession` starts the sandbox image through
`ISandboxRuntime` with the workspace at `/workspace` and the harness read-only at `/harness`. The session removes the
container before it returns. The image and its managed settings are in
[Sandbox image](sandbox-image.md) and [Managed settings](managed-settings.md). The runtime is in
[Sandbox runtime](sandbox-runtime.md), and the proxy that is the only way out is in [Egress proxy](egress-proxy.md).
How the harness folder is used is in [Harness](harness.md).

**Parser.** `AgentRunner` hands each stdout line to `IAgentCli.ParseLine`. The Claude Code adapter implements it with
`StreamJsonParser`, which turns the line into events, and `AgentEventAccumulator` keeps the session, the result and the
tool call count. See [Agent run](agent-run.md).

**Commit, push and pull request.** These run only after the container is gone, because the agent can write the
workspace's `.git`. `IWorkspaceGit.CommitChanges` makes the one commit, `FindSecret` checks it,
`PushBranchAsync` publishes `agent/<id>`. `RunOnce` then asks `IRepositoryHost` for an open pull request for the branch
and asks it to create one only when there is none. See [Git delivery](git-delivery.md).

**Run record.** `RunOnce` builds a `RunRecord` of four parts and hands it to `IRunRecordStore.SaveAsync`.
`FileRunRecordStore` stores it as `record.json` in `<DataRoot>/runs/<runId>/`, next to `transcript.jsonl` and
`stderr.log`, and returns the path. See [Run records](run-records.md).

### Outcome

`RunOnce` checks these in order and the first match wins.

| Check | Outcome | Workspace |
|---|---|---|
| The agent timed out | `TimedOut` | kept |
| The exit code is not 0, there is no result line, or the result has `is_error` | `AgentFailed` | kept |
| `CommitChanges` returns `null` | `NoChanges` | deleted |
| `FindSecret` returns a needle | `OrchestratorError` with `secret found in commit: <label>`, nothing pushed | kept |
| Push and pull request succeed | `PullRequestOpened` with the URL | deleted |
| Any other exception after the run directory step starts, except a failed `IRunRecordStore.SaveAsync` | `OrchestratorError` with the exception message | kept once it exists, so a failed mirror fetch or clone leaves none |

Before the record is written, `RunOnce` renames the top-level `.git` of every kept workspace to `.git.untrusted`. That
removes only the most obvious trigger, because the agent can plant a bare repository layout anywhere in the
workspace. The protection is the rule never to run git or open a git-aware tool in a kept workspace. If the rename
fails, `Program` prints a warning on stderr. See [Git delivery](git-delivery.md).

The command exits with 0 for `PullRequestOpened` and `NoChanges` and with 1 for the rest. [Setup](../operations/setup.md)
shows the output.

## Failure modes

| Situation | Result |
|---|---|
| The secrets file, the task file or a harness file is invalid, or Docker cannot name the image | `ExecuteAsync` throws, `Program` prints the message on stderr and exits with 3. No container, run id or record exists. |
| The repository argument is not `<owner>/<name>` or the base branch is empty or has whitespace or control characters | `RepositoryId.Parse` or `BranchName.Parse` throws `InvalidInputException` before anything is created. `Program` prints the message on stderr and exits with 3. No container, run id or record exists. |
| Any other exception after the run directory step starts, such as a failed mirror fetch | The record has `OrchestratorError` and the message, with both tokens replaced by `***`. The workspace stays once it exists. |
| Ctrl+C or SIGTERM while the command runs | `Program` cancels the token passed to `ExecuteAsync`. `SandboxSession` removes the container, the record has `OrchestratorError` with `The operation was canceled.` and the command exits with 1. A cancel during the input checks (the image id) reaches `Program`, which exits with 3 and writes no record. The mirror fetch, the clone, the commit, the secret scan and the push take no token, so a cancel during the fetch or clone takes effect at the agent start. After the agent exits a cancel is ignored, and the outcome is the one the run would have had, unless the run reaches the pull request request. There the cancel stops the wait for GitHub's answer, the record has `OrchestratorError` with `A task was canceled.` and the command exits with 1, with the `agent/` branch pushed and a pull request that may still have been created. The run therefore stops only at the input checks, during the agent and at the pull request request. |
| The remote refuses the push | `PushBranchAsync` throws `PushRejectedException`, so the record has `OrchestratorError` and the workspace stays |
| `IRunRecordStore.SaveAsync` throws (for example `IOException` or `UnauthorizedAccessException`) after the run started | It is the only exception that escapes `ExecuteAsync` after the run directory step starts. `Program` prints the message on stderr and exits with 3, although a container may have run and a pull request may exist. `record.json` is missing, so check `<DataRoot>/runs/<runId>/` and the remote |

## Tests

`tests/Cade.Tests/Runs/RunOnceGuardTests.cs` uses `SpyRuntime`, which throws when a container is started, so it needs
no Docker. `tests/Cade.Tests/Runs/RunOnceTests.cs` carries `[Trait("Category", "Docker")]` and runs the image
`cade/fake-claude:test`. It pushes to a bare repository in a temporary directory and opens no real pull request,
because `FakeRepositoryHost` stands in for GitHub. Both classes share `RunOnceFixture`, which is declared in
`RunOnceGuardTests.cs`.

| Test | What it proves |
|---|---|
| `Invalid_secrets_fail_before_any_container_starts` | a secrets file without `CADE_GITHUB_TOKEN` throws, no container starts and `<DataRoot>/runs` stays empty |
| `Invalid_task_title_fails_before_any_container_starts` | a one word title throws with the same result |
| `Invalid_repository_fails_before_any_container_starts` | the repository `test/sample` followed by a newline throws `InvalidInputException` with the same result |
| `Missing_project_harness_fails_before_any_container_starts` | a repository whose project has no `CLAUDE.md` throws with the same result |
| `Fake_success_ends_with_a_pull_request_and_a_record` | the outcome is `PullRequestOpened`, one draft goes out with the agent branch and the base `main`, the remote has `agent/<id>` with one commit over `main` by the given author, `record.json` reads back equal to the document of the record and lies at the returned path, the transcript has 5 lines and the workspace is gone |
| `Agent_without_changes_opens_no_pull_request` | `NoChanges`, no draft, no agent branch on the remote, workspace deleted |
| `Failed_agent_keeps_workspace_and_records_AgentFailed` | `AgentFailed` with exit code 1, no draft, `record.json` present, the workspace kept with `.git` renamed to `.git.untrusted` |
| `Commit_with_a_secret_is_not_pushed` | `OrchestratorError` naming `CLAUDE_CODE_OAUTH_TOKEN` and not its value, no draft, nothing pushed, workspace kept with `.git` renamed to `.git.untrusted` |
