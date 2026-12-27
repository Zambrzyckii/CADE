# Task states

## Purpose

A task has a state, and the state says what CADE does with it next. This page lists the twelve states, the 35
transitions between them, which part of the worker moves a task out of each state, the task kinds and the rules for the
task file sections that name a kind, a parent and dependencies. The task queue stores the state and moves a task along
these transitions, see [Task queue](task-queue.md).

## How it works

`TaskState` in `src/Cade.Domain/Tasks/Lifecycle/TaskState.cs` is an enum, and `TaskTransitions` in the same folder is the only
place that decides which change is allowed. The name is `TaskState` and not `TaskStatus`, because
`System.Threading.Tasks.TaskStatus` is in the implicit usings.

```mermaid
stateDiagram-v2
    [*] --> queued
    queued --> running
    queued --> needs_human
    queued --> closed
    running --> verifying
    running --> awaiting_answer
    running --> needs_human
    running --> queued
    running --> awaiting_decision
    running --> delivered
    verifying --> reviewing
    verifying --> fixing
    verifying --> needs_human
    verifying --> queued
    reviewing --> gated
    reviewing --> fixing
    reviewing --> needs_human
    reviewing --> queued
    fixing --> verifying
    fixing --> needs_human
    fixing --> queued
    gated --> delivering
    gated --> awaiting_decision
    gated --> needs_human
    gated --> queued
    awaiting_decision --> closed
    awaiting_decision --> queued
    awaiting_decision --> needs_human
    awaiting_answer --> queued
    awaiting_answer --> closed
    delivering --> delivered
    delivering --> needs_human
    delivered --> queued
    delivered --> closed
    needs_human --> queued
    needs_human --> closed
    closed --> [*]
```

### Transitions

`TaskTransitions.All` lists the pairs, `IsAllowed` tests one and `Ensure` throws `InvalidOperationException` with the
message `Task state cannot change from <From> to <To>.` and the enum names. A wrong pair is a bug in the caller and not
operator input, so it is not a `CadeException`.

| From | Allowed next states |
|---|---|
| `queued` | `running`, `needs_human`, `closed` |
| `running` | `verifying`, `awaiting_answer`, `needs_human`, `queued`, `awaiting_decision`, `delivered` |
| `verifying` | `reviewing`, `fixing`, `needs_human`, `queued` |
| `reviewing` | `gated`, `fixing`, `needs_human`, `queued` |
| `fixing` | `verifying`, `needs_human`, `queued` |
| `gated` | `delivering`, `awaiting_decision`, `needs_human`, `queued` |
| `awaiting_decision` | `closed`, `queued`, `needs_human` |
| `awaiting_answer` | `queued`, `closed` |
| `delivering` | `delivered`, `needs_human` |
| `delivered` | `queued`, `closed` |
| `needs_human` | `queued`, `closed` |
| `closed` | none |

Every leased state can also return to `queued` or go to `needs_human`. A fix run ends in a commit that must be
verified again, so `fixing` goes to `verifying` and not back to `running`. A delivered task goes back to `queued` when its
pull request needs another round, and to `closed` when it is done.

Every pair of the table has a mover at this commit.

### Leased states

A leased state is one in which a worker holds the task. `TaskStates.Leased` lists them in order,
`Running`, `Verifying`, `Reviewing`, `Fixing` and `Gated`, and `state.IsLeased` tests one. `Delivering` is not leased.

### Who moves a task

Each state is left by the parts that the table names, see [Worker](worker.md).

