# Task queue

## Purpose

The task queue is the part of CADE that decides which task a worker runs next, who holds it and what happens when the
holder disappears. It is the port `ITaskQueue` in `src/Cade.Application/Ports/Tasks/ITaskQueue.cs` and its Postgres
implementation `PostgresTaskQueue` in `src/Cade.Adapters.Postgres/Queue/`. Two more ports work on the same `tasks` rows.
`IDeliveryLedger` in `src/Cade.Application/Ports/Tasks/IDeliveryLedger.cs` lists the tasks whose pull request is open, records
how a pull request finished, lists the epics whose split was approved, lists the review windows that ended and records
their rounds, parks the dependents of a task closed without a merge and reads the merge state of a task, for the merge
observer and `GatedStage`. It also finds the state of the task of a pull request, for the two handlers that merge and
close one. `PostgresDeliveryLedger` in `src/Cade.Adapters.Postgres/Delivery/` implements it.
`IIssueLedger` in `src/Cade.Application/Ports/Tasks/IIssueLedger.cs` lists the issue tasks, records issues, closes the task of
a closed issue, applies owner commands and records the owner's verdict on filed issues, for the issue poller. `PostgresIssueLedger` in
`src/Cade.Adapters.Postgres/Intake/` implements it. The three classes share the static helper `TaskSql` in
`src/Cade.Adapters.Postgres/Queue/TaskSql.cs`, which holds the readers of stored values and the insert of outbox actions. `PostgresFindingStore` uses it too.
The queue and the ledgers own the rule that a task state change and its outbox actions are written together. This page
describes the operations of the three ports, the lease and its fence, and the repository lock that keeps two workers
from fetching one mirror at once. The loops that call the queue are in
[Worker](worker.md). Each slot claims and runs tasks, a keeper renews the lease, the reaper loop calls `ReapAsync` and the
merge observer records the state of open pull requests. The issue poller enqueues the tasks of the owner's issues, closes the tasks of closed issues and writes the failure report
and the label repair of a task as outbox actions, see [Intake](intake.md).

## How it works

Every operation is a SQL statement or a short transaction in `PostgresTaskQueue`, `PostgresDeliveryLedger` or
`PostgresIssueLedger`, or in a `Sql` type that the class calls, such as `ClaimSql`, `EnqueueSql`, `ReviewRoundSql` and
`OwnerCommandSql`. They use the clock of Postgres (`now()`) for leases, availability and backoff, never the clock of the
application, so every worker agrees on one time. A duration crosses the port as a `TimeSpan` and reaches Postgres as an
`interval`.

