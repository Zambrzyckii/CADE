# Task pipeline

## Purpose

The task pipeline walks one claimed attempt of a task through its leased states. `TaskPipeline` in
`src/Cade.Application/Tasks/TaskPipeline.cs` runs one `ITaskStep` for each state, moves the task with fenced writes to
the queue and, in the transition to `delivering`, writes the push and the pull request as outbox actions. The pipeline
does not push and does not open a pull request. The implement run ends with the outcome `Committed` after the secret
scan, and `OutboxDispatcher` delivers the commit later, see [Outbox](outbox.md). The queue slots of the worker call the
pipeline for each claim, see [Worker](worker.md). The states and their transitions are in
[Task states](task-states.md), and the run that the first step starts is in [Overview](overview.md).

## How it works

```mermaid
flowchart TD
    C[Claim from the queue] --> P[TaskPipeline.RunAsync]
    P --> R[running, ImplementStep]
    R -->|Committed| V[verifying, PassThroughStep]
    V --> W[reviewing, PassThroughStep]
    W --> G[gated, PassThroughStep]
    G -->|DeliveryActions.For| D[delivering, push and pull request actions written]
    R -. NoChanges, AgentFailed, TimedOut, SecretDetected, error after the agent .-> H[needs_human]
    R -. error before the agent, Cancelled .-> Q[queued, or needs_human at the attempt limit]
    P -. LeaseLostException .-> N[returns null, nothing more is written]
```

`RunAsync(claim, ct)` creates an `Attempt` and starts in `running`. It repeats these actions while the state is leased,
which `TaskState.IsLeased` tests.

1. It takes the step whose `Handles` is the state. A leased state with no step throws `InvalidOperationException`.
2. It runs the step and gets a `TaskStepResult` with the next state, a reason and a retry delay.
3. When the next state is `queued`, it calls `ITaskQueue.RequeueAsync` and returns the state the queue reports.
4. Otherwise it calls `ITaskQueue.TransitionAsync` from the state to the next state. The transition to `delivering`
   carries the actions of `DeliveryActions.For`, every other transition carries none.