| State | Moved out by |
|---|---|
| `queued` | a queue slot of the worker, whose claim moves the task to `running`, and the merge observer, which on every pass moves a task to `needs_human` when a task it depends on was closed without a merge, with or without a pull request, see [Task queue](task-queue.md#dependencies-and-merges). That includes a task that `cade retry` queued again or that was enqueued after the close |
| `running`, `verifying`, `reviewing`, `fixing`, `gated` | `TaskPipeline` in the slot that holds the lease. It moves the task along the path to `delivering`, to `needs_human` or back to `queued`. `RunningStage` moves a `running` issue task to `awaiting_answer` when the agent asks a question, and a `running` epic task to `awaiting_decision` when the planner proposes a split. It moves a `running` task to `delivered` when an external review round changed nothing |
| any leased state | the reaper, when the lease has expired. It moves the task to `queued`, or to `needs_human` at the attempt limit |
| `queued` and any leased state | `ITaskQueue.StopAsync`, which moves the task to `needs_human` with the reason `stopped by the owner` when the caller names the attempt of the task, and skips the commands of that attempt that still wait, see [Task queue](task-queue.md#stop). The panel calls it for `POST /api/tasks/{key}/stop`, see [Panel](panel.md#commands-and-the-stop) |
| `delivering` | the outbox dispatcher. The last action done moves the task to `delivered`, and an action other than a `post_command` that fails for good moves it to `needs_human` |
| `needs_human` | the command `cade retry`, which moves the task back to `queued` through `ITaskQueue.RetryAsync` |
| `awaiting_answer`, `needs_human`, `delivered` | the issue poller of an issue task, which moves the task back to `queued` through `IIssueLedger.ApplyCommandAsync` when the owner answers, writes `/retry` or writes `/fix`, see [Intake](intake.md#owner-commands) |
| `delivered` | the merge observer, which moves the task back to `queued` through `IDeliveryLedger.RecordReviewRoundAsync` once per pull request, when a listed external reviewer wrote on it inside the window after the delivery and no fix of the page waits, see [Task pipeline](task-pipeline.md#the-external-review-round) |
| `awaiting_decision` | the issue poller of an epic task with an open split, which moves the task through `IIssueLedger.ApplyCommandAsync` to `closed` when the owner writes `/approve` and back to `queued` when he writes `/reject`, see [Intake](intake.md#owner-commands) |
| `awaiting_decision` | the outbox dispatcher, which moves an epic task to `needs_human` when the comment with its split proposal fails for good, see [Outbox](outbox.md#retries-and-failure) |
| `queued`, `awaiting_answer`, `awaiting_decision`, `delivered`, `needs_human` | the issue poller of an issue task, which moves the task to `closed` through `IIssueLedger.CloseAsync` when its issue is closed or gone, see [Intake](intake.md#closed-issues) |

The issue ledger can move a task out of `awaiting_answer`, `awaiting_decision`, `delivered` and `needs_human` with
`ApplyCommandAsync` and out of
`queued`, `awaiting_answer`, `awaiting_decision`, `delivered` and `needs_human` with `CloseAsync`. The issue poller calls
both. The issue poller and the merge observer also read the state of a task for their label repairs, and they move none
by that. They write label and comment actions of the task through
`IOutboxStore.EnqueueForTaskAsync`, which writes nothing for a task that is no longer in the state they read, see
[Intake](intake.md#label-repair). So the owner moves a task out of `awaiting_answer`, `needs_human` and `delivered` with a
comment that the poller applies, and an epic out of `awaiting_decision` the same way, he stops a `queued` or leased task
through the panel, the operator moves a task out of
`needs_human` with `cade retry`, the poller closes the task of a closed issue, the merge observer starts the one external
review round of a `delivered` task, and the outbox dispatcher parks an epic whose split proposal was lost. Nothing else moves a task out of `awaiting_decision`. A held workflow change leaves it only when its issue is closed. `VerifyingStage` and `ReviewingStage` put a task in `fixing` when a rung fails or the reviewer asks for changes, and `FixingStage` moves it back to `verifying`. The reaper moves a task in `fixing` like any other leased state.

### What part 3 drives

Part 3 of the MVP uses these transitions. The table in `TaskTransitions` allows all of them. The rows marked as moved
today have a mover at this commit. `cade retry` calls `RetryAsync`, the issue poller calls `CloseAsync` and
`ApplyCommandAsync`, and the pipeline calls `TransitionAsync` for the question and the gate, `DeliverAsync` for the delivery
and `ProposeSplitAsync` for the split of an epic. The merge observer calls `RecordReviewRoundAsync` for the external
review round.

| Transition | Moved today |
|---|---|
| `running` to `awaiting_answer` | yes, by `TaskPipeline` for the result of `RunningStage`, which writes the question comment and the label with the move |
| `awaiting_answer` to `queued` | yes, by the issue poller through `ApplyCommandAsync` with an answer |
| `running` to `awaiting_decision` | yes, by `TaskPipeline` through `ITaskQueue.ProposeSplitAsync` for the split of an epic, which `RunningStage` writes with the proposal comment and the label |
| `running` to `delivered` | yes, by `TaskPipeline` for an external review round whose run changed nothing, which `RunningStage` writes with the label and a comment on the pull request |
| `gated` to `awaiting_decision` | yes, by `TaskPipeline` for a held workflow change of an issue task, which `GatedStage` writes with the labels and the patch comment |
| `gated` to `needs_human` | yes, by `TaskPipeline` for a workflow change of a file task and for a policy file that is invalid at the gate |
| `gated` to `delivering` | yes, by `TaskPipeline` through `ITaskQueue.DeliverAsync`, which also writes the delivery actions and the merge decision |
| `needs_human` to `queued` | yes, by `cade retry` and by the issue poller through `ApplyCommandAsync` with a retry |
| `delivered` to `queued` | yes, by the issue poller through `ApplyCommandAsync` with a fix, and by the merge observer through `RecordReviewRoundAsync` for an external review round. The next attempt continues the open pull request, see [Task pipeline](task-pipeline.md#continuing-a-pull-request) |
| `awaiting_decision` to `closed` | yes, by the issue poller through `ApplyCommandAsync` with `/approve` on an epic, which also writes the `create_issue` actions of the split |
| `awaiting_decision` to `queued` | yes, by the issue poller through `ApplyCommandAsync` with `/reject` on an epic |
| `awaiting_decision` to `needs_human` | yes, by the outbox claim through `OutboxFailureSql.FailForGoodAsync` when the comment with the split proposal of an epic fails for good |
| `queued`, `awaiting_answer`, `awaiting_decision`, `delivered` or `needs_human` to `closed` | yes, by `CloseAsync`, called by the issue poller |

### Task kinds

`TaskKind` has five values, `Spec`, `Feature`, `Fix`, `Chore` and `Epic`. The task file names the kind in a `## Kind` or
`### Kind` section. An epic is a task too large for one pull request, meant to be split into issues the owner
approves. An epic task runs the planner in place of the agent and waits in `awaiting_decision` with the split it proposes,
see [Task pipeline](task-pipeline.md#epics-and-the-split). The owner's `/approve` closes the epic task and opens the
child issues, see [Intake](intake.md#issues-cade-creates). The specification gate rung throws
`ArgumentOutOfRangeException` for an epic.

### Task file sections

`TaskSpec.Parse` reads the title and five sections, `Goal`, `Acceptance criteria`, `Kind`, `Parent` and `Depends on`.
A section starts at a line `## <Name>` or `### <Name>`. The name matches in any letter case and spaces at the end of the
line are ignored. It ends at the next line that starts with `## ` or `### `, or at the end of the file. Its lines are
trimmed. A line that starts with `> ` is never a heading, so quoted text cannot open a section. A heading with another
name only ends the section before it.

A section whose non-empty lines are all `_No response_` is empty. A `Parent` or `Depends on` section that is empty means
none. An empty `Goal` or `Acceptance criteria` is a problem.

`TaskSpec.Problems` returns every broken rule in the order of the table below, and `TaskSpec.Parse` throws
`InvalidInputException` with the message `<source> is invalid, <first problem>.` for a file that has any.

| Rule | Text |
|---|---|
| The first line is `# <Title>` | `the first line must be '# <Title>'` |
| The title follows `TaskTitle` | the rule of `TaskTitle`, see [Run records](run-records.md#task-file) |
| `Goal`, `Acceptance criteria` and `Kind` exist | `the task needs a section '<Name>' with the heading '## <Name>' or '### <Name>'` |
| A known section appears once | `the section '<Name>' appears more than once` |
| `Goal` and `Acceptance criteria` are not empty | `the section '<Name>' must not be empty` |
| The first line of `Kind` is exactly `spec`, `feature`, `fix`, `chore` or `epic` | `the kind must be one of spec, feature, fix, chore, epic` |
| The first line of `Parent` is a reference | `the parent must be a task id` |
| Every line of `Depends on` is `- <reference>` | `each dependency must be a line '- <task id>'` |
| No dependency twice, none on the task itself, none on the parent | `dependency '<id>' is listed twice`, `a task cannot depend on itself`, `the parent cannot be a dependency` |

An issue task is a task whose id `IssueTaskIds.TryRead` accepts, `<project>-issue-<number>`. In an issue task a reference
may also be `#<number>`, which becomes the task id `<project>-issue-<number>` of the same project. The number has 1 to 9
digits and no leading zero. `Parent` accepts `#<number>` and `- #<number>`, and the two messages that name references
become `the parent must be '#<number>', '- #<number>' or a task id` and
`each dependency must be a line '- #<number>' or '- <task id>'`. A file task refuses `#<number>`.

`TaskSpec` keeps the result in `Kind`, `Parent` and `DependsOn`, and `Body` stays the whole text.

### Issue task ids

`IssueTaskIds` in `src/Cade.Domain/Tasks/IssueTaskIds.cs` builds and reads the id of an issue task. `For` joins a project
and an issue number with the marker `-issue-` and throws `InvalidInputException` when the project does not follow the rule of `Slug` or
the number is below 1. `TryRead` splits an id at the last marker. It succeeds when the part before it follows the rule of `Slug`
and the part after it is a number of 1 to 9 digits without a leading zero.
`ReservedMessage` gives `Task id '<id>' is reserved for issue tasks.` for an id that `TryRead` accepts and `null` for any other id. `cade enqueue` uses it to refuse such an id in a task file.

### Names in the database

`TaskStateNames` in `src/Cade.Domain/Tasks/Lifecycle/` and `TaskKindNames` in `src/Cade.Domain/Tasks/`, each beside its
enum, turn the enums into the snake_case text of the `status` and `kind` columns and back, for example
`AwaitingDecision` and `awaiting_decision`.
`TaskStates.Name` returns the same text. `Parse` throws `ArgumentOutOfRangeException` for an unknown name and
`TryParse` returns `false`. `PostgresTaskQueue`, `PostgresDeliveryLedger` and `PostgresIssueLedger` read the columns
through `TryParse` and throw
`StoredDataException` that names the table, the row and an unknown value. The enums never cross the database boundary
any other way, see [Database](database.md).

## Tests

| Class | What it covers |
|---|---|
| `TaskStatesTests` | the leased states and their order, and that `Delivering` is not leased |
| `TaskTransitionsTests` | the happy path, the fix loop, the way back to `queued` and `needs_human` from every leased state, a queued task going to `needs_human`, no skip from `running` to `delivering`, no way out of `closed`, the message of `Ensure`, the 35 pairs, and that a delivered task may return to `queued` and may not go to `running` |
| `TaskSpecTests` | the kind, parent and dependency rules above, headings of both forms in any letter case or with spaces at their end, `_No response_`, a section that appears twice, issue references, the list of all problems, quoted headings and an appended section that ends `Depends on` |
| `TaskTitleTests` | the rules of the title, including control and format characters |
| `IssueTaskIdsTests` | building an issue task id, reading it back, the last marker, ids that are not issue ids, the arguments that throw and the refusal message |
| `EnumNamesTests` | the round trip and the spelling of the name tables but `MergeDecisionNames` and `StatisticsPeriodNames`, and that the outbox type names equal the idempotency key names |
