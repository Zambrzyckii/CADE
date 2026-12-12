# Outbox

## Purpose

Everything that leaves CADE and cannot be taken back, such as a push or a pull request, is an outbox action. A step of
a task does not call GitHub. It describes the action, and a later part of the system writes the action in the same
transaction as the state change and runs it. A crash between the call and its record then runs the action again, and the
action is written so that a second run changes nothing. This page describes the types the actions are made of. At this
commit the task queue stores the actions in the transaction of a state change, see
[Task queue](task-queue.md#transitions-and-the-outbox), and no code runs them yet.

## How it works

### Action types

`OutboxActionType` in `src/Cade.Application/Outbox/OutboxActionType.cs` has four values.

| Type | Key name | What it does |
|---|---|---|
| `PushBranch` | `push_branch` | pushes the agent branch at one commit |
| `OpenPullRequest` | `open_pull_request` | opens the pull request of a task |
| `AddLabels` | `add_labels` | adds labels to an issue or a pull request |
| `PostComment` | `post_comment` | posts a comment on an issue or a pull request |

`OutboxActionTypeRules.KeyName` gives the key name, which is the spelling in an idempotency key. The database spelling
in `OutboxActionTypeNames` is the same text, and a test fails when the two differ.

### Payloads

Each type has a payload record in the same folder. A step creates a `NewOutboxAction` with the type, the payload and an
optional purpose. The payload is an `object` there, and the type says how to read it.

| Record | Fields |
|---|---|
| `PushBranchPayload` | `Repository`, `Workspace` (a `WorkspaceLocation`), `Branch`, `BaseCommit`, `Commit` |
| `OpenPullRequestPayload` | `Draft`, a `PullRequestDraft` with repository, head, base, title and body |
| `AddLabelsPayload` | `Repository`, `Target`, `Labels` |
| `PostCommentPayload` | `Repository`, `Target`, `Body` without the marker |

`IssueTarget` names where a label or a comment goes. `IssueTarget.Issue(number)` names an issue and
`IssueTarget.PullRequestFor(head)` names the open pull request of an agent branch, which the handler finds by its head.

The push payload holds the workspace location and the two commits, not a path to a working tree. The commit is fixed
when the action is written, so a repeated push sends the same commit, and nothing in the payload changes if the files
on disk do.

`OutboxPayloadCodec` in `src/Cade.Adapters.Postgres/` turns a payload into the JSON of the `payload` column and back.
It writes each payload through a private record of strings and numbers in camelCase, so the JSON holds the text of the
value objects. It reads the JSON back through `Parse` of each value object, so a payload edited by hand in the database
cannot bypass their rules, and a branch that does not start with `agent/` throws `InvalidInputException`. `Serialize`
throws `InvalidOperationException` that names the type for any object that is not one of the four payload records, and
`Deserialize` throws it for a `null` document or a document with a missing field.

### Idempotency keys

`OutboxKeys.For(taskId, attempt, type, purpose)` builds `task/<task id>/attempt/<attempt>/<key name>`, and adds
`/<purpose>` when a purpose is given. The purpose follows the rule of `TaskId`, lowercase words joined by `-`, and
anything else throws `ArgumentException`. The task id is the number of the task row and not the slug.

| Type | Example key |
|---|---|
| `PushBranch` | `task/42/attempt/1/push_branch` |
| `OpenPullRequest` | `task/42/attempt/1/open_pull_request` |
| `AddLabels` | `task/42/attempt/1/add_labels/gated` |
| `PostComment` | `task/42/attempt/2/post_comment/needs-human` |

The attempt is part of the key, so a retried task writes new actions and never collides with those of the earlier
attempt. A purpose tells apart two actions of one type in one attempt, such as two comments.

`OutboxMarker.ForKey(key)` returns `<!-- cade key=<key> -->`, and `OutboxMarker.Prefix` is the start of every CADE
marker. A comment carries it, so a handler can look the comment up by its key before it posts, because the GitHub REST
calls for a comment accept no idempotency key.

## Tests

| Class | What it covers |
|---|---|
| `OutboxKeysTests` | the key with and without a purpose, the refusal of an invalid purpose, and the marker text |
| `OutboxPayloadCodecTests` | the round trip of a push, a pull request and a comment payload, a tampered branch, a missing field, a `null` document and an unknown payload type |
| `NamesTests` | the round trip and the spelling of the outbox type names |