| Port | Operation | What it does |
|---|---|---|
| `ITaskQueue` | `EnqueueAsync` | inserts a task with its parent and dependencies |
| `ITaskQueue` | `ClaimAsync` | takes the next claimable task and leases it |
| `ITaskQueue` | `RenewAsync` | extends a lease |
| `ITaskQueue` | `TransitionAsync` | moves a leased task to another state and writes outbox actions |
| `ITaskQueue` | `DeliverAsync` | moves a task from `gated` to `delivering`, writes the delivery actions and the merge decision in one transaction |
| `ITaskQueue` | `RequeueAsync` | returns a leased task to the queue, or to `needs_human` at the attempt limit. With `spendsAttempt` false it spends no attempt |
| `ITaskQueue` | `ReapAsync` | takes back every task whose lease expired |
| `ITaskQueue` | `RetryAsync` | moves a `needs_human` task back to `queued` |
| `ITaskQueue` | `StopAsync` | takes the lease from one attempt and moves the task to `needs_human` |
| `IDeliveryLedger` | `OpenDeliveriesAsync` | lists the tasks whose pull request is open |
| `IDeliveryLedger` | `RecordPullRequestStateAsync` | records that a pull request was merged or closed and writes the actions that go with it |
| `IDeliveryLedger` | `EpicsAsync` | lists the closed epics with an approved split and no `close_issue` action, with their children that are not epics and the titles of the children that are not confirmed as opened |
| `IDeliveryLedger` | `ParkBlockedTasksAsync` | moves every queued task with a dependency closed without a merge to `needs_human` |
| `IDeliveryLedger` | `MergeStateOfAsync` | reads `merge_state` of a task |
| `IDeliveryLedger` | `FindTaskStateAsync` | reads the state of the newest task of a pull request |
| `IDeliveryLedger` | `RecentMergeDecisionsAsync` | counts the last decided merge decisions of a repository and those that are `merged_as_is`, see [Trust ladder](trust-ladder.md#self-start-gate) |
| `IIssueLedger` | `IssueTasksAsync` | lists the issue tasks of a repository, closed ones included |
| `IIssueLedger` | `RecordIssueAsync` | returns the `issues` row of a repository and an issue number, and inserts it when missing |
| `IIssueLedger` | `CloseAsync` | closes the task of a closed issue when its state allows it |
| `IIssueLedger` | `FiledIssuesAsync` | lists the issues filed for a finding whose `file_finding` decision is open |
| `IIssueLedger` | `AcceptFindingAsync`, `RejectFindingAsync` | set the open `file_finding` decision of a finding, once |
| `IIssueLedger` | `ApplyCommandAsync` | applies one owner command and queues the task again, in one transaction |

### Enqueue

`EnqueueAsync` takes a `NewTask` with the source, the external id, the parsed `TaskSpec`, the repository, the base
branch and the priority. A task from an issue is built by `NewTask.ForIssue` and also carries `IssueNumber` and `Labels`, see [Issue tasks](#issue-tasks).
One check runs before any SQL, see below. Then it runs in one transaction.

1. It inserts the row with `on conflict (source, external_id) do nothing returning id`. The `slug` column gets the task
   id of the spec, and the `spec` column gets the whole task text.
2. When the insert returned no id, the task already exists. The queue reads the existing row and returns its `TaskKey` and
   state with `Created` false. It writes nothing and checks nothing else.
3. Otherwise it resolves the parent and the dependencies by slug, checks the rules below, sets `parent_id` and inserts
   one `task_dependencies` row per dependency.

A rule that fails throws `InvalidInputException`, and the transaction rolls back, so no row stays behind.

| Rule | Message |
|---|---|
| a file task has an id that `IssueTaskIds.TryRead` accepts, so it has the form `<project>-issue-<number>` | `Task id '<id>' is reserved for issue tasks.` |
| another task already holds the slug of the new task | `Task <id> already exists for another issue or file.` |
| a dependency does not exist | `Task <id> depends on unknown task <dependency>.` |
| the parent does not exist | `Task <id> has unknown parent <parent>.` |
| a `feature` depends on no `spec` task | `Task <id> is a feature and must depend on a spec task.` |

The reserved id is checked before the insert, and it takes its text from `IssueTaskIds.ReservedMessage`. The slug rule
catches the unique violation of the constraint `tasks_slug_key` and turns it into the message above. A violation of any
other constraint is not translated.

The rule about the feature is the owner's decision that a feature reaches `main` only after its merged specification. The
claim waits for the merge, so this check closes the rule at the door. Every way to enqueue goes through this method.

### Issue tasks

A task whose source is `github_issue` comes from an issue of the owner. The constructor of `NewTask` throws
`ArgumentException`, because the caller has a bug, when the id of such a task is not one that `IssueTaskIds.TryRead`
accepts, or when its external id is not the lowercase repository, `#` and the number of that id. `IssueNumber` is read
from that id.
`NewTask.ForIssue` builds the task from the repository and the issue number with priority 0. The source, the external id,
the spec and the repository have a private `init`, so a copy made with `with` cannot break the checks of the constructor.

Repository names are case-insensitive on GitHub, so the queue stores the repository of an issue in lowercase. The
external id is `<owner>/<name>#<number>` in lowercase, which `NewTask.ForIssue` builds, and the queue looks for
an existing task by that id. Any other external id of an issue task makes the constructor of `NewTask` throw
`ArgumentException`. `issues.repo` is lowercase as well. `tasks.repo` keeps the case of the `RepositoryId`, because the git
remote is built from it. A task enqueued twice with a different case of the repository is one task.

When the task is created, the same transaction writes the row of `issues` for the lowercase repository and the issue
number. A row that `RecordIssueAsync` made earlier gets the `task_id`, and a missing row is inserted. A row that already
belongs to another task makes the call throw `InvalidInputException` with `Issue <repository>#<number> already belongs to
another task.`, and the transaction rolls back, so no task is left without its row. The labels of the
issue are stored in `tasks.labels`. A task that already exists changes nothing, as for a file task.

`RecordIssueAsync` is for an issue that has no task yet, because an outbox action can belong to an `issues` row alone.
It inserts the row for the lowercase repository and the number when it is missing, and it returns the `IssueKey` of the row in
both cases. The issue poller calls it for every owner issue that has no task, before it decides what to do with the issue.

`IssueTasksAsync` returns one `IssueTask` per `issues` row of the repository that has a task, ordered by issue number.
It includes closed tasks. The repository is compared in lowercase. Each entry holds the `TaskKey`, the slug, the `IssueKey` of the
`issues` row, the issue number, the state, the attempt, `state_since`, the state reason and the pull request as a
`PullRequestLink` of its number and merge state, or null when the task has neither. A row with only one of
`pull_request_number` and `merge_state` throws `StoredDataException`. `FailureReported` is true when an outbox row
exists with the key of a comment with the purpose `FailureComment.PurposeFor(StateSince)` for the task and its current attempt, which `OutboxKeys.For` builds. The purpose
is `failure-report-` and the Unix seconds of `state_since`, so a report of an earlier waiting period at the same attempt
does not count. `ProposedSplit` is the highest issue number among the `issues` rows whose `replaces_task_id` is the task,
or null, and `ProposalPending` is true while the task has a pending `create_issue` action. Both come from the query that
reads the state. The issue poller writes the report with the same purpose, see [Intake](intake.md#failure-reports). The
method reads those keys with one query for the whole list. The issue poller reads it at the start of the pass for each
repository.

`MergeStateOfAsync` returns `merge_state` of a task, or null when the task has no pull request.

`FindTaskStateAsync` returns the state of the newest task of a repository that has the pull request number, or null when
no task has it. The repository is compared in lower case. The handlers of `merge_pull_request` and `close_pull_request`
call it, see [Outbox](outbox.md#handlers).

#### IIssueLedger

The outbox records a created issue in the transaction that ends its action.
An issue that CADE filed for the task is therefore never missing from both `ProposedSplit` and `ProposalPending`.
`AcceptFindingAsync` and `RejectFindingAsync` return `AlreadyDecided` and change nothing when the finding has no open decision.

### Claim

`ClaimAsync` is one statement. It selects the best claimable task and marks it `running` in the same step.

```sql
update tasks
set status = @running, attempt = attempt + 1, lease_owner = @owner,
    lease_expires_at = now() + @duration, status_reason = null, state_since = now(), updated_at = now()
where id = (
    select t.id from tasks t
    where t.status = @queued and t.available_at <= now()
      and not exists (
          select 1 from task_dependencies d join tasks p on p.id = d.depends_on_id
          where d.task_id = t.id and p.merge_state is distinct from @merged)
    order by t.priority desc, t.id
    for update of t skip locked
    limit 1)
returning id, slug, repo, base_branch, spec, attempt, labels, pull_request_number, pushed_sha, merge_state,
    continuation_source,
    (select i.number from issues i where i.task_id = tasks.id) as issue,
    (select r.request from review_rounds r
     where r.task_id = tasks.id and r.pull_request_number = tasks.pull_request_number and r.started) as review_request,
    (select c.argument from owner_commands c
     where c.task_id = tasks.id and (c.command = @fix or (c.command = @retry and c.argument <> ''))
     order by c.applied_at desc, c.comment_id desc limit 1) as owner_request,
    (retried_at is not null and merge_changed_at is not null and retried_at > merge_changed_at) as retried_after_finish,
    (select count(*)::int from decisions d
     where d.task_id = tasks.id and d.action = @approveSplit and d.decision = @rejected
       and (tasks.retried_at is null or d.decided_at > tasks.retried_at)) as split_rejections
```

The order is the highest `priority` first, then the lowest `id`, which is the oldest task. A task is claimable when its
state is `queued`, its `available_at` has passed and every task it depends on has `merge_state` `merged`. A dependency
with no pull request yet has a null `merge_state`, and `is distinct from` counts null as not merged, so the task keeps
waiting. A dependency that is delivered but whose pull request is still open blocks its dependents in the same way.
`@merged` is the database name of `PullRequestState.Merged`, which `PullRequestStateNames` gives. `@running` and `@queued`
come from `TaskStateNames` and `@fix` and `@retry` from `OwnerCommandKindNames` in the same way. `@approveSplit` and
`@rejected` are `DecisionNames.ApproveSplitAction` and `DecisionNames.Rejected`.

`for update of t skip locked` is what lets several workers claim at once. Each worker locks the row it picked, and a
second worker skips a row that is locked and takes the next one. Without `skip locked` every concurrent claim would
wait on the lock of the same best row. After the first commit, each waiting claim would recheck the row, find it no
longer queued and lock the next candidate, so the claims would run one at a time.

`returning` hands back the row, and the queue reads the spec through `TaskSpec.Parse`. A row that someone edited by hand
still has to meet the rules of the task file. When it does not, or when another column of the row does not parse,
`ClaimAsync` throws `StoredDataException` with the table `tasks`, the slug and the reason, and the task stays `running`
with its lease until `ReapAsync` takes it back after the lease expired.

The result is a `Claim` that holds the `QueuedTask` and the `Lease`. The lease is the `TaskKey`, the new attempt number
and the owner.

The `QueuedTask` of an issue task carries `Issue`, the issue number, and `Labels`. A file task has no issue and no labels.

`QueuedTask.SplitRejections` is `split_rejections`, the count of the task's `approve_split` decisions that were decided
`rejected` after its `retried_at`, or all of them when the task was never retried. `RunningStage` stops an epic at
`SplitDecision.MaxRejections` rejections, so a `/retry` gives the planner a fresh pair, see
[Task pipeline](task-pipeline.md#epics-and-the-split). `ApplyCommandAsync` writes `rejected` for `/reject`, see
[Owner commands](#owner-commands).

`QueuedTask.Source` is the `ContinuationSource` that says who asked for the continuation. It is `ExternalReview` when
`continuation_source` is `external_review` and the review round of the current pull request started. Otherwise it is
`Owner`, also when the stored source belongs to an earlier pull request of the task. A value that
`ContinuationSourceNames` does not know throws `StoredDataException`.

`QueuedTask.Start` is the `AttemptStart` of the attempt, and it is `Fresh` unless the queue sets another. When the task has `pull_request_number`,
`pushed_sha` and `merge_state`, whatever the merge state is, `ClaimAsync` parses them and passes these facts to `AttemptStart.For`.
A task with neither `pull_request_number` nor `merge_state` starts `Fresh`, also when it has `pushed_sha`, which a push
whose pull request never opened leaves. A row with only one of the two, or with both and no `pushed_sha`, is a partial
pull request row, and `ClaimAsync` throws `StoredDataException` for it as for any other column that does not parse.

| Fact | Value |
|---|---|
| `link` | the `PullRequestLink` of `pull_request_number` and `merge_state` |
| `lastPushed` | `pushed_sha`, the last commit CADE pushed |
| `request` | for `ExternalReview` the `request` of the started review round of the current pull request, see [Review rounds](#review-rounds). For `Owner` the text of the latest applied `fix` command, or of a later applied `retry` command whose text is not empty, else null. An `answer` never counts |
| `source` | `QueuedTask.Source` |
| `retriedAfterFinish` | true when `retried_at` is later than `merge_changed_at`, so an explicit retry came after the pull request was merged or closed. `cade retry` sets `retried_at` to the database time and `/retry` to the time of its comment, an answer or a fix does not |

`AttemptStart.For` decides once. An open pull request is `ContinuePullRequest` with `Number`, `LastPushed`, `Request` and
`Source`. The request stays null when it is null. `FixBriefs.ForOwnerRequest` renders a null request of the owner as it
renders an empty one, and `RunningStage` throws `InvalidOperationException` for a null request of an external review.
A merged pull request, and a closed one without a later retry, is `Refused` with its reason, and a closed one after a retry is `Fresh`. Commands are
ordered by `applied_at` and then by the comment id, so the order is the same when two rows share a time. `RunningStage` returns the reason of a `Refused` start, see [Task pipeline](task-pipeline.md#continuing-a-pull-request).

### Lease and fencing

A lease says that one worker holds the task until `lease_expires_at`. `RenewAsync` moves that time forward by the given
duration, so a holder that renews in time keeps the task for as long as it needs. A lease that nobody renews runs out,
and `ReapAsync` then takes the task back.

`attempt` grows on every claim and never shrinks. It is the fencing token. Every write by a worker carries the fence.

```sql
update tasks set ... , updated_at = now()
where id = @taskId and attempt = @attempt and lease_owner = @owner and status = @from
```

`RenewAsync` matches any leased state in place of one, because a task may change from one leased state to another between
two renewals. When the statement changes no row, the queue throws `LeaseLostException` with the lease. It is a
`StateChangedException`, and the pipeline and the lease keeper catch it by name, because a lost lease is an expected race.

```mermaid
sequenceDiagram
    participant A as Worker A
    participant Q as Queue (Postgres)
    participant B as Worker B
    A->>Q: ClaimAsync (attempt 1, holder A)
    Note over A: pauses past its lease
    Note over Q: lease expired, ReapAsync queued the task again
    B->>Q: ClaimAsync (attempt 2, holder B)
    A->>Q: TransitionAsync with attempt 1 and holder A
    Q-->>A: no row matches, LeaseLostException, no outbox row written
    B->>Q: TransitionAsync with attempt 2 and holder B
    Q-->>B: row updated, actions written
```

Worker A resumes after its lease ended and another worker took the task. Its attempt and holder no longer match, so its
write changes nothing, and it writes no outbox action either.

### Transitions and the outbox

`TransitionAsync` first calls `TaskTransitions.Ensure`, so a pair outside the table throws `InvalidOperationException`
before the database is touched, see [Task states](task-states.md). Then it opens one transaction on one connection.

1. It runs the fenced update. The new state is stored together with `status_reason`, and a null reason clears the old
   one. When the new state is not leased, `lease_owner` and `lease_expires_at` are cleared. A move between leased states
   keeps the lease.
2. When no row matched, it throws `LeaseLostException`, and no action has been written.
3. For each `NewOutboxAction` it serialises the payload through `OutboxPayloadCodec` and inserts one `outbox_actions`
   row. The `seq` is the highest `seq` of the task plus one, so the actions of a task keep the order in which they were
   given. The key is `OutboxKeys.For` of the `TaskKey`, the attempt, the type and the purpose. The insert ends with
   `on conflict (idempotency_key) do nothing`, so the same action is never written twice.
4. It commits.

The actions share the transaction of the state change on purpose. A crash before the commit leaves the old state and no
action, and a crash after it leaves the new state and every action. The queue cannot end with a state change whose push
was lost, or a push that belongs to a state the task never reached. A payload that cannot be serialised throws after the
update ran, and the rollback undoes the update, so the task keeps its old state. No database transaction crosses a
port. The adapter owns the transaction, and the port only states the guarantee, see [Outbox](outbox.md).

### Requeue and the attempt limit

`RequeueAsync` returns a leased task to the queue. It is fenced like every worker write, and it checks both `from` to `queued` and `from` to `needs_human` against the transition table.
It is one `update` with the parameter `@grant`, which is 0 when `spendsAttempt` is true and 1 when it is false. The
statement sets `max_attempt` to `max_attempt + @grant` and compares `attempt` with `max_attempt + @grant`.

| Situation | New state | `status_reason` | `available_at` |
|---|---|---|---|
| `attempt` is below `max_attempt + @grant` | `queued` | the given reason | `now()` plus the delay |
| `attempt` has reached `max_attempt + @grant` | `needs_human` | the reason plus `, no attempts left` | unchanged |

Both cases clear the lease. The method returns the new state. `max_attempt` is 3 for a new task, so a task that is
requeued with a spent attempt after every claim goes to `needs_human` at its third attempt.

A graceful stop of the worker hands the task back with `spendsAttempt` false and no delay. The claim already raised
`attempt`, so the raise of `max_attempt` gives the attempt
back and the stop spends none. A claimed task has an `attempt` of at most `max_attempt`, so the stop never sends it to
`needs_human`, even on its last attempt. The method throws `LeaseLostException` when the lease is no longer held. A lease that expires after a crash or `kill -9`
still goes through `ReapAsync` and counts as an attempt, because the queue cannot tell it from any other expiry.

### Reaper

`ReapAsync` looks at every task in a leased state whose `lease_expires_at` is in the past. It applies the same limit as
`RequeueAsync` with a spent attempt, without the fence, because the owner is gone. Below the limit the task becomes `queued` with the reason
`lease expired` and `available_at` set to now. At the limit it becomes `needs_human` with
`lease expired, no attempts left`. `attempt` is unchanged and the lease is cleared. The method returns one `ReapedTask`
per task, with the `TaskKey` and the new state.

The statement is one `update`, so two callers at once do not take the same task twice. The second waits for the row
lock, then finds the lease cleared and skips the row. The reaper writes no outbox action.

### Retry

`RetryAsync` takes a task id and acts only on a task in `needs_human`. It sets the state to `queued`, clears
`status_reason`, sets `available_at` to now, sets `retried_at` to now (the database time) and sets `max_attempt` to `attempt` plus 3. `attempt` stays where it is, so
idempotency keys of the new attempts never collide with the old ones, and the task still gets three fresh attempts.
`continuation_source` stays too, because `cade retry` carries no text of the owner. A task whose external review round
failed therefore repeats that round, with the same brief and a new proposal. A `/retry` without text does the same, and a
`/retry` with text makes the continuation the owner's, see [Task pipeline](task-pipeline.md#the-external-review-round). The
`TransitionResult` is `Applied` from `needs_human` to `queued` for a requeued task. Otherwise the method reads the state
with the private `StateOfAsync` of `PostgresTaskQueue` and returns `NotApplicable` with it, or `Missing` when no task has the
id. A task in any other state is left unchanged. The command `cade retry` calls it and turns the result into its three
answers, see [Setup](../operations/setup.md#retry-a-task).

### Stop

`StopAsync` takes the `TaskKey` of a task and an attempt. It acts when the task is at that attempt and in one of
`OwnerStop.States` in `src/Cade.Application/Queue/Leases/OwnerStop.cs`, which are `queued` and the five leased states.
`StopSql` holds its two statements, which run in one transaction. The first locks the row of the task before it decides,
and the second runs only for an applied stop.

| Situation | Result | What is written |
|---|---|---|
| no task has the key | `Missing` | nothing |
| the named attempt is the attempt of the task and the state is `queued` or leased | `Applied` from that state to `needs_human` | see below |
| another attempt, or any other state | `NotApplicable` with the current state | nothing |

An applied stop sets `status` to `needs_human`, `status_reason` to `stopped by the owner` (`OwnerStop.Reason`) and
`state_since` to `now()`, and it clears `lease_owner` and `lease_expires_at`. `attempt`, `max_attempt` and `retried_at`
stay. The holder of the lease loses it, so its next `RenewAsync` and every other write under that lease throw
`LeaseLostException`. A second stop of the same attempt is `NotApplicable`.

An applied stop writes no new outbox action. It marks every `pending` `post_command` action of the task and the attempt as
`skipped`, so that a waiting `/retry` of the page cannot start the stopped task again. Actions of another type or of another
attempt stay as they are. The second statement takes its rows with `for update skip locked`, because the dispatcher holds
the lock of a row while it talks to GitHub, and a stop neither waits for GitHub nor forms a deadlock with it. So a command
that is being posted in that very moment is not skipped. It still goes out, with this try or a later one, and the poller
applies it when its comment is newer than the stop.

A review run that finishes after the stop and before a renewal finds the lease lost still stores its verdict with
`IRunEvidenceStore.SaveVerdictAsync` and its findings with `IFindingStore.RecordAsync`, because neither write names the
lease. The night triage takes the findings of a repository that no triage has judged, whatever the state of their task,
so a later triage can file these too.

Only a claim raises `attempt`. A task that was retried and not claimed since is `queued` with the old number, so a stop
that names that number takes it out of the queue again. The panel calls `StopAsync` for `POST /api/tasks/{key}/stop`, see
[Panel](panel.md#commands-and-the-stop). No command of the worker calls it.

### Dependencies and merges

A task waits until every task it depends on is merged. The merge observer reads the pull requests from GitHub and
records what it finds through six operations of `IDeliveryLedger`, see [Worker](worker.md#merge-observer). Four of them are
described here and the two of the external review in [Review rounds](#review-rounds).

`OpenDeliveriesAsync` returns one `OpenDelivery` for each task whose `merge_state` is `open`, oldest first. The outbox
sets that state when it opens the pull request, see [Outbox](outbox.md). An `OpenDelivery` holds the `TaskKey`, the task
id, the repository, the pull request number and `pushed_sha`, which is the last commit CADE pushed. It also holds `State`,
`Attempt` and `StateSince` of the task, which the merge observer uses to repair the label of the pull request, see
[Worker](worker.md#merge-observer). No check constraint ties `pushed_sha` to `merge_state`, so an open row can lack it.
An open row whose `pushed_sha` is null or does not parse makes `OpenDeliveriesAsync` throw `StoredDataException`
naming `pushed_sha`.

`RecordPullRequestStateAsync` takes the `TaskKey`, a `PullRequestSnapshot`, which holds the state, the head commit that
GitHub reports and the time of the change, and a list of `NewOutboxAction`. It runs in one transaction.

1. A state of `Open` returns at once and writes nothing.
2. It updates the task only where `merge_state` is still `open`. The update sets `merge_state` to `merged` or `closed`,
   `merged_sha` to the head commit when the pull request was merged, and `merge_changed_at` to the time GitHub reports,
   or to `now()` when GitHub reports none. A task that is no longer open matches no row, and the method stops
   there. The first recorded state therefore stands, and recording a state twice, or a second observer recording the
   same one, changes nothing the second time.
3. Every decision of the task with the action `merge` and a null `decision` gets its `decision` and `decided_at` set to `now()`.

   | Pull request | Decision |
   |---|---|
   | merged, the head equals `reviewed_sha` of the decision, and the task has no applied `/fix` | `merged_as_is` |
   | merged, and the head differs from `reviewed_sha`, `reviewed_sha` is null or the task has an applied `/fix` | `merged_after_changes` |
   | closed without a merge | `closed` |

4. It writes the actions with the task's current attempt, with the same insert as `TransitionAsync`. The merge observer
   passes one `remove_labels` of `agent:awaiting-owner` on the pull request with the purpose `finished`, so a finished
   pull request loses the label, and its key is `task/<task key>/attempt/<n>/remove_labels/finished`. Because step 2 matches no
   row for a state that was recorded before, a second recording writes no action either, and an `Open` state writes none.

A merge is `merged_as_is` only when the owner took the reviewed code and asked for no change. The trust ladder counts these
words, see [Trust ladder](trust-ladder.md#shadow-decisions). Two things count as a change by the owner.

- **A commit on the branch.** It moves the head away from `reviewed_sha`, the commit that the review of the proposal saw.
  `DeliverAsync` writes `reviewed_sha` with the proposal, see [Delivering](#delivering).
- **An applied `/fix`.** It is a row of the task in `owner_commands` with the command `fix`. It counts even when its run
  made no new commit and the head still equals `reviewed_sha`.

The rule reads every applied `/fix` of the task when it writes the decision. A `/fix` on an earlier pull request of the same
task therefore counts too, and an external review round after a `/fix` does not clear it. A `/fix` that the owner wrote
after the merge counts when the poller applied it before the merge was recorded. A `/fix` that was refused has no row and
does not count.

The other owner commands are not read. An answer or a `/retry` changes the decision only through the commits that follow it.
A continuation the owner asked for, by a `/fix` or by a `/retry` with text, makes no proposal. A commit it pushes moves
`pushed_sha` but not `reviewed_sha`, so a merge at its head is merged after changes. An external review round proposes again,
so its delivery moves both. Its commit counts neither way, and a merge at its head is merged as is when the task has no
applied `/fix`.

A null `reviewed_sha` counts as merged after changes, see [Database](database.md#decisions). The decision is updated in one
statement. CADE acts with the owner's token and GitHub refuses an approval from the author of the pull request, so review
states carry no signal. The state of the task itself stays `delivered`. Only `merge_state` changes.

A merge needs no further write for its dependents. `ClaimAsync` reads `merge_state` of the dependencies, so the next
claim after the merge can take a dependent. A close is different, because a dependent can never become claimable, and
the owner must hear of it. `RecordPullRequestStateAsync` moves no dependent, so a dependent that is `queued` at the close,
a dependent that `cade retry` queues again later, and a task that is enqueued after the close and names the closed
task would all wait in `queued` with no reason, because `ClaimAsync` skips them.

`ParkBlockedTasksAsync` is the one path that moves them. The merge observer calls it once on every pass, after it has
recorded the finished pull requests of that pass, and also when no delivery is open. In one
statement it moves every `queued` task that has a dependency closed without a merge to `needs_human`, with the
reason `dependency <task id> was closed without merge` naming one such dependency. `TaskTransitions.Ensure` checks the move
first. The method returns one `BlockedTask` for each moved task, with the task and the dependency. A moved task is no
longer `queued`, so a second call leaves it alone. A dependent that is `queued` at the close is in `needs_human` at the
end of the same pass, and a retried dependent is back in `needs_human` at the next pass, within `MergePollSeconds`. When
the worker stops or the parking call fails after a close was recorded, the dependent stays `queued`, `ClaimAsync` skips
it, and the next pass parks it.

A dependency counts as closed without a merge in two cases.

| Dependency | `status` | `merge_state` |
|---|---|---|
| its pull request was closed | any | `closed` |
| it was closed without a pull request, for example because the owner closed its issue | `closed` | null |

An epic whose split was approved is in `closed` with a null `merge_state`, so a task that depends on an epic is parked
when the split is approved. A task that needs the work of an epic depends on its children instead.

A `closed` task whose `merge_state` is still `open` does not count. A merge closes the issue through the `Closes #<n>` of
the pull request first, and the observer records the merge later. In between the issue poller may already have moved the
task to `closed`. Parking on that state would stop the dependents of a merged task with a false reason. The dependents
wait until a later pass records how the pull request ended. When the owner closes an issue and leaves its pull request
open, the dependents therefore stay `queued` until that pull request is merged or closed.

`EpicsAsync` returns one `EpicStatus` for each task of kind `epic` in `closed` that has an `approve_split` decision with
`approved` and no `close_issue` action yet, by task id. It holds the `TaskKey`, the attempt, the repository, the issue
number, `ExpectedChildren`, `UnopenedChildren` and one `ChildStatus` per child, by task id. `ExpectedChildren` is the
number of children in the `payload` of the decision, not the number of ingested children. `UnopenedChildren` holds the
titles of the children in that payload whose `create_issue` action of the epic's attempt is `failed` or `skipped`, by
position. The ledger finds them by the key `SplitIssues.KeyOf` and reads no payload of an action, because an action can
have failed for a payload that does not read. The children are the issue tasks whose `parent_id` is
the epic, with their task id, issue number, state and merge state. A child of kind `epic` is left out, because its own
`/approve` closes its task with a null `merge_state` while its children still run. A split never holds an epic child, so
the count of the split children stays right. A `payload` that cannot be read throws
`StoredDataException`, which names the plan run. What the merge observer does with the list is in
[Task pipeline](task-pipeline.md#the-end-of-an-epic).

Only the direct dependents move. A task that depends on a moved task stays `queued`, because the moved task is in
`needs_human` and not closed, and `ClaimAsync` skips it because its dependency is not merged. A dependent that is not `queued`
is left alone. A pull request that is reopened after its close was recorded is not observed again, because
`OpenDeliveriesAsync` reads only tasks whose `merge_state` is `open` and a recorded state is never overwritten.

### Delivering

`DeliverAsync` is the write of the pipeline for the move from `gated` to `delivering`. `TaskPipeline` calls it with the
lease, the `MergeProposal` of the attempt, which is null when the stage made none, and the delivery actions of
`DeliveryActions.For`. One transaction does three things in this order.

1. It runs the update of `TransitionAsync` for `gated` to `delivering`, fenced by the attempt, the lease holder and the
   state. No row changed means `LeaseLostException`, and nothing else is written.
2. When the proposal is set, it inserts one `decisions` row with the action `merge`, the category of the proposal, the
   recommendation as `merge_as_is` or `needs_owner` (`MergeRecommendationNames`), the review run as `proposal_run_id`,
   `proposed_at` taken from `result->>'recordedAt'` of that run and `reviewed_sha` taken from its `result->>'commit'`,
   the commit the review saw, both read in SQL. A review run without `recordedAt` throws
   `InvalidOperationException` with `Review run <id> has no recorded verdict.` and the whole transaction rolls back. A task
   keeps one open `merge` row, meaning one whose `decision` is null, and the unique partial index `decisions_open` on
   `(task_id, action) where decision is null` allows no second one. The proposal is written by one
   `insert ... on conflict (task_id, action) where decision is null do update`, which reads the review run in a `with`
   clause and takes that index as its conflict target, so an existing open row turns the insert into an update of that row.
   The update sets the new category, proposal, review run, `proposed_at` and `reviewed_sha`, whatever the `merge_state` of
   the task is. A retry after a failed delivery replaces the stale proposal this way, and an external review round replaces
   the proposal of the open pull request. An attempt that continues the pull request on the owner's request passes no
   proposal, so the open row stays.
3. It writes the actions with the same insert as `TransitionAsync`.

A lost lease therefore leaves no orphan decision, see [Trust ladder](trust-ladder.md#shadow-decisions). The pipeline passes
`CancellationToken.None`, like every write after the agent's work is done.

### Split proposals

`ProposeSplitAsync` is the write of the pipeline for the move from `running` to `awaiting_decision` of an epic task.
`TaskPipeline` calls it with the lease, the `SplitDecision` of `StageResult.Propose`, its redacted reason and its
actions. One transaction does three things in this order.

1. It runs the update of `TransitionAsync` for `running` to `awaiting_decision` with the reason, fenced by the attempt,
   the lease holder and the state, and clears the lease. No row changed means `LeaseLostException`, and nothing else
   is written.
2. It inserts one `decisions` row with the action `approve_split`, the category `split` (`SplitDecision.Category`), the
   proposal `split`, the plan run as `proposal_run_id`, `proposed_at` taken from `result->>'recordedAt'` of that run in
   SQL, and the split as `payload`. `RunEvidenceCodec.Serialize` writes the payload with the document of `result.split`
   of the run, see [Database](database.md#decisions). A plan run without `result.split` and `recordedAt`, such
   as one that recorded only refused problems, throws `InvalidOperationException` with
   `Plan run <id> has no recorded split.` and the whole transaction rolls back. The insert takes the index
   `decisions_open` as its conflict target, so an open `approve_split` row of the task is replaced by the new split.
3. It writes the actions with the same insert as `TransitionAsync`.

The task then waits in `awaiting_decision` for the owner's `/approve` or `/reject` on the epic, which the issue poller
applies through `ApplyCommandAsync`, see [Owner commands](#owner-commands). When the comment with the proposal fails for
good, the outbox claim moves the task to `needs_human` and leaves the `decisions` row open, see
[Outbox](outbox.md#retries-and-failure). The proposal of the attempt after a `/retry` replaces that row in step 2.

### Owner commands

`ApplyCommandAsync` applies one comment of the owner, already read as an `OwnerCommand` with the `TaskKey`, the attempt the
owner saw, the GitHub comment id as a `CommentId`, the kind (`Answer`, `Retry`, `Fix`, `Approve` or `Reject`), the text
and the time of the comment. The caller also gives the text to append to the spec and the outbox actions of the reply,
and for an approve the `create_issue` actions of the split. Everything runs in one `NpgsqlTransaction`. The issue poller calls it for each comment of the owner that acts, see
[Intake](intake.md#owner-commands).

```mermaid
flowchart TD
    A[insert into owner_commands] --> B{row inserted}
    B -- no --> C[AlreadyThere]
    B -- yes --> D[lock the task row]
    D --> E{attempt and state fit}
    E -- no --> F[roll back, NotApplicable]
    E -- yes --> S{approve or reject}
    S -- approve --> T[decide the split approved and close the task]
    S -- reject --> U[decide the split rejected]
    S -- other --> G[append to the spec and queue the task]
    U --> G
    T --> H[write the outbox actions]
    G --> H
    H --> I[commit, Applied]
```

1. It inserts the command into `owner_commands` with `on conflict (comment_id) do nothing`. When no row was inserted, the
   comment was applied before. The call returns `AlreadyThere` with the state of the task and changes nothing else.
2. It reads `status`, `attempt`, `merge_state` and whether the task has an open `approve_split` decision with
   `for no key update`, so two commands for one task run one after the other. The weaker lock is enough, and it does not conflict with the key share lock that the insert of
   step 1 took through the foreign key, so two concurrent commands cannot deadlock.
3. The command applies when its attempt is the attempt of the task and the state fits. An answer needs `awaiting_answer`,
   a retry needs `needs_human`, a fix needs `delivered` with `merge_state` `open`, and an approve or a reject needs
   `awaiting_decision` with an open `approve_split` decision. Otherwise the transaction rolls back, so the comment is not
   recorded and the owner may write it again. The call returns `NotApplicable` with the state.
4. It calls `TaskTransitions.Ensure` for the state and the next state, `closed` for an approve and `queued` for every
   other command. An approve or a reject then sets `decision` of the open `approve_split` row to `approved` or
   `rejected` and `decided_at` to `now()`.
5. An approve sets `status` to `closed`, `status_reason` to `split approved` and `state_since` to `now()`, and appends
   nothing. Every other command runs one update that appends the text to `spec`, sets `status` to `queued`, sets
   `state_since` to `now()`, clears `status_reason`, sets `available_at` to `now()`, sets `retried_at`
   to the time of the comment for a retry only and sets `max_attempt` to `attempt` plus 3.
   That is the rule of `RetryAsync`, and both use the constant `RetryGrant`, so every such command grants three fresh
   attempts. `attempt` stays where it is. A fix, a retry with text and a
   reject also set `continuation_source` to `owner`. An answer and a retry without text keep it, because they carry on with
   what the task was doing, so an external review round stays one. A reject queues the task also after the second rejection, and the
   claim of the next attempt counts the rejections and stops the epic, see [Claim](#claim).
6. It writes the actions with the same insert as `TransitionAsync`. The key is `OutboxKeys.For` of the task, the attempt
   of the command, the type and the purpose, and the `seq` is the next one of the task. The attempt of the command is
   the attempt of the task by step 3, so the keys that the `create_issue` payloads name as their dependencies are the
   keys written here.
7. It commits and returns `Applied` from the state it read to `closed` for an approve and to `queued` for every other
   command.

`OpenSplitAsync` reads the split of the task's open `approve_split` decision, or null when the task has none. It reads
`payload` with `RunEvidenceCodec.ReadSplit`, so a payload that is not a valid split throws `StoredDataException` that
names the plan run of `proposal_run_id`. The issue poller calls it before it applies `/approve` or `/reject`, to build
the `create_issue` actions and to reply when no split waits.

Every action needs a purpose, because a key without one could equal the key of an action of the pipeline in the same
attempt, and `on conflict do nothing` would drop the reply. So the method takes `PurposedOutboxAction`, whose purpose
cannot be missing. A `TaskKey` that does not exist is a bug of the caller and surfaces as the foreign key error of `owner_commands`.

The table `owner_commands` is the only record that a comment was used. It also tells the claim which request the next
attempt continues, see [Claim](#claim), and the merge decision whether the owner asked for a change, see
[Dependencies and merges](#dependencies-and-merges).

### Review rounds

The window for external review opens when a task enters `delivered` and ends `Cade:Delivery:ExternalReviewWindowMinutes`
later, so its end is `state_since` plus that time. `ReviewRounds` reads a window once after it ended, see
[Task pipeline](task-pipeline.md#the-external-review-round). Two operations of `IDeliveryLedger` serve it.

`ClosedReviewWindowsAsync` takes the time `closedBefore`, which is now minus the length of the window. It returns one
`ReviewWindow` for each task in `delivered` whose `merge_state` is `open`, whose `state_since` is before `closedBefore`,
that has no `review_rounds` row for its `pull_request_number` and no `post_command` action of its attempt with the status
`pending`, by task id. `Attempt` of the window is the attempt of the task, and `ListensToOwner` is true when an `issues`
row names the task.

`RecordReviewRoundAsync` takes the `ReviewRound`, the appendix for the spec and the actions. It runs in one transaction.

1. It locks the row of the task with `for update`. `EnqueueForTaskAsync` takes the same lock, so a command of the page is
   either stored before the next step looks, or is checked against the task as this transaction leaves it.
2. It looks for a `post_command` row of the task and its attempt whose payload has the kind `fix`, whose `status` is
   `pending` or `done` and whose `created_at` is not before `state_since`. When there is one, it writes nothing, not even a
   `review_rounds` row, and the result is `FixWaits`.
3. It inserts the `review_rounds` row with `on conflict (task_id, pull_request_number) do nothing`. When the pull request
   already has a row, it returns `Recorded` and changes nothing.
4. A round without a text ends here. The row is kept with `started` false, and the result is `Recorded`.
5. One update moves the task from `delivered` to `queued` when its `merge_state` is `open` and its `pull_request_number` is
   the one of the round. It appends the appendix to `spec`, sets `state_since` and `available_at` to `now()`, clears
   `status_reason`, sets `continuation_source` to `external_review` and sets `max_attempt` to `attempt` plus 3 with the
   constant `RetryGrant`. An owner command that locked the row before step 1 has moved the task by now, so it wins.
6. When the update matched no row, the task has moved on. The row gets `started` false, no action is written, and the
   result is `TaskMovedOn`.
7. Otherwise it writes the actions with the attempt of the task, with the same insert as `TransitionAsync`, and the result
   is `Started`.

`owner_commands` holds no row for a round, because it holds the owner's words alone.

### Closing

`CloseAsync` closes the task of an issue that the owner closed. In one transaction it reads `status` with
`for no key update`, and when the state is one that `TaskTransitions` lets move to `closed`, one update sets `status` to
`closed`, `status_reason` to `issue closed` and `state_since` to `now()`.
Those are `queued`, `awaiting_answer`, `awaiting_decision`, `delivered` and `needs_human`. The method returns `Applied` from
the state it read to `closed`. A closed task returns `AlreadyThere`. A task in a leased state or in `delivering` has no way to
`closed` in the table, so the method returns `NotApplicable` with the state
and changes nothing. A `TaskKey` with no row returns `Missing`. The issue poller calls it for a task whose issue is closed
or gone, counts the task only when the result is `Applied`, and tries again on a later pass otherwise.

### Mirror lock

Two workers that clone the same repository would fetch into the same mirror at once. `IRepositoryLock` in
`src/Cade.Application/Ports/Repositories/IRepositoryLock.cs` prevents that. `AcquireAsync` waits until the repository is free and
returns a handle. The lock is held until the handle is disposed.

`PostgresRepositoryLock` takes a connection of its own from the data source and runs

```sql
select pg_advisory_lock(hashtextextended('mirror:' || @repo, 0))
```

An advisory lock belongs to the connection, and the number comes from a hash of the repository name, so each repository
has its own lock and different repositories never wait for each other. Disposing the handle runs `pg_advisory_unlock`
and returns the connection. A holder that crashes loses its connection, and Postgres then releases the lock, so no lock
outlives its process. The cancellation token cancels the waiting statement, so a waiter can give up.

`MirrorLockedWorkspaceStore` in `src/Cade.Application/Workspaces/` is a decorator of `IWorkspaceStore`. Its
`CreateAsync` holds the lock of `request.Repository` around the inner `CreateAsync`, which contains the mirror fetch,
and releases it when the inner call returns or throws. `CheckOutAsync`, `Archive`, `DeleteWorkspace`, `DeleteGitDirectory` and `Sweep` pass straight through, because a checkout never touches the mirror.

`AddMirrorLock` in `ApplicationServiceCollectionExtensions` registers the decorator. It uses
`DecorationExtensions.Decorate`, which replaces the last registration of a service with a singleton that builds the
inner service the way the replaced registration said, from its implementation type, its factory or its instance, and
passes it to the decorator function. It throws `InvalidOperationException` with
`<service> must be registered before it is decorated.` when no registration exists. `AddMirrorLock` therefore has to run
after the registration of `IWorkspaceStore`, and `IRepositoryLock` must be registered when the store is first resolved.
`AddPostgres` registers `ITaskQueue`, `IDeliveryLedger`, `IIssueLedger` and `IRepositoryLock` as singletons.

## Failure modes

| Situation | What happens |
|---|---|
| A worker writes after its lease was taken over | `LeaseLostException`, nothing is written |
| A worker writes from a state the task has left | The state in the fence does not match, so `LeaseLostException` |
| A transition outside the table | `InvalidOperationException` from `TaskTransitions.Ensure`, nothing is written |
| An outbox payload is not one of the fifteen payload records | `InvalidOperationException` from `OutboxPayloadCodec`, and the state change rolls back with it |
| A dependency or the parent does not exist | `InvalidInputException`, nothing is inserted |
| A pull request state is recorded for a task that is no longer `open` | Nothing is written, so the first recorded state stands |
| The review run of a proposal has no `recordedAt` | `DeliverAsync` throws `InvalidOperationException`, the task stays `gated` and nothing is written |
| The task has an open merge decision and the attempt makes a proposal | `DeliverAsync` rewrites that row with the new proposal and writes no second one |
| The task has an open merge decision and the attempt makes no proposal | `DeliverAsync` delivers and leaves the row as it is |
| The task moved on between the read of its review window and the record of the round | `RecordReviewRoundAsync` returns `TaskMovedOn`, the row stays with `started` false, no action is written, and the pull request gets no other round |
| A pull request already has a `review_rounds` row | `RecordReviewRoundAsync` returns `Recorded` and changes nothing |
| A fix of the page is `pending` or `done` for the attempt when its round is recorded | `RecordReviewRoundAsync` returns `FixWaits` and writes nothing, so a later pass reads the window again |
| The plan run of a split has no recorded split | `ProposeSplitAsync` throws `InvalidOperationException`, the task stays `running` and nothing is written |
| The id of a new task is already used by a task with another source or external id | `InvalidInputException` with `Task <id> already exists for another issue or file.`, and nothing is inserted |
| A file task has the id of an issue task | `InvalidInputException`, and nothing is inserted |
| An issue task has an id of another form or an external id that is not the lowercase repository and the number of its id | The constructor of `NewTask` throws `ArgumentException`, before the queue is called |
| The issue of a new issue task already belongs to another task | `InvalidInputException`, and nothing is inserted |
| An owner command is for another attempt or another state | `ApplyCommandAsync` returns `NotApplicable`, and nothing is written |
| An approve or a reject finds no open `approve_split` decision | `ApplyCommandAsync` returns `NotApplicable`, and nothing is written |
| The payload of an open split does not read as a split | `OpenSplitAsync` throws `StoredDataException` that names the plan run, and the poller logs it as a failure of the issue |
| The same comment is applied twice | The second call returns `AlreadyThere`, and nothing is written |
| A task is closed while a worker holds it | `CloseAsync` returns `NotApplicable` with the state and the task keeps its state |
| The spec of a queued row no longer parses | `ClaimAsync` throws `StoredDataException` with the table `tasks` and the slug after the row was marked `running`, and the row stays `running` until `ReapAsync` takes it back after the lease expired |
| The database is not reachable | `PostgresConnections.OpenAsync` turns the `NpgsqlException` of Npgsql into a `TransientException`, and the operation does nothing |

## Tests

| Class | What it covers |
|---|---|
| `PostgresTaskQueueTests` | enqueue twice, the stored kind, priority, parent and dependencies, the refused feature and unknown dependency, claim order and the lease it sets, the spec read back, a dependency that is not yet merged, the three partial pull request rows that the claim refuses as stored data, a pushed commit without a pull request that starts fresh, 20 concurrent claims, renew, the fence on renew and transition, the lease kept or cleared, the order and keys of the actions, one row for a repeated action, the rollback of a failed transition, requeue below and at the limit, the requeue without a spent attempt that keeps the attempt budget after a delay, raises `max_attempt` and queues even on the last attempt and that throws for a lost lease, the reaper, retry, the `TransitionResult` of each case of retry, and the database accepting every state name, which retry reads back |
| `PostgresTaskQueueStopTests` | a stop takes the lease and names the reason, takes a task in the queue, changes nothing for another attempt or for a state outside `OwnerStop.States`, and is `Missing` for a key that no task has. An applied stop skips the `pending` `post_command` of its attempt only, one of another attempt changes no action, and a stop returns while another transaction holds the row of a command |
| `PostgresIssueLedgerTests` | the `TransitionResult` of each case of close and an owner command |
| `DeliveryDecisionTests` | the decision written with the delivery and not at all for a lease of another holder, the proposal time that is the verdict time and not the delivery time, one decision row after a second delivery of an open pull request, the rewrite of the open proposal with no pull request, with an open one and with a closed one, no decision without a proposal, the rollback for a review run without a verdict, and the reviewed commit written with the proposal and compared with the merged head, so that an owner push followed by a continuation without a `fix` command is merged after changes, a `/fix` without a new commit is merged after changes too, and a plain merge is merged as is |
| `MergeStateTests` | a merge at the reviewed commit after a `fix` command is merged after changes, also when the command was written after the merge and applied before the merge was recorded, a merge with only `answer` and `retry` commands stays merged as is, a `fix` command of another task changes nothing, a close after a `fix` command stays closed, the `remove_labels` action of a finished pull request with its key and none for an open one or a second state, a merge at the pushed commit and after the owner's commits, a closed pull request, a merged dependency that makes its dependent claimable, a closed one after which `ParkBlockedTasksAsync` sends its queued dependents, a retried dependent and a task enqueued after the close to `needs_human`, tasks without a closed dependency that it leaves alone, an open state that changes nothing, a second state that leaves the first, the list of open deliveries, the state, the attempt and `state_since` that each delivery carries, the state of the newest of two tasks of one pull request number asked in lower case and null for a number without a task, and the `StoredDataException` of an open delivery without `pushed_sha` |
| `IssueTaskQueueTests` | an issue task with its issue row and labels, the lowercase repository, a second enqueue, an issue row recorded earlier, the reserved id of a file task, a slug held by another task, the claim of the issue and the labels, the continuation of an open pull request, the refusal of a merged and a closed one, the fresh start after a retry and the latest command, the request of a fix and of a retry with and without text, closing from each state and the refusal in the others, an answer, a retry and a fix that queue the task with three more attempts, the same comment applied once, commands for another state or attempt, the actions written with the transition and not written when the command is refused, the list of issue tasks with the failure report of the current attempt and waiting period, and the pull request link of number and merge state |
| `PostgresRepositoryLockTests` | a second holder waits and a cancelled wait throws, the lock is free again after dispose, and two repositories do not block each other |
| `MirrorLockedWorkspaceStoreTests` | `CreateAsync` runs inside the lock, the lock is released when it throws, and `CheckOutAsync`, `Archive`, `DeleteWorkspace`, `DeleteGitDirectory` and `Sweep` skip the lock |
| `DecorationExtensionsTests` | a decorator over a type registration and over a factory registration, and the error for a missing registration |
| `EnumNamesTests` | the round trip and the spelling of `TaskSourceNames`, `PullRequestStateNames`, `OwnerCommandKindNames` and `MergeRecommendationNames` next to the other name tables but `MergeDecisionNames` and `StatisticsPeriodNames` |
| `AttemptStartTests` | the continuation of an open pull request, the refusal of a merged one and of a closed one without a retry with their reasons, and the fresh start of a closed one after a retry and of a task without a pull request |
| `NewTaskTests` | the refused issue task whose id is not an issue task id or names another number, or whose external id names another number or repository, and the lowercase external id and the issue number of a mixed-case repository |

The first six classes carry `[Trait("Category", "Postgres")]` and need `cade-postgres`, see [Testing](testing.md).