It returns the state it left the task in, or `null` when the lease was lost. Claiming the task and keeping its lease
alive belong to the caller, not to the pipeline. `QueueWorker` claims, starts a `LeaseKeeper` and passes the token of
the keeper, see [Worker](worker.md#slots-and-leases).

### Steps

`ITaskStep` has the state it `Handles` and `RunAsync(attempt, ct)`. `AddCadeApplication` registers four.

| State | Step | What it does | Next state |
|---|---|---|---|
| `running` | `ImplementStep` | runs `RunService` with a `RunKind.Implement` request for the task and keeps the `RunReport` on the attempt | by `ImplementOutcomes.For`, see below |
| `verifying` | `PassThroughStep` | adds the note `Verification`, `not run in this version` | `reviewing` |
| `reviewing` | `PassThroughStep` | adds the note `Review`, `not run in this version` | `gated` |
| `gated` | `PassThroughStep` | adds the note `Policy gate`, `not run in this version` | `delivering` |

`Attempt` in `src/Cade.Application/Tasks/Attempt.cs` wraps the `Claim`. It exposes the `QueuedTask` and the `Lease`, and
it holds the `RunReport` of the implement step and the list of `StepNote` values. `AgentStarted` is true when the record
of that report has an agent result. `TaskStepResult.To(next, reason)` moves on, and `TaskStepResult.Retry(reason, delay)`
asks for the task to be queued again. `TaskStepResult.Cancelled` is the retry with the reason `attempt cancelled` and no
delay.

The notes reach the pull request body. `PullRequestBody.Build` writes one row `| <Step> | <Result> |` for each note
after the row of the cost, so a reader of the pull request sees which checks did not run. The same method writes the
row `| Runtime | <runtime> |` after the row of the image.

`ImplementStep` lets an exception from the preparation of the run, such as a missing harness file for the repository,
reach the pipeline. The run does not exist then and no agent started, so the pipeline requeues the task with the
redacted reason `orchestrator error before the agent: <message>` and a delay of 60 seconds, like any other step error.

### Run step lists

`RunPipeline` runs the steps of one run. It takes every `RunStepList` and runs the one whose `Kind` is the `RunKind` of
the run. `AddCadeApplication` registers three lists, for `RunKind.Implement`, `RunKind.Fix` and `RunKind.Review`.

| Order | Step | Ends the run with |
|---|---|---|
| 1 | `CreateWorkspaceStep` | nothing |
| 2 | `RunAgentStep` | `TimedOut`, or `AgentFailed` when the agent did not finish cleanly |
| 3 | `CommitChangesStep` | `NoChanges` when the tree equals the base |
| 4 | `ScanCommitStep` | `SecretDetected` |
| 5 | `FinishCommittedStep` | `Committed` |

The fix list has the same five steps as the implement list. `CreateWorkspaceStep` starts the workspace at the head commit
of the attempt when the request holds a `FixInput`, see [Agent run](agent-run.md#fix-runs). The review list has one step,
`RunReviewerStep`, which ends the run with `TimedOut`, `AgentFailed` or `Reviewed`, see [Agent run](agent-run.md#review-runs).

A run kind with no list throws `InvalidOperationException` with `No step list is registered for run kind <kind>.`
`RunService` turns that into `OrchestratorError`. Each list is built once, so a new run kind adds a list and an
`ITaskStep` without a change to `RunPipeline`. The last step of a list must finish the run, as before.

### Outcomes

`ImplementOutcomes.For(report)` maps the `RunReport` of the implement step onto a `TaskStepResult`. The first row that
matches wins. The errors of the run were redacted by `RunFinalizer` before they reached the report.

| Report | Next state | Reason |
|---|---|---|
| any outcome, with `RecordLocation` `null` | `needs_human` | the last error of the run, which is `could not save the run record: <message>` |
| `Committed` | `verifying` | none |
| `NoChanges` | `needs_human` | `agent made no changes` |
| `AgentFailed` | `needs_human` | `agent failed (<subtype>)`, or `agent failed (exit <code>)` when the agent sent no result line |
| `TimedOut` | `needs_human` | `agent timed out` |
| `SecretDetected` | `needs_human` | the first error of the run, `secret found in commit: <label>` |
| `OrchestratorError`, the agent never ran | `queued` after 60 seconds | `orchestrator error before the agent: <first error>` |
| `OrchestratorError`, the agent ran | `needs_human` | `orchestrator error: <first error>` |
| `Cancelled` | `queued` at once | `attempt cancelled` |

Only a cancel or an error before the agent started returns the task to the queue by itself, because a run after the
agent started has cost money and may have changed files. The queue sends a requeued task to `needs_human` with the suffix `, no attempts left`
when it has used its attempts, see [Task queue](task-queue.md#requeue-and-the-attempt-limit).

An attempt counts as started when the record has an agent result. `RunAgentStep` records the agent only after the
sandbox returned, so an exception while the sandbox runs leaves no agent result. Such a run is retried as an error
before the agent, although the container may have run.

### Delivery actions

`DeliveryActions.For(attempt)` returns the two actions of the transition to `delivering`, in this order.

| `seq` | Type | Payload |
|---|---|---|
| 1 | `push_branch` | the repository, the workspace location, the agent branch, the base commit and the commit of the run |
| 2 | `open_pull_request` | a `PullRequestDraft` with the agent branch as head, the base branch of the task, the title of the task and the body from `PullRequestBody.Build` with the notes of the attempt |

It throws `InvalidOperationException` when the report, its workspace, its commit or its agent result is missing. The
queue gives the actions their `seq` and their idempotency keys, see [Outbox](outbox.md#idempotency-keys).

### Cleanup

The finalizer of the run and the pipeline share the cleanup. The git directory of a committed run must outlive the run,
because the push action reads it.

| The attempt ends | Workspace folder | Orchestrator git directory |
|---|---|---|
| in `delivering` | deleted by the finalizer | kept, the dispatcher releases it once the task is delivered |
| with `NoChanges` | deleted by the finalizer | released by the finalizer |
| any other run outcome | archived by the finalizer | released by the finalizer |
| after `Committed`, but not in `delivering` (lease lost, step error) | deleted by the finalizer | released by the pipeline |

`RunFinalizer` calls `IWorkspaceStore.Release` unless the outcome `KeepsGitDirectory`, which only `Committed` does. The
pipeline releases the git directory in a `finally` block when the attempt has a committed workspace and the state is not
`delivering`. A failed release is logged and changes nothing else.

### Cancellation and lost leases

The caller of `RunAsync` owns the token of the attempt and cancels it to stop the attempt, for example when the worker
shuts down or when the keeper finds the lease lost.

- A cancel during the run makes `RunService` finish it as `Cancelled`, and the attempt is requeued with the reason
  `attempt cancelled`. The workspace is archived, so the work is not lost.
- A cancel outside the run, for example between two steps, ends in the same requeue through the
  `OperationCanceledException` handler of the pipeline.
- Every write to the queue uses `CancellationToken.None`. The attempt is still handed back after a cancel, and an
  outcome the run already settled is written even when the stop arrives after the run finished, so such a run is never
  requeued by a stop. Only the step itself observes the token.
- A `LeaseLostException` from any write ends the attempt. The pipeline returns `null` and writes nothing more, so a
  worker that paused past its lease changes neither the task nor the outbox. The task belongs to the worker that holds
  the newer lease.

## Failure modes

| Situation | Result |
|---|---|
| A step throws and the agent has not started | the task is requeued after 60 seconds with `orchestrator error before the agent: <message>`, or goes to `needs_human` at the attempt limit |
| An exception is thrown while the sandbox runs | `RunAgentStep` records the agent only after the sandbox returned, so the run has no agent result. The task is requeued after 60 seconds as an error before the agent, although the container may have run and cost money |
| A step throws after the agent started | the task goes to `needs_human` with `orchestrator error: <message>` through a fenced transition |
| The message of an exception holds a secret value | `TaskPipeline` replaces every secret of `ISecretStore.Load` with `***` before it writes the reason or logs it |
| The secrets cannot be loaded to redact a message | the reason holds only the type name of the exception, so no unredacted text reaches the database |
| `RunFinalizer` cannot save the run record | the report has no record location and the task goes to `needs_human` with `could not save the run record: <message>`. The git directory is released, and no action is written |
| The preparation of the run throws, for example `InvalidInputException` for a missing harness file | the task is requeued after 60 seconds with the redacted message, and no sandbox starts and no run directory exists |
| The task has a leased state with no step, such as `fixing` | `InvalidOperationException`, handled like any other step error |
| The lease is lost during a step or a write | `RunAsync` returns `null` and writes nothing |

## Tests

`PipelineFixture` in `tests/Cade.Tests/Support` builds the pipeline on a `RunScenario` and a fresh test database, see
[Testing](testing.md). Each test enqueues its own task and claims it as `w1`.

| Test | What it proves |
|---|---|
| `Report_maps_to_the_next_state` | the nine rows of the outcome table, each with its next state, reason and delay |
| `Failed_agent_without_a_result_names_its_exit_code` | `agent failed (exit <code>)` when the agent sent no result line |
| `Fake_success_reaches_delivering_with_push_and_pull_request_actions` | the task is `delivering` with no lease, `seq` 1 pushes the commit that is at the agent branch of the git directory, `seq` 2 opens a pull request whose body holds the task, the run id, the runtime and the three notes, the run row is `committed`, the workspace folder is gone and the git directory stays |
| `Agent_without_changes_ends_in_needs_human` | `agent made no changes`, no action, and no folder, git directory or archive |
| `Failed_agent_ends_in_needs_human_with_an_archived_workspace` | the reason starts with `agent failed`, the workspace is archived, the git directory is gone and the run row is `agent_failed` |
| `Hanging_agent_times_out_into_needs_human` | `agent timed out` and an archived workspace |
| `Commit_with_a_secret_ends_in_needs_human_without_actions` | the reason names `CLAUDE_CODE_OAUTH_TOKEN`, the token is in no column of the task or the run, and no action is written |
| `Lost_lease_ends_the_attempt_without_writing_the_task` | after another worker took the lease, `RunAsync` returns `null`, the row keeps the other owner and its state, and no action exists |
| `Cancelled_attempt_returns_the_task_to_queued` | a cancel during the agent requeues the task at once on attempt 1 and archives the workspace |
| `Error_before_the_agent_requeues_with_a_delay` | a failed workspace creation requeues the task with `available_at` more than 55 seconds ahead and a run row `orchestrator_error` |
| `Error_before_the_agent_at_the_limit_goes_to_needs_human` | with `max_attempt` 1 the reason ends with `, no attempts left` |
| `Missing_project_harness_requeues_before_any_sandbox` | an unknown project requeues the task, no sandbox starts and no run directory exists |
| `Preparation_error_is_redacted_before_it_is_stored` | a preparation error whose message holds the GitHub token requeues the task with `***` in the reason |
| `Stop_after_the_run_settled_still_writes_the_outcome` | a stop that arrives after the run finished with a failed agent still ends the task in `needs_human` with the agent failure, not in `queued` |
| `Record_save_failure_after_the_agent_ends_in_needs_human` | a failing record store gives `could not save the run record: disk full`, the pipeline releases the git directory and no action exists |
| `Step_error_after_the_agent_goes_to_needs_human_without_the_token_and_releases_the_git_directory` | the GitHub token in the message of a failing step is `***` in the reason, and the git directory is released |
| `Step_error_before_the_agent_requeues` | a failing first step requeues the task with the message |
| `Fake_agent_in_docker_reaches_delivering` | the same success path against the container, with two actions and the container removed. It needs the fake Claude image and the proxy container |
| `Steps_of_the_run_kind_run_in_order` and `Missing_step_list_throws` | `RunPipeline` runs the list of the run kind and throws `No step list is registered for run kind Fix.` when there is none |
| `Fix_and_review_lists_are_registered` | `AddCadeApplication` registers the fix list with the same five steps as the implement list and the review list with `RunReviewerStep` only |
| `Body_names_the_runtime` and `Body_lists_step_notes_after_the_record` | the runtime row and the note rows of the pull request body |
