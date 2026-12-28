# Outbox

## Purpose

Everything that leaves CADE and cannot be taken back, such as a push or a pull request, is an outbox action. A stage of
a task does not call GitHub. It describes the action, and the task queue writes the action in the same transaction as the
state change. `OutboxDispatcher` later runs the action. A crash between the call and its record runs the action again,
and each handler is written so that a second run changes nothing. This page describes the types the actions are made of,
the dispatcher, the handlers and the retries. At this commit the task queue stores the actions in the transaction of a
state change, see [Task queue](task-queue.md#transitions-and-the-outbox), and the dispatcher and the handlers of the
fourteen action types exist. `TaskPipeline` writes the push, the pull request and the three gate actions in the transition
of a task to `delivering`, see [Task pipeline](task-pipeline.md#delivery-actions). The issue ledger writes the `create_issue` actions of a split
that the owner approved, see [Intake](intake.md#issues-cade-creates), and `TaskPipeline` writes the one of a proposed epic in
the transition of an oversized issue task to `needs_human`, see [Intake](intake.md#the-proposed-epic). The finding store writes
the one of a filed finding with the verdict of the triage, see [Intake](intake.md#the-filed-finding). `EpicLifecycle` writes the
`close_issue` action of a finished epic and the comments on an epic that did not go as approved, see
[Task pipeline](task-pipeline.md#the-end-of-an-epic). The delivery ledger writes the label and the comment of an external
review round with the move of the task, see [Task queue](task-queue.md#review-rounds). `OutboxDispatcherService` calls the dispatcher in a loop, see
[Worker](worker.md#outbox-dispatcher).
The panel writes the `post_command` action of a command of the owner, see [Panel](panel.md#commands-and-the-stop).
An action can also belong to an item of a watched repository, see [Actions of an item](#actions-of-an-item). The panel
writes such an action for the owner, see [Panel](panel.md#actions-of-an-item).

## How it works

### Action types

`OutboxActionType` in `src/Cade.Application/Outbox/OutboxActionType.cs` has fourteen values.

| Type | Key name | What it does |
|---|---|---|
| `PushBranch` | `push_branch` | pushes the agent branch at one commit |
| `OpenPullRequest` | `open_pull_request` | opens the pull request of a task |
| `AddLabels` | `add_labels` | adds labels to an issue or a pull request |
| `RemoveLabels` | `remove_labels` | removes labels from an issue or a pull request |
| `PostComment` | `post_comment` | posts a comment on an issue or a pull request |
| `CreateIssue` | `create_issue` | opens an issue that CADE wrote, with one label |
| `CloseIssue` | `close_issue` | posts a comment on an issue and closes it |
| `PostCommand` | `post_command` | posts a command of the owner as a comment on an issue or a pull request |
| `CloseIssueSilently` | `close_issue_silently` | closes an issue and posts nothing |
| `MergePullRequest` | `merge_pull_request` | merges a pull request with a merge commit at one commit |
| `ClosePullRequest` | `close_pull_request` | closes a pull request without a merge |
| `PostOwnerComment` | `post_owner_comment` | posts a comment of the owner that is no command on an issue or a pull request |
| `ChangeLabels` | `change_labels` | adds and removes labels of the owner on an issue or a pull request |
| `StartIssue` | `start_issue` | adds the label `agent` to an issue of the owner |

`OutboxActionTypes.KeyName` gives the key name, which is the spelling in an idempotency key. It returns the name of
`OutboxActionTypeNames` in `src/Cade.Application/Outbox/`, the table that also spells the type in the database.

### Payloads

Each type has a payload record in a sub-folder of `src/Cade.Application/Outbox/`, which is `Comments/`, `Commands/`,
`Issues/`, `Labels/` or `PullRequests/`, and `open_pull_request` has two. A stage creates a
`NewOutboxAction` with the type, the payload and an
optional `OutboxPurpose`. The payload is an `object` there, and the type says how to read it.

| Record | Fields |
|---|---|
| `PushBranchPayload` | `Repository`, `Workspace` (a `WorkspaceLocation`), `Branch`, `BaseCommit`, `Commit`, `Mode` (a `PushMode`) |
| `OpenPullRequestPayload` | `Draft`, a `PullRequestDraft` with repository, head, base, title and body |
| `UpdatePullRequestPayload` | `Draft` and `Number`, the number of the pull request that a continuation works on |
| `AddLabelsPayload` | `Repository`, `Target`, `Labels` |
| `RemoveLabelsPayload` | `Repository`, `Target`, `Labels` |
| `PostCommentPayload` | `Repository`, `Target`, `Body` without the marker |
| `CreateIssuePayload` | `Repository`, `Body` (an `IssueBody` with the title and the fields of the issue form), `Parent`, `DependsOnKeys`, `Label` (an `IssueLabelKind`), `ApprovedByCommentId`, `ReplacesTask`, `Finding` (the `FindingKey` of a filed finding, or null) |
| `CloseIssuePayload` | `Repository`, `Number` (an `IssueNumber`), `Comment` without the marker |
| `PostCommandPayload` | `Repository`, `Number` (the `IssueNumber` of the issue or the pull request), `Kind` (an `OwnerCommandKind`), `Text` without the marker |
| `CloseIssueSilentlyPayload` | `Item`, a `RepositoryItemId` with the repository and the number |
| `MergePullRequestPayload` | `Item`, `Head` (a `CommitId`, the commit that the merge is for) and `BaseBranch` |
| `ClosePullRequestPayload` | `Item` |
| `PostOwnerCommentPayload` | `Item` and `Text` without the marker |
| `ChangeLabelsPayload` | `Item`, `Add` and `Remove`, two lists of `OwnerLabel` |
| `StartIssuePayload` | `Item` |

`IssueTarget` names where a label or a comment goes. `IssueTarget.Issue(number)` names an issue and
`IssueTarget.PullRequestFor(head)` names the open pull request of an agent branch, which the handler finds by its head.

`PostCommandHandler` posts `Text` alone and does not read `Kind`. The codec stores `Kind` as its word of
`OwnerCommandKindNames`, and a stored word that is no kind throws `StoredDataException` with
`its payload kind '<word>' is unknown`.

`PushMode` is `Force` or `FastForward`. `FastForward` is the mode of a push that must not replace commits on the remote branch.
The stored payload keeps the key `fastForwardOnly`, which is true exactly for `FastForward`.
`OutboxPayloadCodec` reads a push payload that has no `fastForwardOnly` field as `Force`, so a row written before
`0003_intake.sql` keeps its meaning. `DeliveryActions.For` gives `FastForward` to the push of a continuation and `Force` to every other push.

`UpdatePullRequestPayload` is the payload of an `open_pull_request` action that must not create a pull request,
and `DeliveryActions.For` writes it exactly when it gives the push `FastForward`. Both pull request payloads are stored with the
keys `updateOnly` and `number`. `OpenPullRequestPayload` writes false and null, and `UpdatePullRequestPayload` writes true and its
number. `OutboxPayloadCodec` reads a pull request payload that has no `updateOnly` field, or has it false, as `OpenPullRequestPayload`,
so a stored row keeps its meaning. It reads `updateOnly` true with a number as `UpdatePullRequestPayload`, and `updateOnly` true
without a number throws `StoredDataException`.

`DependsOnKeys` are the idempotency keys of the `create_issue` actions whose issues the new issue depends on. The handler
reads their numbers when it runs, because they do not exist when the action is written. `IssueLabelKind` is `Start` for
`agent` or `Proposed` for `agent:proposed`, and `IssueLabelKinds.LabelName` gives the label. The constructor of
`CreateIssuePayload` throws `InvalidInputException`
`An issue with the label agent needs the id of the owner's approving comment.` for `Start` without
`ApprovedByCommentId`. It throws `A filed finding carries the label agent:proposed.` for a payload with `Finding` and any
other label than `Proposed`, with or without an approving comment. `Label`, `ApprovedByCommentId` and `Finding` are
get-only, so no `with` expression can get around either rule.
The codec stores the label by its name and builds the payload through the constructor on every read, so a row edited by
hand to carry `agent` without the comment id, or `agent` and a finding, is failed at the claim like any unreadable
payload. A stored label that is neither name throws `StoredDataException`. The key of the finding is stored as `finding`,
and a row without that member reads as one without a finding.

The push payload holds the workspace location and the two commits, not a path to a working tree. The commit is fixed
when the action is written, so a repeated push sends the same commit, and nothing in the payload changes if the files
on disk do.

`OutboxPayloadCodec` in `src/Cade.Adapters.Postgres/Outbox/Payloads/` turns a payload into the JSON of the `payload` column and
back. It writes each payload through a record of strings and numbers in camelCase, so the JSON holds the text of the
value objects. That record stands beside the codec, and the one of an action of an item in its folder `Items/`. The
options of the codec copy the shared `Json.Database`, see [Database](database.md#names-and-payloads), so a NUL
character in a string, such as a comment body, is written as U+FFFD instead of the escape `\u0000` that `jsonb` refuses.
It reads the JSON back through `Parse` of each value object, so a payload edited by hand in the database
cannot bypass their rules. `Deserialize` takes the idempotency key of the row and throws `StoredDataException` with the
table `outbox_actions`, that key and the reason for a branch that does not start with `agent/`, a `null` document, a
document with a missing field or any other value it cannot read. `Serialize` throws `InvalidOperationException` that
names the type for any object that is not one of the fifteen payload records.

### Labels CADE writes

`AgentLabels` in `src/Cade.Application/Intake/Labels/AgentLabels.cs` names six labels. `AgentLabels.Writable` lists five of
them, `agent:needs-spec`, `agent:routine`, `agent:needs-decision`, `agent:awaiting-owner` and `agent:proposed`. The
sixth, `agent`, is the label that starts work, and CADE never removes it. `CreateIssueHandler` opens an issue with it only
from a `CreateIssuePayload` with `IssueLabelKind.Start`, and such a payload cannot exist without the id of the owner's
approving comment, see [Payloads](#payloads). One type, `start_issue`, writes it on an issue of the owner that exists.
`StartIssueHandler` adds it through `IItemHost.AddStartLabelAsync`, see [Handlers](#handlers). A label action cannot carry
`agent`.

An `add_labels` or `remove_labels` payload holds `WritableLabel` values (`src/Cade.Application/Outbox/Labels/WritableLabel.cs`).
`WritableLabel.Parse` accepts exactly the labels of `Writable` and throws `InvalidInputException`
`Label '<label>' is invalid, it is not one CADE writes.` for any other. The code that writes these two actions uses the
five instances `NeedsSpec`, `Routine`, `NeedsDecision`, `AwaitingOwner` and `Proposed`, so no code builds such a payload
with `agent`.
`OutboxPayloadCodec` writes the `Value` of each label, so the stored JSON is a list of label names, and parses each
stored name with `WritableLabel.Parse`. A stored label outside `Writable` throws `StoredDataException` with
`The outbox_actions row <key> cannot be read, its payload is invalid: Label '<label>' is invalid, it is not one CADE writes.`
So a row edited by hand to carry `agent` is failed at the claim like any unreadable payload, and no `add_labels` or
`remove_labels` action can start work.

A `change_labels` payload holds `OwnerLabel` values (`src/Cade.Application/Outbox/Labels/OwnerLabel.cs`), the labels of a
repository that are not among the six. `OwnerLabel` refuses all six, compared without regard to case. The codec parses
each stored name with `OwnerLabel.Parse`, so a `change_labels` row edited by hand to carry `agent` is failed at the claim
too.

### Actions of an issue

An outbox action belongs to exactly one owner, a task, an `issues` row, a finding or an
[item](#actions-of-an-item), so CADE can write to an issue before a task exists. `OutboxAction` has `TaskKey? TaskKey`,
`int? Attempt`, `IssueKey? IssueKey`, `FindingKey? FindingKey` and `RepositoryItemId? Item`. The table enforces the one
owner, see [Database](database.md#outbox_actions).

| Method of `IOutboxStore` | What it writes |
|---|---|
| `EnqueueForIssueAsync(issue, actions, ct)` | locks the `issues` row of the `IssueKey` `issue` with `select ... for update`, then inserts each action with the next `seq` after the highest of that issue. The key is `OutboxKeys.ForIssue(issue, type, purpose)`, and `on conflict (idempotency_key) do nothing` makes a repeated write a no-op |
| `EnqueueForTaskAsync(task, attempt, expected, actions, ct)` | the same for a task, outside a lease. It locks the `tasks` row of the `TaskKey` `task`, inserts nothing unless the task is in `expected` at `attempt`, and uses `OutboxKeys.For` |
| `EnqueueForItemAsync(item, action, ct)` | one action of an item, and it returns an `ItemWriteResult`, see [Actions of an item](#actions-of-an-item) |

The issue poller calls `EnqueueForIssueAsync` for the comments and labels that belong to an issue without a task, see
[Intake](intake.md). It calls `EnqueueForTaskAsync` for the failure report and the label repair of an issue task, see
[Intake](intake.md#failure-reports), and the merge observer calls it for the label repair of a pull request, see
[Worker](worker.md#merge-observer). `EpicLifecycle` calls it for the comments and the close of an epic, see
[Task pipeline](task-pipeline.md#the-end-of-an-epic). The panel calls it for a command of the owner and answers 409 on
`TaskMovedOn`, see [Panel](panel.md#commands-and-the-stop). `EnqueueForIssueAsync` returns how many rows it
inserted. `EnqueueForTaskAsync` returns an `OutboxWriteResult`,
`Written` with how many rows it inserted, or `TaskMovedOn` with the current state when the task has moved on, which the
issue poller and the label repair of the merge observer log at Debug as `OutboxWriteSkipped`. `EpicLifecycle` expects
`closed`, which no task leaves. A `TaskKey` with no row is a bug of the caller and throws
`InvalidOperationException`. The lock serializes writers,
so two writers for one task never take the same `seq`. A write outside a lease has no lease to order it, so the
row lock does that work. Each action is a `PurposedOutboxAction`, so its purpose cannot be missing, and `OutboxPurpose.For` throws `ArgumentException` for an invalid one before any
row is written.

`OutboxKeys.ForIssue` builds `issue/<issue key>/<key name>/<purpose>` from an `IssueKey`, for example `issue/7/post_comment/no-project`. The
purpose is required and follows the rule of `Slug`.

The claim treats an issue like a task. Its `not exists` clause compares the owners with
`(b.task_id = a.task_id or b.issue_id = a.issue_id or b.finding_id = a.finding_id or (b.item_repo = a.item_repo and
b.item_number = a.item_number))`, so the actions of one issue run in `seq` order. `PostgresOutboxClaim.CompleteAsync`
changes a task only when the action has one. A failed action of an issue is marked `failed` and nothing else changes. It skips no other action and moves no task.

### Actions of a finding

A finding that the triage judged `file` owns one `create_issue` action. `IFindingStore.ApplyTriageAsync` writes it in the
transaction that stores the verdict and the decision, through `TaskSql.InsertFindingActionAsync`, so `IOutboxStore` has no
method for it. The key is `OutboxKeys.ForFinding(finding, type, purpose)` with the purpose `file`
(`FindingIssues.FilePurpose`), for example `finding/7/create_issue/file`. The insert has no `on conflict` clause. A key
that exists means that the finding was filed before, so the insert fails and rolls the whole triage back.

The claim keeps the actions of one finding in `seq` order, and the actions of two findings do not wait for each other. A
failed action of a finding is marked `failed` and parks nothing, like the action of an issue. The log line of the
dispatcher names the finding, because it holds the key.

### Actions of an item

An item is an issue or a pull request of a watched repository, named by a `RepositoryItemId`. An action of an item
holds it in the columns `item_repo`, which is the repository in lower case, and `item_number`.

`IOutboxStore.EnqueueForItemAsync(item, action, ct)` stores one action in one transaction and returns an
`ItemWriteResult`. The key is `OutboxKeys.ForItem(item, type, purpose)`.

1. A stored action with the key and an equal payload, compared as `jsonb`, ends as `Written` with the count 0. A stored
   action with the key and another payload ends as `OtherPayload`. So a form that is sent again gets its first answer,
   whatever the item is by now.
2. It locks the row of the item in `repository_items`. No row, or a row that is not open, ends as `ItemNotOpen`.
3. A pending action of the item with another key ends as `ActionWaiting`.
4. It inserts the row with the next `seq` of the item and ends as `Written` with the count 1. When a request beside this
   one wrote the key in the meantime, it inserts nothing and the count is 0.

So one action of an item waits at a time, which the unique index `outbox_actions_item_pending` keeps too.

The dispatcher hands an action with an item, together with its handler, to `ItemActionRunner` in
`src/Cade.Application/Outbox/Items/ItemActionRunner.cs`.

1. When the action waited longer than `ItemActionLimits.MaxWait`, which is ten minutes, the runner runs no handler and
   refuses with `ItemRefusals.WaitedTooLong`, after step 3. An earlier try may have reached GitHub before the worker
   stopped, so the text of that refusal does not say that nothing was done, and the reading of step 3 shows what is true.
2. Otherwise it runs the handler.
3. After a result, and after any `EnvironmentException` that is no `TransientException`, it reads the item with
   `IItemHost.FindItemAsync` and records it in the [repository copy](repository-copy.md), or removes its row when GitHub
   no longer has the item. Then the result or the exception goes on to the dispatcher as it came.
4. A `TransientException` goes on at once and nothing is read. The action is tried again, and the ten minutes still
   count from when it was written. Any other exception that is no `EnvironmentException` goes on without a reading too.
5. A failure of step 3 is logged as `Outbox action <key> could not read its item again: <message>`, with the secrets
   redacted, and changes nothing else.

The database measures the wait when the dispatcher claims the action, so no clock of another process plays a part.
`ItemRefusals` in the same folder holds the sentences with which CADE refuses an action of an item. A failed action of an
item marks its own row only. It skips no other action and moves no task.

### Idempotency keys

`OutboxKeys.For(task, attempt, type, purpose)` builds `task/<task key>/attempt/<attempt>/<key name>` from a `TaskKey`, and adds
`/<purpose>` when a purpose is given. The purpose is an `OutboxPurpose`, and only `OutboxPurpose.For(kind, parts)` builds
one. It joins the kind and the parts with `-`, writes numbers in the invariant culture and throws `ArgumentException`
when the text does not follow the rule of `Slug`, lowercase words joined by `-`. Every purpose builder, such as
`FailureComment.PurposeFor`, and every fixed purpose, such as `gate`, goes through it. The task key is the number of
the task row and not the slug.

| Type | Example key |
|---|---|
| `PushBranch` | `task/42/attempt/1/push_branch` |
| `OpenPullRequest` | `task/42/attempt/1/open_pull_request` |
| `AddLabels` | `task/42/attempt/1/add_labels/gate` |
| `RemoveLabels` | `task/42/attempt/1/remove_labels/gate` |
| `PostComment` | `task/42/attempt/2/post_comment/needs-human` |
| `PostComment` of an issue | `issue/7/post_comment/no-project` |
| `PostCommand` | `task/42/attempt/2/post_command/form-7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10` |
| `CreateIssue` of a filed finding | `finding/7/create_issue/file` |
| `CreateIssue` of the second child of a split | `task/42/attempt/1/create_issue/child-2` |
| `CreateIssue` of the proposed epic of an oversized task | `task/42/attempt/1/create_issue/proposal` |
| `CloseIssueSilently` of an item | `item/acme/widgets/7/close_issue_silently/form-7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10` |
| `MergePullRequest` of an item | `item/acme/widgets/8/merge_pull_request/form-7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10` |
| `ClosePullRequest` of an item | `item/acme/widgets/8/close_pull_request/form-7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10` |
| `PostOwnerComment` of an item | `item/acme/widgets/7/post_owner_comment/form-7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10` |
| `ChangeLabels` of an item | `item/acme/widgets/7/change_labels/form-7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10` |
| `StartIssue` of an item | `item/acme/widgets/7/start_issue/form-7f3b2c1a-9d4e-4f6b-8a2c-1e5d9b7c3a10` |
| `CloseIssue` of an epic | `task/42/attempt/1/close_issue/children-merged` |
| `PostComment` on an epic for a child closed without a merge | `task/42/attempt/1/post_comment/child-closed-claushh-issue-12` |
| `PostComment` on an epic for the children that are not confirmed as opened | `task/42/attempt/1/post_comment/children-unopened` |

The panel gives a command and an action of an item the purpose `form-<id>`, with the id of the form that sent it, so a
form that is sent twice writes one action.

`OutboxKeys.ForItem(item, type, purpose)` builds `item/<repository in lower case>/<number>/<key name>/<purpose>` from a
`RepositoryItemId`, and the purpose is required.

The attempt is part of the key, so a retried task writes new actions and never collides with those of the earlier
attempt. A purpose tells apart two actions of one type in one attempt, such as two comments. The children of a split
take the purpose `child-<position>`, with the position of the child in the split, and the payload of a child names the
keys of its dependencies in this form. An attempt stops over the size limit at most once, so the purpose `proposal` of its
proposed epic is fixed, see [Intake](intake.md#the-proposed-epic).

The three actions of `EpicLifecycle` belong to the epic task. The purposes `children-merged` and `children-unopened` are
fixed, and `child-closed-<id>` holds the task id of the child. None holds a time, so an epic gets at most one close, at
most one comment for the children that are not confirmed as opened and at most one comment per closed child, however many
passes of the merge observer compute them again.

`OutboxMarker.ForKey(key)` returns `<!-- cade key=<key> -->`, and `OutboxMarker.Prefix` is the start of every CADE
marker. A comment carries it, so a handler can look the comment up by its key before it posts, because the GitHub REST
calls for a comment accept no idempotency key. An issue that CADE creates carries it as the first line of its body for
the same reason. The comment of a `post_owner_comment` action ends with this marker and not with that of a command, so
`OwnerCommands` reads no command from it, see [Intake](intake.md#owner-commands).

`CommandMarker.ForKey(key)` in `src/Cade.Application/Outbox/Commands/CommandMarker.cs` returns
`<!-- cade command=<key> -->`, the marker of a command of the owner. It starts with `OutboxMarker.Prefix`, so
a posted command is never a text of a reviewer. `CommandMarker.OwnerText(body, task, attempt)` says which part of a comment
is the text of the owner. `OwnerCommands` reads every comment of the owner through it, see
[Intake](intake.md#owner-commands), and `ReviewRounds` finds a waiting `/fix` through it, see
[Task pipeline](task-pipeline.md#the-external-review-round).

| The body | The answer |
|---|---|
| holds no `<!-- cade` | the body as it is |
| holds `<!-- cade command=task/<task key>/attempt/<attempt>/post_command/` for the task and the attempt asked about | the body without the lines that hold `<!-- cade`, with the end trimmed |
| holds any other `<!-- cade` | `null` |

The second row matches the key up to the `/` behind `post_command`, so the key of a command needs a purpose.

### Dispatcher

`OutboxDispatcher` in `src/Cade.Application/Outbox/Dispatch/OutboxDispatcher.cs` handles one action per call of
`DispatchOnceAsync(ct)` and returns `false` when no action is eligible. It reads the actions through the port
`IOutboxStore` and `IOutboxClaim` in `src/Cade.Application/Ports/Tasks/`, and `PostgresOutboxStore` and `PostgresOutboxClaim`
in `src/Cade.Adapters.Postgres/Outbox/` implement them.

1. `IOutboxStore.ClaimNextAsync` begins a transaction and locks one action row with the statement below. When it returns
   an action, the dispatcher starts a `delivery` span. The span continues the trace stored in `traceparent` when that
   value can be read, and else starts a trace of its own, see
   [Telemetry](telemetry.md#the-delivery-belongs-to-the-attempt). The column changes nothing about the delivery.
2. The dispatcher finds the handler of the action type in the handlers that `AddCadeApplication` registered. Without
   one, it fails the action at once with `no handler for <key name>` and no retry.
3. It loads the secrets with `ISecretStore.TryRead`. When they cannot be loaded, it redacts the failure message with
   `SecretSet.Empty.Redact`, which replaces the tokens of a known format, logs it like a failed attempt and fails the
   action with it and the backoff of `OutboxRetryPolicy`, and the handler does not run. Otherwise it runs the handler,
   through `ItemActionRunner` when the action has an [item](#actions-of-an-item), while the claim, with its transaction
   and its row lock, stays open.
4. When the handler throws, the dispatcher redacts the message with `SecretSet.Redact` and decides by the category of the
   [error model](conventions.md#the-error-model). A `StateChangedException`, an `UnavailableException` or a
   `StoredDataException`, `OutboxRefusedException` included, is logged as a refusal and fails the action at once with no
   retry. A `TransientException` and any exception that is no `EnvironmentException` are logged with the redacted text
   and fail the action with the backoff of `OutboxRetryPolicy`.
5. When it succeeds, `IOutboxClaim.CompleteAsync` records the result and commits. When that made the task delivered, the
   dispatcher calls `IWorkspaceStore.DeleteGitDirectory` for the workspace of each push of the attempt. A failed release is logged
   and never thrown, because the action is already committed.

```sql
select id, task_id, attempt, issue_id, finding_id, seq, type, idempotency_key, payload::text as payload,
       attempts, max_attempts, traceparent, item_repo, item_number,
       extract(epoch from now() - created_at)::float8 as waited_seconds
from outbox_actions a
where a.status = @pending and a.available_at <= now()
  and not exists (select 1 from outbox_actions b
                  where (b.task_id = a.task_id or b.issue_id = a.issue_id or b.finding_id = a.finding_id
                          or (b.item_repo = a.item_repo and b.item_number = a.item_number))
                    and b.seq < a.seq and b.status = @pending)
order by a.id
limit 1
for update skip locked;
```

`@pending` is `OutboxStatusNames.Pending`. An action of an item carries `waited_seconds` as `OutboxAction.Waited`, which
is zero for every other action.
`for update skip locked` gives each action to one dispatcher. A second dispatcher skips the locked row and, because that
row is still pending, also finds no later action of the same task, issue, finding or item, since the `not exists` clause
holds it back. The action needs no lease column. Postgres releases the lock when the connection closes, so an action whose worker died is
pending again at once with its attempts unchanged. The clause on `seq` keeps the order of the actions of a task, which
the pull request needs, because it needs the pushed branch.

```mermaid
sequenceDiagram
    participant D as OutboxDispatcher
    participant P as Postgres
    participant G as GitHub
    D->>P: begin, select the action for update skip locked
    P-->>D: the pending action, row locked
    D->>G: find the pull request by head and base, create it when missing
    G-->>D: pull request 7
    Note over D,P: the worker dies here, before the commit
    P->>P: the connection closes, the transaction rolls back, the lock is released
    D->>P: next dispatch, select the action for update skip locked
    P-->>D: the same action, still pending
    D->>G: find the pull request by head and base
    G-->>D: pull request 7 with the same body, so nothing is created or changed
    D->>P: mark the action done, record the pull request on the task, commit
```

`IOutboxClaim.CompleteAsync` writes in the one transaction of the claim.

| Action | What it records |
|---|---|
| any | `status` is `done`, `attempts` grows by one, `last_error` is cleared and `result` holds `{}`, for a pull request `{"pullRequest":{"number":<n>,"url":"<url>"}}`, for a comment `{"commentId":<id>}`, and for a created issue `{"issue":<n>}` |
| `CreateIssue` | an `issues` row with the repository in lowercase, the number, `created_by` `cade`, `approved_by_comment_id`, `replaces_task_id` and `finding_id` from the payload. On a conflict with a row whose `created_by` is `owner`, which the intake writes when it ingests the issue first, it sets those four columns and keeps `task_id`. For a filed finding it also sets `findings.issue_id` to that row. A handler result without the issue throws `InvalidOperationException` and rolls the claim back |
| `PushBranch` | `tasks.pushed_sha` is the commit of the payload |
| `OpenPullRequest` | `tasks.pull_request_number`, `tasks.pull_request_url` and `tasks.merge_state` `open` for an `OpenPullRequestPayload`. An `UpdatePullRequestPayload` writes none of the three. A handler result without a pull request throws `InvalidOperationException` for either payload and rolls the claim back |
| last pending action of a `delivering` task | `tasks.status` becomes `delivered`, `tasks.state_since` is set to `now()`, and `CompleteAsync` returns the push payloads of the attempt that are `done` so the dispatcher can release their git directories |

An action of an issue or of an item records only its own `done` status and result, and one of a finding also the issue.
The task rows above are touched only when the action has a task. The task is matched by its id and the attempt of the action, so an action of an older attempt changes no column of a task
that has moved on. The move to `delivered` also needs the status `delivering`. It is not matched by a lease, because no
worker holds a lease in `delivering`. `PostgresTaskQueue.TransitionAsync` is not used for these moves.

`IOutboxStore.ResultsOfAsync(keys, ct)` reads the `result` of the `done` actions among the keys and returns them by key.
It rebuilds `IssueCreated`, `CommentPosted` or `PullRequestOpened` from the fields `issue`, `commentId` and
`pullRequest`, and `Done` from a result with none of them. A key without a `done` action is absent.

`IOutboxStore.WorkspacesInUseAsync` returns the workspace locations of the `push_branch` actions of tasks in
`delivering` or `needs_human`. A task in those states may still need its git directory, so a caller of
`IWorkspaceStore.Sweep` passes them as the set to keep.

### Handlers

`IOutboxHandler` has the `Type` it serves and `ExecuteAsync(action, secrets, ct)`, which must be safe to run again after
a crash at any point. `AddCadeApplication` registers one handler for each of the fourteen types.

| Handler | What it does | Why a second run is safe |
|---|---|---|
| `PushBranchHandler` | calls `IWorkspaceGit.PushBranchAsync` with a `Workspace` built from the payload, the commit and the `PushMode` of the payload and `IRepositoryHost.PushTarget`. Returns `OutboxResult.Done` | the push sends one fixed commit, so pushing it again leaves the branch where it was. With `PushMode.FastForward` it never replaces a remote commit, and a push that is not a fast-forward is refused before it is pushed. Every refusal, in either mode, is a `PushRejectedException`, which is a `StateChangedException`, so the action fails at once without a retry. The handler catches nothing. A workspace outside the data root throws `UntrustedWorkspaceException` before anything is pushed |
| `OpenPullRequestHandler` | calls `PullRequestPublisher.OpenAsync` with the draft of an `OpenPullRequestPayload`, or `PullRequestPublisher.UpdateAsync` with the draft and the number of an `UpdatePullRequestPayload`, and returns the `PullRequestRef` in `OutboxResult.PullRequestOpened` | the publisher finds the pull request again, see below. When `UpdateAsync` finds no open pull request, it throws a `StateChangedException` and creates nothing, so the action fails at once without a retry |
| `AddLabelsHandler` | calls `IRepositoryHost.AddLabelsAsync` with the labels of the payload and returns `OutboxResult.Done` | adding a label that is already on the issue changes nothing |
| `RemoveLabelsHandler` | calls `IRepositoryHost.RemoveLabelsAsync` with the labels of the payload, which removes them one at a time in order, and returns `OutboxResult.Done` | removing a label that is not on the issue counts as removed |
| `PostCommentHandler` | checks the body, then posts it with the hidden marker of the idempotency key and returns the comment id in `OutboxResult.CommentPosted` | the marker is searched first, see below |
| `CreateIssueHandler` | reads the numbers of its dependencies, checks the text, then opens the issue with the marker of the idempotency key as its first line and the label of the payload, and returns the number in `OutboxResult.IssueCreated` | the marker is searched first, see below |
| `CloseIssueHandler` | posts the comment of the payload with the hidden marker of the idempotency key, closes the issue and returns `OutboxResult.Done` | a closed issue is left alone and the marker is searched first, see below |
| `PostCommandHandler` | checks the text, then posts it with the hidden command marker of the idempotency key on the number of the payload and returns the comment id in `OutboxResult.CommentPosted` | the marker is searched first, see below |
| `CloseIssueSilentlyHandler` | reads the item, closes an open issue without a comment and returns `OutboxResult.Done` | a closed issue is left alone, see below |
| `MergePullRequestHandler` | reads the item, checks it against the payload, the task of the pull request and the checks of the commit, merges it and returns `OutboxResult.Done` | a pull request that is merged with the head of the payload is done, see below |
| `ClosePullRequestHandler` | reads the item, closes an open pull request and returns `OutboxResult.Done` | a closed pull request is left alone, see below |
| `PostOwnerCommentHandler` | reads the item, checks the text, then posts it with the hidden marker of the idempotency key and returns the comment id in `OutboxResult.CommentPosted` | the marker is searched before the state of the item is checked, see below |
| `ChangeLabelsHandler` | reads the item and the labels of the repository, adds and removes the named labels and returns `OutboxResult.Done` | only a label that the item lacks is added and only one that it has is removed, see below |
| `StartIssueHandler` | reads the item, adds the label `agent` to an open issue of the account of the token and returns `OutboxResult.Done` | an issue that has the label is done, see below |

`IssueTargetResolver` in `src/Cade.Application/Outbox/Issues/IssueTargetResolver.cs` turns the `IssueTarget` of a label or
comment payload into a number. An issue target is that number. A pull request target is the number of the open pull
request that `IRepositoryHost.FindOpenPullRequestAsync` finds for the head branch with no base branch. When there is none,
it throws
`StateChangedException` `No open pull request has the head <branch>.`, which the dispatcher fails at once without a retry,
like the refusal of `PullRequestPublisher.UpdateAsync`.

`AddLabelsHandler` and `RemoveLabelsHandler` check no label themselves. Their payload holds only `WritableLabel`
values, so a label outside `AgentLabels.Writable` never reaches them, whether the payload came through the codec or not.

`PostCommentHandler` calls `CommentChecks.Check` (`src/Cade.Application/Outbox/Comments/CommentChecks.cs`) for the first three
checks, in this order. When the secrets load, `RunningStage` and `GatedStage` prepare the comments they write with a
transition through `CommentDraft.Prepare`, which redacts the comment and calls the same method, so the handler refuses
such a comment only when the secrets changed in between, see [Task pipeline](task-pipeline.md#questions).

1. A needle of `SecretScanPolicy.NeedlesFor(secrets)` found in the body throws `OutboxRefusedException` `Comment refused, it contains <label>.`
   The label is the secret key name or `Anthropic key prefix`, never a value.
2. A body over `CommentText.MaxBytes` (60 000 bytes of UTF-8) throws `OutboxRefusedException` `Comment refused, it has <n> bytes.`
3. A body that already holds `OutboxMarker.Prefix` throws `OutboxRefusedException` `Comment refused, it contains a CADE marker.`
   Text that CADE did not write could otherwise carry the marker of another action, and that action would find this
   comment and skip its own post.
4. It builds the marker with `OutboxMarker.ForKey(action.IdempotencyKey)` and asks `IRepositoryHost.FindCommentAsync`
   for a comment that holds it. Only a comment written by the account of the token counts. When one exists, its id is
   the result and nothing is posted.
5. Otherwise it posts the body, a blank line and the marker with `CreateCommentAsync`, and returns the new id.

A crash after GitHub created the comment and before the action was marked done therefore ends with one comment. The
repeated action finds the marker and returns the same id. The author check matters on a public repository, because the
keys are predictable. Without it a stranger could post a comment with a guessed marker, and the action would count
that comment as its own post and never post.

`PostCommandHandler` (`src/Cade.Application/Outbox/Commands/PostCommandHandler.cs`) takes the same steps with three
differences. It checks `Text`, it takes the number from the payload and resolves no `IssueTarget`, and its marker is
`CommandMarker.ForKey(action.IdempotencyKey)`. A command with a secret or a CADE marker is therefore never posted.

`CreateIssueHandler` (`src/Cade.Application/Outbox/Issues/CreateIssueHandler.cs`) does these steps.

1. It reads the results of `DependsOnKeys` with `IOutboxStore.ResultsOfAsync`. A key without an `IssueCreated` result
   throws `InvalidOperationException` `Issue action <key> ran before <dependency key> finished.` The claim runs the
   actions of one task in `seq` order and the children of a split are written in creation order, so this is a bug in
   that order.
2. It builds the marker with `OutboxMarker.ForKey(action.IdempotencyKey)`.
3. It looks for the marker with `IRepositoryHost.FindIssueByMarkerAsync` in the issues that the token's user opened, in any
   state and with any label. An issue whose body holds the marker is the create of an earlier try, and its number is the
   result, also when the owner closed it or changed its labels since. A pull request does not count.
4. It runs `CommentChecks.Check` over the title and the body rendered without the marker, so a secret, a body over
   `CommentText.MaxBytes` or a CADE marker in text that an agent wrote throws `OutboxRefusedException` with the
   message of the comment check.
5. It renders the body with `IssueBody.Render`, the marker first, the parent as `#<number>` and each dependency as
   `- #<number>`, and opens the issue with `IRepositoryHost.CreateIssueAsync` and the label of the payload.

A crash after GitHub created the issue and before the action was marked done therefore ends with one issue, and the
search by the token's user keeps a stranger's issue with a guessed marker from counting, as for a comment.

`CloseIssueHandler` (`src/Cade.Application/Outbox/Issues/CloseIssueHandler.cs`) does these steps.

1. It reads the issue with `IRepositoryHost.FindIssueAsync`. A missing issue throws `StateChangedException`
   `Issue <owner>/<name>#<number> does not exist or is gone.`, so the action fails at once. A closed issue is done, and
   nothing is written, so an issue that the owner closed first gets no comment.
2. It runs `CommentChecks.Check` over the comment and throws `OutboxRefusedException` like `PostCommentHandler`.
3. It looks for a comment with the marker of the key and posts the comment, a blank line and the marker when there is
   none.
4. It closes the issue with `IRepositoryHost.CloseIssueAsync`.

A crash between the comment and the close therefore ends with one comment. The repeated action finds the marker and only
closes the issue.

`CloseIssueSilentlyHandler` (`src/Cade.Application/Outbox/Issues/CloseIssueSilentlyHandler.cs`) does these steps.

1. It reads the item with `IItemHost.FindItemAsync`. An item that GitHub no longer has throws `OutboxRefusedException`
   with `ItemRefusals.Gone`.
2. A pull request throws it with `ItemRefusals.NotAnIssue`.
3. A closed issue is done. An open one is closed with `IRepositoryHost.CloseIssueAsync`, and no comment is posted.

`MergePullRequestHandler` (`src/Cade.Application/Outbox/PullRequests/MergePullRequestHandler.cs`) does these steps. Each
refusal is an `OutboxRefusedException` with a sentence of `ItemRefusals`.

1. It reads the item with `IItemHost.FindItemAsync`. An item that GitHub no longer has is refused with `Gone`. An issue,
   and a pull request without its detail, is refused with `NotAPullRequest`.
2. A pull request that is merged and whose head is the commit of the payload is done. One that is merged with another
   head, or closed, is refused with `NoLongerOpen`.
3. An author other than the account of the token, which `IRepositoryHost.IdentityAsync` gives, is refused with
   `OtherAccount`. The two are compared by id.
4. A draft is refused with `Draft`, a head other than the one of the payload with `HeadMoved`, and a base branch other
   than the one of the payload with `BaseChanged`.
5. It asks `IDeliveryLedger.FindTaskStateAsync` for the task of the pull request. A task that
   `PullRequestHolds.HeldByCade` holds is refused with `CadeWorks`. It holds a task that is `Queued`, `Delivering` or in
   a leased state. A pull request without a task is not held.
6. Only now it reads the checks of the commit with `IItemHost.ChecksOfAsync`. Checks that cannot be read, which is an
   `UnavailableException`, are refused with `ChecksNotRead`, failed ones with `ChecksFailed` and running ones with
   `ChecksRunning`. A commit without a check passes.
7. It merges with `IItemHost.MergePullRequestAsync` and the head of the payload. A `StateChangedException` of that call
   becomes a refusal with `GitHubRefused`, a space and the message of the exception.

A `TransientException` passes at every step, so the action is tried again.

`ClosePullRequestHandler` (`src/Cade.Application/Outbox/PullRequests/ClosePullRequestHandler.cs`) does these steps.

1. It reads the item with `IItemHost.FindItemAsync`. An item that GitHub no longer has is refused with `Gone`, and an
   issue with `NotAPullRequest`.
2. A merged pull request is refused with `AlreadyMerged`. A closed one is done.
3. A pull request whose task `PullRequestHolds.HeldByCade` holds is refused with `CadeWorks`.
4. It closes the pull request with `IItemHost.ClosePullRequestAsync`. It does not check the author, so a pull request
   of another account is closed too.

`PostOwnerCommentHandler` (`src/Cade.Application/Outbox/Comments/PostOwnerCommentHandler.cs`) does these steps.

1. It reads the item with `IItemHost.FindItemAsync`. An item that GitHub no longer has is refused with `Gone`.
2. It runs `CommentChecks.Check` over the text and refuses it with the message of that check, like `PostCommandHandler`.
3. It builds the marker with `OutboxMarker.ForKey(action.IdempotencyKey)` and asks `IRepositoryHost.FindCommentAsync`
   for a comment that holds it. When one exists, its id is the result and nothing is posted.
4. An item that is not open is refused with `NotOpen`.
5. Otherwise it posts the text, a blank line and the marker with `CreateCommentAsync`, and returns the new id.

Step 3 stands before step 4, so a second run after a close still ends with the comment of the first one.

`OwnerCommentText.Compose` (`src/Cade.Application/Outbox/Comments/OwnerCommentText.cs`) prepares the text of such a
comment, and the [route of the panel](panel.md#actions-of-an-item) calls it. It trims the text. It refuses an empty text,
one that holds `OutboxMarker.Prefix`, one over `OwnerComment.MaxTextBytes` of 8 KiB and one that `OwnerComment.Parse` does
not read as a `PlainComment`, so a command does not travel this way.

`ChangeLabelsHandler` (`src/Cade.Application/Outbox/Labels/ChangeLabelsHandler.cs`) does these steps.

1. It reads the item with `IItemHost.FindItemAsync`. An item that GitHub no longer has is refused with `Gone`, and one
   that is not open with `NotOpen`.
2. It asks `IItemHost.ListLabelsAsync` once for the labels of the repository. A name of `Add` or `Remove` that is none of
   them is refused with `UnknownLabel`, and nothing is written.
3. It adds the named labels that the item lacks with `AddOwnerLabelsAsync`, then removes the named labels that it has
   with `RemoveOwnerLabelsAsync`. A call without a label is not made.

Names are compared without regard to case, and the handler sends the spelling of the repository.

`StartIssueHandler` (`src/Cade.Application/Outbox/Labels/StartIssueHandler.cs`) does these steps.

1. It reads the item with `IItemHost.FindItemAsync`. An item that GitHub no longer has is refused with `Gone`.
2. A pull request is refused with `NotAnIssue`, and an issue that is not open with `NotOpen`.
3. An issue with the label `agent`, compared without regard to case, is done.
4. An author other than the account of the token, which `IRepositoryHost.IdentityAsync` gives, is refused with
   `OtherAccount`. The two are compared by id.
5. It adds the label with `IItemHost.AddStartLabelAsync`.

`CommentText` in `src/Cade.Application/Intake/PostedComments/CommentText.cs` prepares text that CADE did not write, such
as the agent's question, check output or a patch. `Fenced(text, info)` puts the text in a fenced block whose fence is
one backtick longer than the longest run of backticks in the text, and at least three, each fence on its own line.
GitHub renders no mention, link, image or issue reference inside a code block, so such text cannot notify people or load
an image, and text that holds backticks cannot close the block early. `InlineCode(text)` does the same for one word
inside a sentence, with a code span whose backtick run is longer than any run in the text, and one space inside the span
on both sides when the text starts or ends with a backtick. `Cut(text, maxBytes)` keeps whole lines while their UTF-8
size plus the final line `[cut at <maxBytes> bytes]` stay within the limit, so the result is never longer than
`maxBytes`. A line is kept whole or dropped, so no UTF-8 sequence is split. Text that fits is returned unchanged, and
when even the final line does not fit the result is empty.

`CommentText.Inert(text)` is for Markdown of an agent that stays Markdown, such as the fields of a triage. It writes
`<!--` as `&lt;!--` everywhere, also in code, so the text holds no HTML comment and no CADE marker. One regular expression
then finds fenced blocks, code spans on one line, mentions, `<` and `[`. The code stays as it is, a mention such as `@name`
becomes a code span through `InlineCode`, any other `<` becomes `&lt;` and any `[` becomes `&#91;`. An `@` after a letter or
a digit, as in an address, stays.

GitHub shows `&#91;` as a bracket and does not read it as Markdown. Without the escape it would hide a reference definition
such as `[x]: https://a.invalid "text"`, a footnote definition and a link without a text, while an agent that reads the issue
sees them, and it would fetch an image. Now each of them is plain text. A bare URL still becomes a link, and `- [ ]` still
shows a checkbox. A bracket after a backslash shows as the text `&#91;`.

This second part is best effort. An agent can still read the following text that GitHub does not show.

| Stays open | Example |
|---|---|
| Invisible Unicode characters | tag characters and zero width spaces |
| The words after the language of a fence | ` ```text more words ` |
| Table cells past the last column of the header | a third cell in a table with two columns |
| A text crafted so that GitHub sees code elsewhere than the expression, which can also get a mention or an image through | a fence indented by four spaces, or a backslash before the first backtick of a code span |

`PullRequestPublisher` in `src/Cade.Application/Delivery/PullRequests/PullRequestPublisher.cs` is the one policy for a pull
request.

1. It asks `IRepositoryHost.FindOpenPullRequestAsync` for an open pull request with the head and the base of the draft.
2. When there is none, `OpenAsync` creates one with `CreatePullRequestAsync` and returns its `PullRequestRef`, the number and the URL.
   `UpdateAsync` throws `StateChangedException` instead and creates nothing.
3. When there is one and its body differs from the body of the draft, it calls `UpdatePullRequestBodyAsync`.
   An equal body is left alone.

A crash after GitHub created the pull request and before the action was marked done therefore ends with one pull
request. The repeated action finds it by head and base and does not create a second one.

### Retries and failure

A `TransientException` and any handler failure that is no `EnvironmentException` are retried with a backoff.
`OutboxRetryPolicy.RetryAfter(attemptsBefore, maxAttempts)` returns
`10 s * 2^attemptsBefore` while `attemptsBefore + 1 < maxAttempts`, and `null` after that. A new action has
`max_attempts` 5.

| Failure of the action | `attempts` before | Result |
|---|---|---|
| 1st | 0 | stays `pending`, `available_at` is `now()` plus 10 s |
| 2nd | 1 | stays `pending`, plus 20 s |
| 3rd | 2 | stays `pending`, plus 40 s |
| 4th | 3 | stays `pending`, plus 80 s |
| 5th | 4 | `failed` |

Each failure adds one to `attempts` and keeps the error in `last_error`. A `failed` action of a task also ends the task
attempt, except a `post_command`. Every `pending` action of the same task and attempt becomes `skipped`, and a task in
`delivering` becomes `needs_human` with the reason `outbox action <key name> failed: <error>` and a new `state_since`. A
task in another state is not changed, with one exception below. A `failed` action of an issue ends nothing else. A `failed` action of a finding ends
nothing else either. The finding keeps its verdict `file` without an issue, its decision stays open, and no code files it
again. The same holds for a `failed` action of an item.

The exception is the comment with the split proposal of an epic. The epic already waits in `awaiting_decision` when that
comment is posted, and without it the owner has nothing to decide on. So the epic becomes `needs_human` in the same way,
and the poller reports it on the issue. The claim recognizes the comment by its idempotency key, which `SplitComment.KeyOf`
builds, and not by its type. The label of the proposal and the label repairs of the poller are task actions in
`awaiting_decision` too, and none of them ends a decision that the owner can already read. The comment and the labels of a
held workflow change have other keys, so that task stays in `awaiting_decision`.

A command of the owner belongs to no delivery. A `failed` `post_command` therefore changes its own row only. It skips no
action that waits and parks no task, also not one in `delivering`. A waiting `post_command` is still `skipped` when
another action of its attempt fails for good and skips the rest, and when a stop of the owner takes the attempt, see
[Task queue](task-queue.md#stop).

The epic of an approved split is a task in another state, because `/approve` closes it before its `create_issue`
actions run. `EpicLifecycle` names the children of the failed and the skipped actions in one comment on the epic, see
[Task pipeline](task-pipeline.md#the-end-of-an-epic).

| Situation | Result |
|---|---|
| The worker stops while a handler runs | the token is cancelled, the claim is disposed and rolls back, and the dispatcher rethrows. The action stays `pending` with no attempt counted. An `OperationCanceledException` that does not come from the token, for example a timeout of the HTTP client, is an ordinary failure |
| The worker dies while a handler runs | the connection closes and Postgres releases the row lock. The action is claimed again and the handler runs again |
| There is no handler for the type | the action is `failed` at once with `no handler for <key name>` |
| A handler throws a `StateChangedException`, an `UnavailableException` or a `StoredDataException`, such as `OutboxRefusedException` or `PushRejectedException` | the action is `failed` at once with the message and no retry, and the dispatcher logs a warning. `attempts` is one more than before. The rules for a task, an issue, a finding and an item are the same as for the fifth failure |
| The payload cannot be read | `ClaimNextAsync` does not return the action. In the transaction that read it, it marks the action `failed` with `could not read the payload: <message>`, skips the pending actions of the task and attempt, moves a `delivering` task or an epic that lost its proposal to `needs_human`, commits and goes on to the next eligible action. Otherwise a hand-edited row would roll back on every poll and block its task with no signal. An unreadable `post_command` is marked `failed` too, and it skips and moves nothing. An `item_repo` that names no repository is treated as an unreadable payload |
| A handler message contains a token | `SecretSet.Redact` replaces it with `***` before the message reaches `last_error`, the task reason or the log. The log gets the redacted text and never the exception object |
| The secrets file cannot be loaded | `ISecretStore.TryRead` reports it before the handler runs. `SecretSet.Empty.Redact` replaces every token of a known format in the message of the failure with `***` before the message reaches `last_error`, the task reason or the log, and the action fails with it and retries with the backoff of `OutboxRetryPolicy`, as for a handler failure that is no `EnvironmentException`. The fifth failure fails the action for good |
| The release of a git directory fails after the commit | the dispatcher logs it and returns `true`. The git directory stays on disk |

## Tests

| Class | What it covers |
|---|---|
| `OutboxKeysTests` | the key with and without a purpose, the refusal of a purpose that breaks the grammar by `OutboxPurpose.For`, the key of an issue, the key of an item with its repository in lower case, the unchanged key of every purpose builder and fixed purpose, and the marker text |
| `OutboxPayloadCodecTests` | the round trip of a push, a pull request, a comment and a remove labels payload, a fast forward push, a push without the flag read as `Force`, a stored `fastForwardOnly` read as its `PushMode`, an update pull request payload, a command of the kind `fix`, a silent close, a merge and a close of a pull request, an owner comment, a label change and a start of an issue with the configured spelling of their repository, both pull request payloads with their stored JSON, a pull request payload without `updateOnly` read as `OpenPullRequestPayload`, a tampered branch, a missing field, a `null` document, an unknown payload type, the refusal of the label `agent` in a label payload and in a label change and a NUL character in a comment body written as U+FFFD |
| `OutboxIssueActionsTests` | against `cade-postgres`. Issue actions are written once per key and run in `seq` order, task actions outside a lease need the expected state and follow the highest `seq`, concurrent writers never share a `seq`, an issue action completes without touching a task, and a failed issue action skips nothing else |
| `PostgresOutboxStoreTests` | against `cade-postgres` with the Postgres trait. A task write for a task that moved on returns `TaskMovedOn` with the current state and writes nothing, and a `post_command` that fails for good leaves the label action behind it `pending` and its task `delivering` |
| `ItemOutboxTests` | against `cade-postgres` with the Postgres trait. An action of an open item is written once, a stored key answers before the item is read, an item that is not open takes no action, a second action waits for the first and follows once that ended, a stored key with another payload is refused, and a claimed action carries its item and its wait |
| `ItemActionRunnerTests` | against `cade-postgres` with the Postgres trait. A late action is refused without its handler, the item is read again after a result and after a refusal, a retry reads nothing, an item that is gone leaves the copy, and a failed reading does not change the result |
| `CloseIssueSilentlyHandlerTests` | an open issue is closed without a comment, a second run changes nothing, and a pull request and a missing item are refused |
| `MergePullRequestHandlerTests` | a pull request of the account of the token is merged at the commit of the payload, also without a check, and once when the handler runs twice. It is refused when it was merged at another commit or closed, when another account opened it, when it is a draft, when its head or base branch is not that of the payload, while CADE holds its task, when its checks failed, run or cannot be read and when GitHub refuses the merge, and an issue and a missing item are refused |
| `ClosePullRequestHandlerTests` | an open pull request is closed, a second run changes nothing, and a merged pull request and one whose task CADE holds are refused |
| `OwnerCommentTextTests` | a plain text is ready and trimmed, and a text that reads as a command, a marker, an empty text and a long text are refused |
| `PostOwnerCommentHandlerTests` | a comment carries the text and the marker of its action, a second run after a close posts nothing, and a closed item and a text with a marker take no comment |
| `ChangeLabelsHandlerTests` | labels are added and removed in the spelling of the repository, a second run changes nothing, and an unknown label and a closed item are refused |
| `StartIssueHandlerTests` | an issue of the account of the token gets the label, one that has it is done, and an issue of another account, a pull request and a closed issue are refused |
| `EnumNamesTests` | the round trip and the spelling of the outbox type names |
| `OutboxDispatcherTests` | against `cade-postgres` with the Postgres trait. A pending action runs once and is marked done, a later action waits for the earlier one, the last action delivers the task and records the pull request and the pushed sha, an update-only completion that leaves a closed `merge_state` closed, a plain completion after a close that sets it back to `open`, an action of an older attempt that changes no column of the task, the git directory is released, a failure backs off, unreadable secrets back off without running the handler, the fifth failure fails the task and skips the rest, a missing handler and an unreadable payload fail at once, an error text and the log never hold a token, a crash after the GitHub call does not repeat the side effect, two dispatchers never run the same action, a cancelled dispatch counts no attempt, a refused action and a `StateChangedException` fail without a retry, a forced push that the remote rejects fails without a retry through the real handler, a `TransientException` backs off while the other three categories fail at once, a comment id is stored in the result, `Done`, `PullRequestOpened` and `CommentPosted` each complete the claim with their result document, the workspaces in use are those of `delivering` and `needs_human` tasks, an action of an item that waited too long goes through the runner and ends as refused, and a delivery continues a readable stored trace and still runs with a `traceparent` that cannot be read |
| `OutboxRetryPolicyTests` | the backoff of 10, 20, 40 and 80 seconds and no retry after the fifth failure |
| `PushBranchHandlerTests` | the handler pushes the commit of the payload to a bare remote, refuses a workspace outside the data root without pushing, lets the `PushRejectedException` of a push that is not a fast-forward through with the text of the ancestry check, and lets the `PushRejectedException` of a rejected force push through |
| `IssueActionHandlerTests` | the comment carries the key marker, a comment found by its marker is not posted again and returns the same id, a comment with the marker by another user does not count as posted, a body that holds a CADE marker is refused, a pull request target finds the open pull request, a gone pull request target throws `StateChangedException`, a token, an `sk-ant-` pattern and an oversized body hold the comment back, labels are added and removed, and a created issue starts with its marker, lists the number of its done dependency, carries the label `agent` and parses as a task with no problem although its goal quotes a `### Goal` line. An issue of a filed finding starts with its marker, carries only `agent:proposed`, parses as a task and holds the text, the path and the evidence of the finding quoted inside the fence, and its payload with the label kind `Start` is refused although it has an approving comment |
| `CommandMarkerTests` | a body without a marker comes back as it is, a command of the asked task and attempt loses the line of its marker, and a command of another attempt or task and a comment with the marker of CADE give `null` |
| `PostCommandHandlerTests` | a command that runs twice gives one comment with the marker of its key and the same id both times, and a text with a CADE marker or a token is refused without a comment |
| `WritableLabelTests` | `WritableLabel.Parse` refuses the label `agent` with `InvalidInputException` and the rule in the message and accepts `agent:proposed`, and a `CreateIssuePayload` with `IssueLabelKind.Start` and no approving comment throws `InvalidInputException` while one with `Proposed` does not |
| `CommentTextTests` | the fence is longer than any backtick run, short text gets three backticks, an inline code span is longer than any backtick run and is padded at a backtick, the fence lines stand alone, a cut keeps whole lines within the limit, and a cut is never longer than the limit for any limit up to 300 bytes |
| `PullRequestPublisherTests` | the first publish creates the pull request, a second publish with another body updates the body instead of creating one, the same body is not updated again, and one finder of `GitHubRepositoryHost` serves the publisher with the base of the draft and `IssueTargetResolver` with no base |
