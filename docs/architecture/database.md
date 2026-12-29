# Database

## Purpose

CADE keeps its tasks, runs, outbox actions and decisions in one Postgres database. The database is a compose service
next to the proxy, and the adapter project `Cade.Adapters.Postgres` is the only code that talks to it. This page
describes the service, the password file, the schema, the migrations and the test databases. At this commit the
migrator, the task queue, the repository lock, the run record store and the run evidence store use the database. The task queue reads and
writes `tasks` and `task_dependencies` and writes `outbox_actions`, see [Task queue](task-queue.md). The run record
store writes `runs`, see [Run records](run-records.md#runs-table), and the run evidence store adds to `runs.result`, see
[Result document](#result-document). `DeliverAsync` and `ProposeSplitAsync` of the task queue insert the rows of
`decisions` and the merge observer sets the decision of a `merge` row, see [Trust ladder](trust-ladder.md#shadow-decisions).
The issue ledger sets the decision of an `approve_split` row when the owner answers a split, see
[Task queue](task-queue.md#owner-commands).
The queries of the panel read `tasks`, `issues`, `runs`, `decisions`, `findings`, `jobs` and `outbox_actions` and never
write, see [Panel](panel.md). The span store writes `spans` and the span queries read it, see [`spans`](#spans). The statistics
queries read six tables and never write, see [What the Statistics page reads](#what-the-statistics-page-reads). The
command queries read `tasks`, `issues`, `outbox_actions` and `owner_commands` and never write, see
[What is read of commands](panel.md#what-is-read-of-commands). The repository copy store writes `repository_copies`,
`repository_labels` and `repository_items`, see [Repository copy](repository-copy.md). The repository copy queries read
those three tables with `issues`, `tasks`, `findings`, `decisions` and `outbox_actions` and never write, see
[The read port](repository-copy.md#the-read-port). The role settings store writes `role_settings` and `role_defaults`,
see [Role settings](role-settings.md). The start of the worker writes `role_defaults`, and the values of a run are read
from `role_settings` through `FindNewestAsync`. The panel reads both tables through `ListDefaultsAsync`,
`ListNewestAsync` and `ListChangesAsync`, see [Panel](panel.md#the-route-of-the-settings), and writes `role_settings`
through `RecordAsync`.
`PostgresOutboxStore` locks a row of `repository_items` when it stores an action of an item, see
[Outbox](outbox.md#actions-of-an-item).
The panel itself writes in four places alone, which are `IOutboxStore.EnqueueForTaskAsync`,
`IOutboxStore.EnqueueForItemAsync`, `ITaskQueue.StopAsync` and `IRoleSettingsStore.RecordAsync`, see
[Commands and the stop](panel.md#commands-and-the-stop), [Actions of an item](panel.md#actions-of-an-item) and
[The save of the settings](panel.md#the-save-of-the-settings).

## How it works

```mermaid
flowchart LR
    F["postgres.env"] --> C["docker compose"]
    F --> L["SecretsFileStore, keyed database"]
    C --> S["cade-postgres, 127.0.0.1:55432"]
    L --> D["PostgresDataSourceFactory"]
    D --> S
    M["PostgresSchemaMigrator"] --> D
```

### Service

`deploy/compose.yaml` defines `cade-postgres`, the image `postgres:17.11`, next to `cade-proxy`. Both services have
`restart: unless-stopped`, so Docker starts them again after a reboot or a crash.

| Item | Value |
|---|---|
| Database and user | `cade` and `cade` |
| Published port | `127.0.0.1:55432`, mapped to 5432 in the container. Nothing else is published |
| Network | `cade-db`, which is an ordinary bridge. It is not internal, because a published port needs a gateway |
| Data | the volume `cade-pgdata`, mounted at `/var/lib/postgresql/data` |
| Health check | `pg_isready -U cade -d cade` every 2 seconds, up to 15 tries |
| Labels | `cade.role` is `database`, `database-network` and `database-data` for the container, the network and the volume |

The database never joins a run network, so an agent in a sandbox has no route to it. `scripts/check-egress.sh` proves
this with its seventh row, see [Egress proxy](egress-proxy.md#tests). `docker compose -f deploy/compose.yaml up -d --wait`
returns when both services are healthy.

### Password file

The password lives in `~/.config/cade/postgres.env` (or `$XDG_CONFIG_HOME/cade/postgres.env`), one line
`POSTGRES_PASSWORD=<random>`, with mode 600. Compose passes the file to the container through `env_file`, and the
Postgres module reads the same file through a second `ISecretStore`. The file has the format of the secrets file, so
`SecretsFileParser` and `SecretsFileStore` apply the same rules to both, see
[Configuration](../operations/configuration.md#secrets-file).

The password is not part of the run's secrets. `AddFileStorage` registers the store for `postgres.env` as a keyed
service under `SecretStores.Postgres`, and `AddPostgres` registers the required key `POSTGRES_PASSWORD` under the same
key. The unkeyed store of the run keeps reading `secrets.env` with the two tokens, so the password never enters the
`SecretSet` of a run. That is deliberate. The agent never sees the database password, so scanning a commit for it would
find nothing and a redaction of the transcript would have nothing to hide.

`PostgresDataSourceFactory.Create` reads the connection string from `PostgresOptions`, sets the password from the
database secrets and builds the `NpgsqlDataSource`. It also sets `Dapper.DefaultTypeMap.MatchNamesWithUnderscores`, so
a column such as `base_branch` fills a property such as `BaseBranch`. The data source is a singleton that DI builds on
first use.

Every connection of the adapter is opened through `PostgresConnections.OpenAsync` in
`src/Cade.Adapters.Postgres/Connection/PostgresConnections.cs`. An `NpgsqlException` whose `IsTransient` is true, such as a
refused or timed-out connection or a server that takes no more connections, becomes a `TransientException` with
`No connection to the database could be opened: <message>` and the Npgsql exception inside. Every other failure, such as
a wrong password, passes unchanged.

### Schema

The schema is the file `src/Cade.Adapters.Postgres/Migrations/0001_initial.sql`, changed by thirteen migrations.
`0002_review_outcome.sql` adds `reviewed` to the `check` constraint `runs_outcome_check` of `runs.outcome`.
`0003_intake.sql` adds the tables `issues` and `owner_commands`, the columns `tasks.labels` and `tasks.state_since`,
and the actions of an issue and the type `remove_labels` in `outbox_actions`.
`0004_retried_at.sql` adds the column `tasks.retried_at`, the time of the last explicit retry, `/retry` of the owner or
`cade retry` of the operator. A closed pull request is started afresh only when it is later than `tasks.merge_changed_at`. The two sides come from the same clock for the owner's command, which is GitHub's. `merge_changed_at` falls back to the database's `now()` when GitHub reports no merge or close time.
`0005_names_and_outcomes.sql` adds `branch_moved` to `runs_outcome_check`, renames `runs.claude_version` to
`agent_version`, adds `runs.agent_cli` and changes `decisions` as the table below shows, see also [Migrations](#migrations).
`0006_stage_2_day.sql` adds the words of stage 2 to the checks of `tasks`, `runs`, `decisions`, `owner_commands` and
`outbox_actions`, the column `tasks.continuation_source`, the columns of a decision owned by a finding or carrying a
payload, the columns of an issue that CADE created, and the table `review_rounds`. The tables below show each change.
The stage 2 words that code can write at this commit are `epic` in `tasks.kind`, because `TaskSpec` accepts it and
`EnqueueAsync` stores the kind, `plan` in `runs.kind` and `planned` in `runs.outcome` for the plan run of an epic, `sweep` and
`triage` in `runs.kind` and `swept` and `triaged` in `runs.outcome` for the runs of a night, and
`approve_split` and `split` in `decisions` for the split it proposes, `approved` and `rejected` in `decisions` for the
owner's answer to it, `approve` and `reject` in `owner_commands`, `create_issue` in `outbox_actions` for the issues of
an approved split, for a proposed epic and for a filed finding, `close_issue` in `outbox_actions` for the issue of a finished epic, and `cade` in
`issues.created_by` for the issues CADE created, and `external_review` in `tasks.continuation_source` for an external
review round. The stage 2 columns that code writes are `decisions.payload`, `tasks.continuation_source`,
`issues.created_by`, `issues.approved_by_comment_id`, `issues.replaces_task_id`, `issues.finding_id` and
`decisions.finding_id`, and it writes the table `review_rounds`. `file_finding` and `file` in `decisions` are written for a
filed finding, and `accepted` and `rejected` for the owner's answer to it.
`0007_stage_2_night.sql` adds the tables `jobs` and `findings` and the columns `runs.job_id` and
`outbox_actions.finding_id`, makes `runs.task_id` and `runs.attempt` nullable, gives `decisions.finding_id` and
`issues.finding_id` their foreign keys and lets a `file_finding` decision carry a payload. `PostgresFindingStore` writes the
table `findings`, and with the verdicts of a triage also `outbox_actions.finding_id` and the `file_finding` decisions.
`PostgresJobLedger` writes the table `jobs`, and `PostgresRunRecordStore` writes `runs.job_id` for the run of a job.
`0008_outbox_traceparent.sql` adds the nullable column `outbox_actions.traceparent`, see
[Telemetry](telemetry.md#the-delivery-belongs-to-the-attempt).
`0009_spans.sql` adds the table [`spans`](#spans).
`0010_post_command.sql` adds the type `post_command` to `outbox_actions`, the action of a command of the owner, which the
panel writes.
`0011_agent_document.sql` adds the nullable column `runs.document`, how the document of the agent ended, see
[Run records](run-records.md#the-document-of-an-agent).
`0012_repository_copy.sql` adds the tables `repository_copies`, `repository_labels` and `repository_items`, see
[`repository_copies`](#repository_copies).
`0013_item_actions.sql` adds the columns `item_repo` and `item_number` to `outbox_actions`, which let an action belong to
an item of a watched repository, two unique indexes for such actions and six values of `type`, see
[`outbox_actions`](#outbox_actions).
`0014_role_settings.sql` adds the tables `role_settings` and `role_defaults`, see [`role_settings`](#role_settings).
Table and column names are snake_case. Every enumeration is a `text` column with a `check` constraint that lists its values. A column that a later
stage of CADE fills is named as such in the tables below.

#### `tasks`

One row per task, with its state, its lease and its pull request.

| Column | Meaning |
|---|---|
| `id` | The key |
| `source` | Where the task came from, `file` or `github_issue`. `EnqueueAsync` writes `github_issue` for a task made from an issue |
| `external_id` | The identifier of the task in its source. `(source, external_id)` is unique, so the same task enqueued twice is one row. For an issue it is `<owner>/<name>#<number>` with the repository in lowercase |
| `slug` | The unique short name, lowercase words joined by single hyphens |
| `kind` | `spec`, `feature`, `fix`, `chore` or `epic`, the values of the check `tasks_kind_check` |
| `parent_id` | The task this one belongs to, or null. It never points to the task itself |
| `repo` | The target repository as `<owner>/<name>` |
| `base_branch` | The branch the pull request targets |
| `title` | The title of the task |
| `spec` | The full text of the task |
| `status` | One of `queued`, `running`, `verifying`, `reviewing`, `fixing`, `gated`, `awaiting_decision`, `awaiting_answer`, `delivering`, `delivered`, `needs_human` and `closed`. A later stage uses `fixing`, `awaiting_decision` and `awaiting_answer` |
| `status_reason` | Why the task needs attention, or null |
| `priority` | A higher number is claimed first |
| `attempt` | How many times the task was claimed. It only grows, and idempotency keys use it |
| `max_attempt` | The highest attempt allowed, 3 for a new task |
| `lease_owner`, `lease_expires_at` | The worker that holds the task and when its lease ends. Both are set or both are null |
| `available_at` | The earliest time the task may be claimed |
| `pushed_sha` | The last commit pushed to the agent branch |
| `pull_request_number`, `pull_request_url` | The pull request of the task. Both are set or both are null |
| `merge_state` | `open`, `merged` or `closed`, or null before a pull request exists. The outbox sets `open` when it opens the pull request, and the merge observer sets `merged` or `closed` once, see [Task queue](task-queue.md#dependencies-and-merges) |
| `merged_sha` | The head commit GitHub reports at the merge. The merge observer sets it, and a closed pull request leaves it null |
| `merge_changed_at` | When the pull request was merged or closed, as GitHub reports it, or `now()` when GitHub reports none. The merge observer sets it |
| `labels` | The labels of the issue a task came from, a `text[]` that is empty for a file task. `EnqueueAsync` writes it when it creates the task |
| `state_since` | When `status` last changed, see [State since](#state-since) |
| `continuation_source` | Who asked for the continuation of an open pull request, `owner` or `external_review`, `owner` by default. `ContinuationSourceNames` in `src/Cade.Application/Queue/` names the values. `ApplyCommandAsync` of the issue ledger writes `owner` with a fix, a retry with text and a reject, and `RecordReviewRoundAsync` of the delivery ledger writes `external_review`. An answer, a retry without text, `RetryAsync`, a requeue and the reaper leave it. The claim reads it with the review round of the current pull request to choose the request, see [Task queue](task-queue.md#claim) |
| `retried_at` | When the task last left `needs_human` by an explicit retry. `RetryAsync` stamps it with the database time and a `/retry` command with `owner_commands.commented_at`, the time of the GitHub comment. Null when it never did. The claim compares it with `merge_changed_at`, which is GitHub's time of the close |
| `created_at`, `updated_at` | Row times, set by the database |

Three partial indexes select rows. `tasks_claimable` orders queued rows by priority and id, `tasks_leased` covers rows
with a lease by its end time, and `tasks_open_pull_requests` covers rows with an open pull request.

##### State since

`state_since` is set by the column default when a row is inserted. Every statement that assigns `status` also assigns
`state_since = now()`. There are thirteen of them, in twelve methods. In `PostgresTaskQueue` they are the claim, whose statement is
in `ClaimSql`, `TransitionAsync` (the statement that `DeliverAsync` runs too), `RequeueAsync`, `ReapAsync`, `RetryAsync` and
`StopAsync`, whose statement is in `StopSql`. In
`PostgresDeliveryLedger` they are `ParkBlockedTasksAsync` and `RecordReviewRoundAsync`, whose statement is in `ReviewRoundSql`,
and in `PostgresIssueLedger` they are `CloseAsync`, and `ApplyCommandAsync`, whose two statements are in `OwnerCommandSql`. In
`PostgresOutboxClaim` it is `CompleteAsync`, which delivers the task, and in `OutboxFailureSql` it is `FailForGoodAsync`, which
sends it to `needs_human`. `FailAsync` without a retry delay and the store that cannot read a payload both reach
`FailForGoodAsync`, so one assignment covers both paths. `RenewAsync` and the update of the finished task in
`RecordPullRequestStateAsync` change no status and keep the value.

There is no trigger. A trigger would set the column whatever statement ran, but the rule of this adapter is that the SQL
that changes a row stays in a raw string beside the method that runs it, so a reader sees the whole effect there.
The price is that a new statement that sets `status` must set `state_since` too. `StateSinceTests` drives nine of the
twelve to catch one that does not, and `IssueTaskQueueTests` checks the time that `CloseAsync` and `ApplyCommandAsync` set.
No test checks the one in `RecordReviewRoundAsync`.

#### `task_dependencies`

One row says that `task_id` waits for `depends_on_id`. The pair is the key, a task cannot depend on itself, and the
index `task_dependencies_target` finds the tasks that wait for a given one.

#### `issues`

One row per GitHub issue that CADE has seen, so that an action can belong to an issue before a task exists. `PostgresTaskQueue`,
`PostgresIssueLedger` and `PostgresOutboxClaim` write it. `EnqueueAsync` of the queue inserts the row of a new issue task, or sets `task_id` on a row
that has none, and `RecordIssueAsync` of the issue ledger inserts a row without a task. `CompleteAsync` of the outbox
claim inserts the row of an issue that a `create_issue` action opened, without a task, in the transaction that
completes the action. On a conflict it sets `created_by`, `approved_by_comment_id`, `replaces_task_id` and `finding_id` of a
row whose `created_by` is `owner` and leaves `task_id` as it is. All three write the repository in
lowercase, because GitHub repository names are case-insensitive,
and `IssueTasksAsync` compares in lowercase.

| Column | Meaning |
|---|---|
| `id` | The key |
| `repo`, `number` | The repository as `<owner>/<name>` and the issue number. `(repo, number)` is unique and `number` is above 0 |
| `task_id` | The task made from the issue, or null. It is unique, so a task belongs to at most one issue |
| `created_by` | Who wrote the issue, `owner` or `cade`, `owner` by default. The completion of a `create_issue` action writes `cade`, and every other writer takes the default |
| `approved_by_comment_id` | The id of the owner's comment that approved the issue CADE created, or null. The completion of a `create_issue` action writes the `ApprovedByCommentId` of its payload, the `/approve` comment for a child of a split and null for a proposed epic and a filed finding |
| `finding_id` | The finding the issue CADE created comes from, or null. The foreign key `issues_finding_fk` references `findings`. The completion of a `create_issue` action writes the `Finding` of its payload, which only a filed finding has |
| `replaces_task_id` | The task whose issue CADE created this issue to replace, or null. It references `tasks`. The completion of a `create_issue` action writes the `ReplacesTask` of its payload, which is the oversized task for a proposed epic and null for a child of a split and a filed finding. `IssueTasksAsync` reads it for `ProposedSplit` |
| `created_at` | Row time, set by the database |

The check `issues_created_by_check` holds two rules. `created_by` is `owner` or `cade`, and a row with `cade` names its
reason in at least one of `approved_by_comment_id`, `finding_id` and `replaces_task_id`. Every row written before
`0006_stage_2_day.sql` takes `owner` from the default, and so does every row that the queue and the issue ledger write.
An issue that a `create_issue` action opened ends with `cade` and the reason of its payload in either order of the two
writers. When the completion comes first, `EnqueueAsync` later only sets `task_id` on the existing row. When the issue
poller ingests the issue first, the enqueue writes the row with `owner`, and the completion then takes it over with its
own values and keeps `task_id`. The number came from CADE's own create or from its marker search by the token's user,
so the issue is CADE's, see [Intake](intake.md#issues-cade-creates).

#### `owner_commands`

One row per owner comment that was applied as a command, so that a comment acts at most once. `ApplyCommandAsync` writes it
in the transaction that applies the command, and the claim reads it to find the latest command of a task. The merge decision
reads whether the task has a `fix` row, see [Task queue](task-queue.md#dependencies-and-merges). `PostgresCommandQueries`
reads the rows of a task as the lines of the owner in its notes, see
[What is read of commands](panel.md#what-is-read-of-commands).

| Column | Meaning |
|---|---|
| `comment_id` | The id of the GitHub comment. It is the key |
| `task_id`, `attempt` | The task and the attempt the command was applied to |
| `command` | `answer`, `retry`, `fix`, `approve` or `reject`, the values of the check `owner_commands_command_check` |
| `argument` | The text of the command |
| `commented_at`, `applied_at` | When the owner wrote the comment and when CADE applied it |

The index `owner_commands_task` orders the commands of a task by `applied_at`.

#### `runs`

One row per run of the agent. The columns copy the fields of `record.json` with the same meaning, see
[Run records](run-records.md). `PostgresRunRecordStore` inserts the row after it saved `record.json`. The owner of the run
decides which columns it writes. For the run of a task it takes `task_id` from the `tasks` row and `attempt` from the
`RunIdentity` of the record, which is the attempt of the lease that the run was made under, and leaves `job_id` null. A
record without an attempt takes the `attempt` of the `tasks` row. For the run of a job it takes `job_id` from the `jobs`
row and leaves `task_id` and `attempt` null, see [Runs of a job](agent-run.md#runs-of-a-job). The row is written when the
run finalizes, so after a lost lease the task can be at a newer attempt while the row keeps the one that made the run.
`record.json` does not hold the attempt.

| Column | Meaning |
|---|---|
| `id` | The run id, the same text as `RunId` |
| `task_id`, `attempt` | The task and the attempt that made the run. Both are null for the run of a job |
| `job_id` | The job that made the run, or null for the run of a task. It references `jobs` |
| `kind` | `implement`, `review`, `fix`, `plan`, `sweep` or `triage`, the values of the check `runs_kind_check`. `RunKindNames` names all six. `RunningStage` makes a run of `plan` for an epic task, and the night loop makes those of `sweep` and `triage` |
| `base_branch`, `base_commit` | The branch and the commit the run started from. The commit is null when the failure came before the workspace existed |
| `repo_commit`, `repo_dirty`, `harness_tree`, `harness_dirty` | The version of CADE and of the harness |
| `agent_cli`, `agent_version`, `model`, `image_id`, `runtime` | The name of the agent CLI, `Claude Code` so far, and the versions of the parts that took part |
| `session_id`, `subtype`, `is_error`, `num_turns`, `total_cost_usd`, `exit_code` | The telemetry of the agent. Each is null when the agent never started or reported none |
| `tool_calls` | The number of tool calls in the transcript |
| `started_at`, `duration_ms` | When the run started and how long it took |
| `outcome` | `committed`, `no_changes`, `agent_failed`, `timed_out`, `orchestrator_error`, `secret_detected`, `cancelled`, `reviewed`, `branch_moved`, `planned`, `swept` or `triaged`. `RunOutcomeNames` writes every `RunOutcome`. A plan run that answered ends in `planned`. A sweep run that finished ends in `swept` and a triage run that answered in `triaged` |
| `error` | The error messages, or null |
| `record_path` | Where `record.json` is |
| `result` | A JSON document for a result that does not fit a column, null until something is stored. `PostgresRunEvidenceStore` writes it, see [Result document](#result-document) |
| `document` | `kept`, `text_too_large`, `not_text`, `linked`, `too_many_pictures`, `picture_too_large`, `not_a_picture`, `picture_holds_secret` or `not_stored`, the values of the check `runs_document_check`. `AgentDocumentOutcomeNames` writes every `AgentDocumentOutcome`. Null for a run without a document |

The check `runs_owner_check` needs exactly one of `task_id` and `job_id`, and `attempt` set when and only when `task_id`
is. The partial index `runs_job` finds the runs of a job.

##### Result document

`IRunEvidenceStore` in `src/Cade.Application/Ports/Runs/IRunEvidenceStore.cs` has six methods, and `PostgresRunEvidenceStore`
implements all of them. The five writers each run a single `update runs ... where id = @run`. The statement merges new keys
into `result` with `coalesce(result, '{}'::jsonb) || jsonb_build_object(...)`, so a second write keeps the keys of the
first. When no row has the id, the method throws `InvalidOperationException` with `No run <id> exists.`. The
timestamps come from the database's `now()`, never from the worker's clock. `VerifyingStage` calls `SaveVerificationAsync` on the head run,
`ReviewingStage` calls `SaveVerdictAsync` on the review run and `RunningStage` calls `SaveQuestionAsync` on the run whose
agent asked, each only after `RunService` returned that run. `RunningStage` calls `SaveSplitAsync` on the plan run of an
epic that ended in `planned` with a saved record, after it redacted the answer. `TriageRuns` calls
`SaveTriageAsync` on the triage run that ended in `triaged` with a saved record, also after it redacted the answer.

| Method | Keys it sets in `result` |
|---|---|
| `SaveVerificationAsync` | `verification`, the report of the verification ladder, and `verifiedAt`. `VerifyingStage` redacts the report before it calls this method, so `summary`, `details` and `fired` hold no loaded secret value and no token of a known format |
| `SaveVerdictAsync` | `verdict`, the review verdict, `commit`, the commit that was reviewed, and `recordedAt` |
| `SaveQuestionAsync` | `question`, the agent's question, and `askedAt` |
| `SaveSplitAsync` | `split`, the accepted split of a plan run, or `splitProblems`, the problem lines of a refused one, and `recordedAt` |
| `SaveTriageAsync` | `triage`, the verdicts of an accepted triage, or `triageProblems`, the problem lines of a refused one, and `recordedAt` |

`RunEvidenceCodec` in `src/Cade.Adapters.Postgres/Runs/Evidence/` writes the documents with `System.Text.Json` and camelCase
property names. An enumeration is written in lowercase snake_case, and a missing value is written as `null`. Its options
copy the shared `Json.Database`, see [Names and payloads](#names-and-payloads), so every string is written with each NUL
character replaced by U+FFFD, because `jsonb` rejects the escape `\u0000` with SQL state `22P05`. Check output and the
text of a reviewer can hold such a character, and it would otherwise fail the whole save.

| Document | Properties |
|---|---|
| `verification` | `verifierRun`, the id of the verifier run or `null`, `passed`, and `rungs`, a list of `rung`, `status`, `summary`, `details` and `fired`. `status` is `passed`, `failed`, `skipped` or `recorded` |
| `verdict` | `decision`, `approve` or `request_changes`, `reasons`, `recommendation`, `merge_as_is` or `needs_owner`, and `findings`, a list of `text` and `path`. `path` is `null` for a finding without a file |
| `split` | `children`, a list of `title`, `goal`, `acceptanceCriteria`, `kind`, `area`, `outOfScope` and `dependsOn`. `kind` is `spec`, `feature`, `fix` or `chore`, `area` and `outOfScope` are `null` when the planner left them out, and `dependsOn` is a list of 1-based positions |
| `splitProblems` | a list of the problem lines of the refused split |
| `triage` | a list with one item per finding, each with `finding`, `verdict`, `reason`, `issue`, `duplicateOfFinding` and `duplicateOfIssue`. `verdict` is `file`, `reject` or `duplicate`. `issue` holds `title`, `goal`, `acceptanceCriteria`, `kind`, `area` and `outOfScope` for a `file` and is `null` otherwise. A `duplicate` sets one of the last two properties of the item |
| `triageProblems` | a list of the problem lines of the refused triage |

The values of `decision` and `recommendation` are the spellings of `decisions.proposal`.

`ReadAttemptAsync(task, attempt)`, with the `TaskKey` of the task, reads the evidence of one attempt for the failure report of the issue poller, see
[Intake](intake.md#failure-reports). One select returns every run of the task with that attempt in the order of
`started_at` and then `id`, with `result->'verification'`, `result->'verdict'`, `result->>'question'`, `result->'split'` and
`result->'splitProblems'` of each. The
method takes the last run that holds each key, so the evidence of a fix run wins over the one of the implement run. It
returns the ids of all those runs, read with `RunEvidenceCodec.ReadRunId` through `RunId.Parse`.
`RunEvidenceCodec.ReadVerification`, `ReadVerdict`, `ReadSplit` and `ReadSplitProblems` read the documents with the id
of the run that holds each. `ReadVerdict` builds the verdict with `ReviewVerdict.TryCreate` and turns its problem into the
reason, and `ReadSplit` builds the split with `TaskTitle.Parse` and `SplitProposal.TryCreate` and turns the first problem
into the reason. An id or a
document that is not valid throws `StoredDataException` with the table `runs`, that run id as the key and the reason,
for example
`The runs row <run id> cannot be read, its verdict is invalid: <message>.` A key that no run of the attempt holds reads
as `null`. A task or an attempt without runs gives empty evidence.

#### `outbox_actions`

The actions that leave CADE, such as a push or a pull request. The table is built so that an action can be written in the same transaction as the state change that needs it.

| Column | Meaning |
|---|---|
| `id` | The key |
| `task_id`, `attempt` | The task and the attempt that wrote the action. Both are null for the action of an issue, of a finding or of an item |
| `issue_id` | The `issues` row of an action that belongs to an issue, else null |
| `finding_id` | The `findings` row of an action that belongs to a finding, else null. `ApplyTriageAsync` writes it for the issue of a filed finding |
| `item_repo`, `item_number` | The repository in lower case and the number of the item that an action belongs to, else null. They have no foreign key, because a full reading may remove the row of an item while an old action of it stays as a record. `EnqueueForItemAsync` writes them |
| `seq` | The order of the actions of a task, of an issue, of a finding or of an item. `(task_id, seq)` is unique, and so are `(issue_id, seq)` where `issue_id` is set, `(finding_id, seq)` where `finding_id` is set and `(item_repo, item_number, seq)` where `item_repo` is set |
| `type` | `push_branch`, `open_pull_request`, `add_labels`, `remove_labels`, `post_comment`, `create_issue`, `close_issue`, `post_command`, `close_issue_silently`, `merge_pull_request`, `close_pull_request`, `post_owner_comment`, `change_labels` or `start_issue`. The pipeline writes the first five, and `create_issue` for the proposed epic of an oversized issue task. The issue poller and the merge observer write the label and comment types. The issue ledger writes `create_issue` for the children of an approved split, and the finding store for a filed finding. The merge observer writes `close_issue` for an epic whose children are all merged. The panel writes `post_command` for a command of the owner, and `close_issue_silently`, `merge_pull_request`, `close_pull_request`, `post_owner_comment`, `change_labels` and `start_issue` for an [action of the owner on an item](panel.md#actions-of-an-item) |
| `idempotency_key` | Unique, so an action cannot be written twice |
| `payload` | The arguments of the action as JSON |
| `status` | `pending`, `done`, `failed` or `skipped`, the values of the check `outbox_actions_status_check`. The adapter names them in `OutboxStatusNames`. A failure for good skips the pending actions of its attempt, see [Outbox](outbox.md#retries-and-failure), and an applied stop skips the waiting commands of its attempt, see [Task queue](task-queue.md#stop) |
| `attempts`, `max_attempts` | How many times the action ran and how many times it may run, 5 for a new action |
| `available_at` | The earliest time the action may run again |
| `last_error` | The message of the last failure, or null |
| `result` | What the action returned, as JSON |
| `traceparent` | The id of the span that was current when the action was written, in the W3C format, or null. `OutboxDispatcher` uses it for the `delivery` span only. It has no `check` constraint |
| `created_at`, `updated_at` | Row times, set by the database |

The `check` constraint `outbox_actions_owner_check` needs exactly one of `task_id`, `issue_id`, `finding_id` and
`item_repo`, `attempt` set when and only when `task_id` is, and `item_number` set when and only when `item_repo` is. The type list is the constraint `outbox_actions_type_check`.

The unique partial index `outbox_actions_item_pending` on `(item_repo, item_number)` covers the pending rows of an item,
so one action of an item waits at a time.

The partial index `outbox_pending` orders pending actions by `available_at` and `id`. `PostgresOutboxStore` claims a pending
action with `for update skip locked`, see [Outbox](outbox.md#dispatcher).

`PostgresCommandQueries` in `src/Cade.Adapters.Postgres/Panel/Commands/` reads the table behind the port
`ICommandQueries`, see [What is read of commands](panel.md#what-is-read-of-commands). One read takes for each task the
newest `post_command` row of its attempt and its waiting period. One takes the payload of one `post_command` row by its
idempotency key. One takes the `done` `post_comment` rows of a task and of its issue.

#### `decisions`

The owner's decisions, kept so that CADE's proposal can be compared with what the owner did.

| Column | Meaning |
|---|---|
| `id` | The key |
| `task_id`, `finding_id` | The task or the finding the decision is about. The check `decisions_owner_check` needs exactly one of them. The foreign key `decisions_finding_fk` of `finding_id` references `findings` |
| `action` | `merge`, `approve_split` or `file_finding`, the values of the check `decisions_action_check`. The adapter names all three in `DecisionNames`. A `merge` and an `approve_split` belong to a task and a `file_finding` to a finding |
| `category` | The class of change the decision is about |
| `proposal`, `proposal_run_id`, `proposed_at` | CADE's proposal and the run that made it and when. The check `decisions_proposal_check` allows `merge_as_is`, `needs_owner` or null for `merge`, `split` for `approve_split` and `file` for `file_finding`. For `merge` the proposal is `merge_as_is` or `needs_owner`, the review run that made it and when. `DeliverAsync` inserts all three with the row, in the transaction that moves the task from `gated` to `delivering`, and `proposed_at` is `result->>'recordedAt'` of the review run, not the time of the delivery. A task has one open `merge` row. A later delivery rewrites it when its attempt makes a proposal, and leaves it when the attempt continues a pull request on the owner's request. For `approve_split` the proposal is `split` and the run is the plan run. `ProposeSplitAsync` inserts all three with the row, in the transaction that moves the task from `running` to `awaiting_decision`, with `proposed_at` from `result->>'recordedAt'` of the plan run, and replaces an open `approve_split` row of the task. For `file_finding` the proposal is `file` and the run is the triage run. `ApplyTriageAsync` inserts all three with the row, in the transaction that stores the verdict of the finding, with `proposed_at` from `result->>'recordedAt'` of the triage run. `proposal` and `proposed_at` are set together |
| `decision`, `decided_at` | The owner's result and when. The check `decisions_decision_check` allows null, `merged_as_is`, `merged_after_changes` or `closed` for `merge`, `approved` or `rejected` for `approve_split`, and `accepted` or `rejected` for `file_finding`. `MergeDecisionNames` in `src/Cade.Domain/Repositories/PullRequests/` names those of a `merge`, and `DecisionNames` in the adapter names the others. Set together. A decision never comes before its proposal. The merge observer sets both on every `merge` decision of the task whose `decision` is null, when the pull request of the task is merged or closed. A merge is `merged_as_is` when the merged head equals `reviewed_sha` and the task has no `fix` row in `owner_commands`, and `merged_after_changes` otherwise, see [Task queue](task-queue.md#dependencies-and-merges). `ApplyCommandAsync` of the issue ledger sets both on the open `approve_split` decision of the task, `approved` for `/approve` and `rejected` for `/reject`, see [Task queue](task-queue.md#owner-commands). `AcceptFindingAsync` and `RejectFindingAsync` of the issue ledger set both on the open `file_finding` decision of a finding, `accepted` when its issue carries `agent`, which the owner adds on GitHub or with "Make it a task" in the panel, and `rejected` when the issue is closed or gone, also by "Reject the finding", see [Intake](intake.md#filed-issues-and-the-owners-verdict) |
| `created_at` | Row time, set by the database |
| `payload` | A JSON document of the proposal, or null. The check `decisions_payload_check` allows it only for `approve_split` and `file_finding`. `ProposeSplitAsync` writes the split there with `RunEvidenceCodec.Serialize`, the same document as `result.split` of the plan run, see [Result document](#result-document). `ApplyTriageAsync` writes the issue of the triage there, the same object as `issue` of that finding in `result.triage` |
| `reviewed_sha` | The commit the review run of the proposal reviewed, or null. The check `decisions_reviewed_sha_check` allows it only for `merge`. `0005_names_and_outcomes.sql` fills it for each open decision from `result->>'commit'` of its proposal run and leaves it null for a decided row. `DeliverAsync` writes it with the proposal from `result->>'commit'` of the review run, and the merge observer compares it with the merged head |

The unique partial index `decisions_open` on `(task_id, action)` covers rows whose `decision` is null, so a task has at most one open decision of each action.
A unique index treats nulls as distinct, so it never compares two rows owned by findings. The unique partial index
`decisions_open_finding` on `(finding_id, action)` covers the open rows of a finding, so a finding has at most one open
decision of each action.

#### `review_rounds`

One row per task and pull request whose window for external review was read. `RecordReviewRoundAsync` of the delivery
ledger writes it, whether or not the window held a text, and writes none while a fix of the page waits.
`ClosedReviewWindowsAsync` leaves out a task that has a row for its pull request, so each pull request gets one round at
most. The claim reads `request`, see [Task queue](task-queue.md#review-rounds).

| Column | Meaning |
|---|---|
| `id` | The key |
| `task_id`, `pull_request_number` | The task and its pull request. The pair is unique and the number is above 0. `task_id` references `tasks` |
| `window_closed_at` | The end of the window, `state_since` of the delivery plus `Cade:Delivery:ExternalReviewWindowMinutes`. It is not the time the window was read |
| `started` | Whether the round started a continuation. It is false when the window held no text and when the task had moved on before the round was recorded |
| `reviewer_ids` | The numeric account ids of the reviewers whose text counted, each once, a `bigint[]` |
| `texts` | The texts that counted, by time, as a JSON list that `ReviewTextCodec` in `src/Cade.Adapters.Postgres/Delivery/ExternalReview/` writes. Each has `source` (`comment`, `review` or `review_comment`), `id`, `authorId`, `authorLogin`, `at` and `body`. No code reads it |
| `request` | The brief of the continuation, which `FixBriefs.ForExternalReview` built, or an empty text when no text counted |
| `created_at` | Row time, set by the database |

#### `jobs`

One row per repository and night, for work that no task owns. `IJobLedger` in `src/Cade.Application/Ports/Night/IJobLedger.cs`
has eight methods, and `PostgresJobLedger` in `src/Cade.Adapters.Postgres/Night/` implements them. `NightRuns` calls the two
for a run and `NightLoop` the others, see [Worker](worker.md#night-loop).

| Method | What it writes or reads |
|---|---|
| `EndInterruptedAsync` | `outcome` `failed`, `reason` and `finished_at` of every row without an outcome, whatever its night, at the start of each tick. It returns the repository and the night of each |
| `OpenAsync` | inserts the row with `kind`, `repo`, `night`, `window_start` and `window_end` before anything else of the night happens. When the pair of `repo` and `night` has a row, it changes nothing and returns null |
| `RecordGateAsync` | `gate`, once the self-start gate was checked |
| `RecordRunStartAsync` | adds 1 to `runs_started` and the budget of the values that `NightRuns` hands to the run to `cost_usd`, right before the run |
| `RecordRunCostAsync` | replaces that budget in `cost_usd` with the cost of the run, after a run that reported one or did not start |
| `RecordProgressAsync` | `progress` and `findings_waiting`, after every sweep and after a triage that ended as it should. A sweep that did not end as it should leaves `progress` at `none`. A number that could not be read leaves `findings_waiting` as it is |
| `FinishAsync` | `outcome`, `reason` and `finished_at`. It keeps `progress` |
| `NightTotalsAsync` | reads the sums of `runs_started` and `cost_usd` over every job of one night, whatever its repository |

The updates change only a row without an outcome, so an outcome is written once. Those of one job throw
`InvalidOperationException` when there is no such row. `FinishAsync` removes a NUL character from `reason`.

| Column | Meaning |
|---|---|
| `id` | The key, `JobKey` in `src/Cade.Domain/Jobs/JobKey.cs` |
| `kind` | `night`, the only value of the check `jobs_kind_check` |
| `repo`, `night` | The repository as `<owner>/<name>` in lowercase and the local date on which the window starts. The pair is unique |
| `window_start`, `window_end` | The window of the night |
| `gate` | The check of the self-start gate as a JSON document with `open`, `count`, `mergedAsIs`, `share` and `rule`, or null when the night ended before the check. `JobCodec` writes it and no code reads it |
| `outcome` | How the job ended, `done`, `gate_closed`, `preflight_failed`, `no_sweep_skill`, `cap_reached`, `window_ended` or `failed`, or null before it ended. `JobOutcomeNames` names the values |
| `progress` | How far the night got, `none`, `swept` or `triaged`, `none` by default. `JobProgressNames` names the values |
| `reason` | Why the job ended as it did, or null |
| `findings_waiting` | How many findings of the repository wait for a verdict, 0 by default. After the sweep it is the number of all untriaged findings, which stays when no triage follows or the triage fails. A triage that ended as it should replaces it with the number that it left out |
| `runs_started` | How many runs the job started, 0 by default and never negative. It counts a run that left no `runs` row too |
| `cost_usd` | What those runs cost in US dollars, 0 by default and never negative. A run that is up or reported no cost counts with its budget, so the sum can be above that of `runs.total_cost_usd` |
| `created_at`, `finished_at` | When the row was written, set by the database, and when the job ended, or null |

##### IJobLedger

`EndInterruptedAsync` keeps the progress and the cost of every job it ends.

#### `findings`

One row per finding, a problem in a repository that a run reported. `IFindingStore` in
`src/Cade.Application/Ports/Night/IFindingStore.cs` has five methods, and `PostgresFindingStore` in
`src/Cade.Adapters.Postgres/Findings/` implements them. `RecordAsync` inserts a list of `NewFinding` values in one transaction, in the
order of the list, and returns their keys. Every row starts untriaged, and an empty list writes nothing. `ReviewingStage`
records the findings of each redacted verdict, see [Task pipeline](task-pipeline.md#verifying-reviewing-and-fixing).
`SweepRuns` records the findings of each sweep, see [Worker](worker.md#night-loop).

Three methods read the findings of one repository for a triage, see [Agent run](agent-run.md#triage-runs). `TriageRuns`
calls them.

| Method | What it returns |
|---|---|
| `UntriagedAsync(repository, take)` | the untriaged findings of every source, as `FindingSummary`, the oldest first |
| `UntriagedCountAsync(repository)` | the number of all untriaged findings, those that `take` cuts off included |
| `TriagedSinceAsync(repository, since, take)` | the findings with a `triaged_at` at or after `since`, as `JudgedFinding` with the verdict and its reason, the last triaged first |

`ApplyTriageAsync(job, triageRun, findings)` writes the verdicts of one triage in one transaction. `FindingFiling` in
`src/Cade.Application/Night/Triage/FindingFiling.cs` calls it with one `TriagedFinding` for each finding, after
`TriageRuns` saved the answer.

1. It checks that the triage run belongs to the job and holds `result.triage` and `recordedAt`. Otherwise it throws
   `InvalidOperationException` `Triage run <run id> of job <job> has no recorded verdicts.`
2. It sets the verdict, the reason, the run, the reference of a duplicate and `triaged_at` of each finding, with
   `verdict is null` in the `where` clause. A finding that does not match throws `InvalidOperationException`
   `Finding <id> does not exist or already has a verdict.` and rolls everything back, so a finding is judged and filed at
   most once. The findings are updated in the order of their keys, so two triages at the same time cannot deadlock.
3. For a finding to file it inserts the open `file_finding` decision and the `create_issue` action of the finding, see
   [Outbox](outbox.md#actions-of-a-finding).

It returns the number of filed findings. A `TriagedFinding.Filed` always holds its action, and `TriagedFinding.NotFiled`
refuses a `file` verdict with `ArgumentException`, so no finding is stored as filed without its issue.

A stored `source` or `verdict` that no name fits throws `StoredDataException` with the table `findings` and the key.

`NewFinding` in `src/Cade.Domain/Findings/NewFinding.cs` has two cases, and the case decides the source and the owner.

| Case | `source` | Owner | `evidence`, `category` |
|---|---|---|---|
| `FromReviewer` | `reviewer` | `task_id` | null, because a review finding has neither |
| `FromSweep` | `sweep` | `job_id` | what the sweep wrote, or null |

| Column | Meaning |
|---|---|
| `id` | The key, `FindingKey` in `src/Cade.Domain/Findings/FindingKey.cs` |
| `source` | Who reported it, `reviewer` or `sweep`. `FindingSourceNames` names the values |
| `run_id` | The run that reported it |
| `task_id`, `job_id` | The task or the job of that run. The check `findings_owner_check` needs exactly one of them |
| `repo` | The repository as `<owner>/<name>` in lower case |
| `text`, `path`, `evidence`, `category` | What was found, where, what shows it and its class. Only `text` is required. A NUL character in the first three, which `text` columns refuse, is stored as U+FFFD |
| `verdict` | `file`, `reject` or `duplicate`, the values of the check `findings_verdict_word_check`, or null for an untriaged finding. `FindingVerdictNames` names the values |
| `verdict_reason`, `triaged_at` | Why the verdict was given and when. Both are set when and only when `verdict` is. A NUL character in the reason is stored as U+FFFD |
| `verdict_run_id` | The run that gave the verdict, or null. It is apart from `run_id`, and no check ties it to `verdict` |
| `duplicate_of_finding_id`, `duplicate_of_issue` | The finding or the issue number that a `duplicate` repeats. The issue number is above 0 |
| `issue_id` | The `issues` row of the issue that was filed for the finding, or null. The completion of the `create_issue` action of the finding sets it, so a `file` verdict has none before that |
| `created_at` | Row time, set by the database |

The check `findings_verdict_check` ties the verdict to its columns, and no part of it evaluates to null. `verdict`,
`verdict_reason` and `triaged_at` are all null or all set. A `duplicate` has exactly one of its two references, and every
other row, an untriaged one included, has none. A finding is never a duplicate of itself.
`issue_id` is set only on a `file` verdict.

The partial index `findings_untriaged` orders the untriaged findings of a repository by `created_at`, and
`findings_repo_created` does so for all of them.

#### `spans`

One row per finished span that the worker stored, see [Telemetry](telemetry.md#where-a-span-goes). `ISpanStore` in
`src/Cade.Application/Ports/ISpanStore.cs` has the one method `StoreAsync`, and `PostgresSpanStore` in
`src/Cade.Adapters.Postgres/Telemetry/` implements it. It inserts a batch with one statement. `PostgresSpanQueries` in
`src/Cade.Adapters.Postgres/Panel/Timelines/` reads whole traces behind the port `ISpanQueries`, see
[Reading spans](telemetry.md#reading-spans). The panel calls it for [the timeline](panel.md#the-timeline).

| Column | Meaning |
|---|---|
| `trace_id`, `span_id` | The ids of the span as lowercase hexadecimal text. The pair is the key, and an insert of a pair that exists changes nothing |
| `parent_span_id` | The id of the parent span, or null for a span without a parent |
| `name` | The name of the span, such as `stage running` |
| `started_at` | When the span started |
| `duration_ms` | How long it took in whole milliseconds, never negative |
| `failed` | True for a span with the status `Error` |
| `attributes` | The attributes as one JSON object. A text attribute is a string and a number attribute is a number |
| `events` | The events of the span as a JSON array of objects with `name` and `at`, empty for most spans |

The index `spans_started` orders the rows by `started_at`. `spans_run`, `spans_task` and `spans_night` are partial indexes
on one attribute each, which are `cade.run.id`, `cade.task.id` and `cade.night`, so a row without the attribute has no
entry in that index.

With `Cade:Spans:RetentionDays` above 0, the first batch of a UTC day and the first batch after a start delete the rows
whose `started_at` is older than the kept days, in the transaction of that batch. Nothing else deletes a row, so the rows
stay when the days are set back to 0.

`SpanJson.Read` in `src/Cade.Adapters.Postgres/Telemetry/SpanJson.cs` turns a row back into a `SpanRecord`. An attribute
that is neither a string nor a number, and a document that is JSON `null` or has another shape, throw
`StoredDataException` with the table `spans` and both ids.

#### `repository_copies`

One row per repository that has a copy. `PostgresRepositoryCopyStore` writes this table and the two below, and
`PostgresRepositoryCopyQueries` reads all three, see [Repository copy](repository-copy.md). No check ties two of its
columns together.

| Column | Meaning |
|---|---|
| `repo` | The repository as `<owner>/<name>` in lower case. It is the key |
| `repository` | The repository as the last reading or failure spelled it |
| `base_branch` | The base branch that the last reading or failure named |
| `owner_id`, `owner_login` | The account of the owner that the last reading or failure named |
| `read_at` | When the last reading started, or null when the repository was never read |
| `full_read_at` | When the last full reading started, or null |
| `failed_at`, `failure` | When a reading failed and why. A later reading clears both |

#### `repository_labels`

One row per label of a repository.

| Column | Meaning |
|---|---|
| `repo` | The repository. It references `repository_copies`, and the row goes with it |
| `name` | The name of the label. The pair of `repo` and `name` is the key |

#### `repository_items`

One row per issue or pull request of a repository.

| Column | Meaning |
|---|---|
| `repo`, `number` | The repository and the number of the item. The pair is the key. `repo` references `repository_copies`, and the row goes with it |
| `kind` | `issue` or `pull_request` |
| `state` | `open`, `closed` or `merged` |
| `title`, `body` | The title and the text, without NUL characters |
| `author_id`, `author_login` | The account that opened the item |
| `labels` | The names of its labels, a `text[]` |
| `created_at`, `changed_at`, `closed_at` | The times that the repository host reported. `closed_at` is null when it reported none |
| `head_sha`, `head_branch`, `base_branch`, `draft` | The detail of a pull request. All are null for an issue and for a pull request that was never read with its detail |
| `checks` | `none`, `running`, `passed` or `failed`, or null when the checks were never read or could not be read |
| `checks_sha`, `checks_read_at` | The commit that the checks were read for and when |
| `read_at` | When the item was last read |

The index `repository_items_list` orders the items by `repo`, `kind`, `state` and `number`, the highest number first.

#### `role_settings`

One row per change of the settings of an agent role. `PostgresRoleSettingsStore` writes this table and the one below,
see [Role settings](role-settings.md). The rows of this table come from the
[save of the settings](panel.md#the-save-of-the-settings) in the panel. The table only grows, and the row of a role with
the highest `id` is its newest. No check of the table compares a value with the rule of
[Role settings](role-settings.md#the-rule).

| Column | Meaning |
|---|---|
| `id` | A generated number. It is the key |
| `role` | `writer`, `reviewer`, `planner`, `sweep` or `triage` |
| `model`, `effort` | The model and the effort level |
| `max_turns` | The turns of a run at most |
| `max_budget_usd` | The budget of a run in US dollars, a `numeric(18, 6)` |
| `timeout_seconds` | The time limit of a run in seconds |
| `changed_at` | The time of the database when the row was written |

The index `role_settings_newest` orders the rows by `role` and `id`, the highest id first.

#### `role_defaults`

At most one row per role, for the values that the role has without a change. The worker writes the row of each of the
five roles at every start, see [Role settings](role-settings.md#the-start-of-the-worker).

| Column | Meaning |
|---|---|
| `role` | The role, with the same words as in `role_settings`. It is the key |
| `model`, `effort`, `max_turns`, `max_budget_usd`, `timeout_seconds` | The five values, as in `role_settings` |
| `recorded_at` | The time of the database when the row was last written |

### What the Statistics page reads

`IStatisticsQueries` in `src/Cade.Application/Ports/Panel/IStatisticsQueries.cs` has the one method `ReadAsync`, and
`PostgresStatisticsQueries` in `src/Cade.Adapters.Postgres/Panel/Statistics/` implements it. It runs the six statements
of `StatisticsSql` in one `REPEATABLE READ` transaction and writes nothing. The panel sums the facts, see
[The Statistics page](panel.md#the-statistics-page).

| Facts of `StatisticsFacts` | Read from | The time that must be at or after `since` |
|---|---|---|
| `Runs` | `runs` | `started_at` of the run |
| `Opened` | `outbox_actions` and `tasks` | the opening of the pull request |
| `Answers` | `owner_commands` and `runs` | `commented_at` of the answer |
| `Decisions` | `decisions` | `decided_at` |
| `Decided` | `decisions` and `outbox_actions` | none, they are the last twenty of all time |
| `Stages` | `spans` | `started_at` of the span |

Every time of a fact is in UTC. `result.verifiedAt` and `result.askedAt` of a run are written with the offset of a
database session, and `StoredValues.StoredTime` turns them into UTC. A run with an unknown kind or outcome and a merge
with an unknown decision throw `StoredDataException`.

A check is part of the fact of its run, so `since` bounds the start of the run and not `verifiedAt`. It comes from
`result.verification.passed` and `result.verifiedAt`. A run without a report has no check. A report without
`verifiedAt` throws `StoredDataException` with the table `runs` and the run id.

An opened pull request is one fact for each pair of task and number that a `done` `open_pull_request` action holds
in `result.pullRequest`. That type of action also updates a pull request, and an action meant to open one can reuse an
open one, so the opening is the earliest `updated_at` of the pair. That time is when the delivery of the action began,
because `updated_at` is `now()` of the transaction that the claim opened before GitHub was called.

An answer is a row of `owner_commands` with the command `answer`. Its question is that of the newest run of the same
task and attempt that has `result.question`. The wait runs from `result.askedAt` of that run, a time of the database, to
`commented_at`, a time of GitHub. An answer is left out when no run holds its question, when the question has no
`askedAt` and when `askedAt` is later than the comment.

A decision is a wait when its action is `merge` or `approve_split`, it has a `proposed_at` and it was decided. The
wait runs from `proposed_at` to `decided_at`. The filing of a finding is no wait.

A decided pull request is a decided `merge` row, the newest first. Its number is that of the newest `done`
`open_pull_request` action of the task at or before `decided_at`, because `tasks.pull_request_number` holds only the
newest pull request of a task. A row without such an action is left out.

A stage is a span with the attribute `cade.task.state` whose name `SpanKinds` reads as a stage with the word of a
task state. Every other such span is skipped without an error, such as the `attempt` span or a stage of a newer worker
with a word that this code does not know. Only stored spans count, see [`spans`](#spans).

### Migrations

A migration is a `.sql` file in `src/Cade.Adapters.Postgres/Migrations/` that the project embeds as a resource. The
name is the number and a word, for example `0001_initial.sql`. `PostgresSchemaMigrator` implements `ISchemaMigrator`,
and its `MigrateAsync` works in one transaction.

1. It takes the advisory lock `pg_advisory_xact_lock(7036915)`. A second caller waits here, so two processes never apply
   the same migration.
2. It creates `schema_migrations` (the name and the time of each applied migration) when it is missing.
3. It reads the names already applied, runs every other embedded file in ordinal name order and inserts its name.
4. It commits, logs each name it applied and returns the names. A database that is up to date gets an empty list.

A migration that fails rolls the whole transaction back. A migration that was applied is never edited, a change is a new
file with the next number.

`0005_names_and_outcomes.sql` starts with three guards that raise before it changes anything. They refuse a `decisions`
row with an action other than `merge`, a row with a value in `outcome`, `outcome_at` or `outcome_reason`, and two open
decisions of one task and action. When a guard raises, the transaction rolls back and the database stays at
`0004_retried_at.sql`. `cade worker`, `cade enqueue` and `cade retry` each migrate before they touch the queue, so the
command prints the Postgres error on stderr, which holds the guard's message, for example
`migration 0005: decisions holds an action other than merge`. It also logs the error through `CommandFailed` and exits
with code 3.

`0006_stage_2_day.sql` starts with one guard. It refuses a `decisions` row with an action other than `merge`, with the
message `migration 0006: decisions holds an action other than merge`, and the database stays at
`0005_names_and_outcomes.sql`. Every existing `decisions` row then passes the new checks, because it has the action
`merge`, a task and no payload. Every existing `issues` row passes `issues_created_by_check`, because it takes
`created_by` `owner` from the default, and that includes a row without a task that the issue poller recorded.

`0007_stage_2_night.sql` starts with two guards. They refuse a database whose current schema already has a
table `findings` or `jobs`, with the message `migration 0007 expects no findings or jobs table`, and a `runs` row without a task, with the message
`migration 0007 expects every run to have a task`. The database then stays at `0006_stage_2_day.sql`. Every existing row
passes the new checks. A `runs` row has a task and an attempt, an `outbox_actions` row has a task or an issue, and the
wider payload check accepts every payload the old one did. The two foreign keys accept only null in an existing row,
because `findings` starts empty. No code before this migration writes a `finding_id`.

`0008_outbox_traceparent.sql` has no guard. It adds one nullable column without a default, so the existing rows hold
null and no constraint changes.

`0009_spans.sql` has no guard. It creates the table `spans` with its indexes and changes no other table.

`0010_post_command.sql` has no guard. It replaces `outbox_actions_type_check` with a check that also accepts
`post_command`, so every existing row passes it.

`0011_agent_document.sql` has no guard. It adds one nullable column without a default and its check
`runs_document_check`, so every existing row holds null and passes it.

`0012_repository_copy.sql` has no guard. It creates three tables and one index and changes no other table.

`0013_item_actions.sql` has no guard. It adds two nullable columns without a default, replaces
`outbox_actions_owner_check` and `outbox_actions_type_check` with checks that accept every existing row, and creates two
unique partial indexes.

`0014_role_settings.sql` has no guard. It creates two tables and one index and changes no other table.

Migrations are the one place where SQL is not a raw string literal next to the method that runs it. Every other
statement is written in the adapter's code, in a raw string literal beside the method. The reason is readability.
A statement that decides which task runs next and who owns it must be readable whole where it runs, not assembled
from a query builder.

### Test databases

`PostgresTestDatabase` in `tests/Cade.Tests/Support/Database` gives each test its own database. `CreateAsync` reads the
password from the path that `StorageLayout` resolves for `postgres.env`, creates `cade_test_<32 hex digits>` on the server,
builds a data source for it through `PostgresDataSourceFactory.Create`, and runs the migrator unless `migrate` is
false. `DisposeAsync` closes the data source and drops the database with `drop database ... with (force)`. No test
depends on another, and no state is shared.

## Configuration

| Setting | Meaning |
|---|---|
| `Cade:Postgres:ConnectionString` | An Npgsql connection string without a password, for example `Host=127.0.0.1;Port=55432;Database=cade;Username=cade` |
| `Cade:Storage:PostgresEnvFile` | The path of the password file. Empty means `$XDG_CONFIG_HOME/cade/postgres.env`, else `$HOME/.config/cade/postgres.env` |

`AddPostgres` validates the connection string before the host starts. Each rule has a fixed message that never contains
the value.

| Rule | Message |
|---|---|
| not empty | `Cade:Postgres:ConnectionString must not be empty.` |
| accepted by `NpgsqlConnectionStringBuilder` | `Cade:Postgres:ConnectionString is not a valid connection string.` |
| no password | `Cade:Postgres:ConnectionString must not hold a password, it comes from postgres.env.` |

`AddPostgres` also registers `ISchemaMigrator`, `ITaskQueue`, `IDeliveryLedger`, `IIssueLedger`, `IOutboxStore`,
`IRepositoryLock`, `IRunEvidenceStore`, `IFindingStore`, `IJobLedger`, `IPanelQueries`, `ISpanStore`, `ISpanQueries`,
`IStatisticsQueries`, `ICommandQueries`, `IRepositoryCopyStore`, `IRepositoryCopyQueries`, `IRoleSettingsStore` and the
data source. For `IRoleSettingsStore` it replaces the default of `AddCadeApplication`, see
[Role settings](role-settings.md#the-store).
`Program.cs` of the Worker calls it after the other modules, and `AddPanel` of the [panel](panel.md#the-host) calls it too.

The compose service reads its password file from `$XDG_CONFIG_HOME/cade/postgres.env` or
`$HOME/.config/cade/postgres.env`, and it does not read `Cade:Storage:PostgresEnvFile`. Keep the default path unless you
change both.

### Names and payloads

An enum crosses the database boundary only through its own name table, never through Dapper's enum mapping. The
table is a static class beside the enum over one `EnumNames<T>`, such as `TaskStateNames` in `src/Cade.Domain/Tasks/Lifecycle/`
or `OutboxActionTypeNames` in `src/Cade.Application/Outbox/`. Its `Name` turns a value into its snake_case text and
its `TryParse` reads the text back, so the text matches the `check` constraints above. `PostgresRepositoryCopyStore`
writes the words of `RepositoryItemKindNames`, `RepositoryItemStateNames` and `CommitChecksStatusNames`, and
`PostgresRoleSettingsStore` those of `AgentRoleNames`.
A reader that finds a text no
table knows throws `StoredDataException` with the table, the key of the row and a reason that names the column and the
text, for example `The tasks row <slug> cannot be read, its status '<text>' is unknown.` The key of a `tasks` row is its
slug, or its id where the reader holds only the id. The key of an `outbox_actions` row is its idempotency key, the key of
an `owner_commands` row its comment id and the key of a `runs` row its run id. The key of a `role_settings` row is its id
and the key of a `role_defaults` row its role. `OutboxPayloadCodec`
writes the `payload` column and reads it back through the `Parse` of each value object, see [Outbox](outbox.md) and
[Task states](task-states.md). `PostgresTaskQueue`, `PostgresDeliveryLedger` and `PostgresIssueLedger` use the name tables,
and the codec through the insert of outbox actions they share in `TaskSql`. `PostgresFindingStore` uses a second insert
there, for the action of a finding. `RunEvidenceCodec` writes the two result
documents and reads them back, and `PostgresRunEvidenceStore` uses it.

Both codecs copy their `System.Text.Json` options from `Json.Database` in `src/Cade.Adapters.Postgres/Jsonb/Json.cs`. It holds
the web defaults, which write camelCase property names and read them in any case, and a converter that writes each NUL
character of a string as U+FFFD, because `jsonb` rejects the escape `\u0000`. Each codec adds its own flags.
`OutboxPayloadCodec` refuses a `null` in a member that is not nullable and a missing member without a default.
`RunEvidenceCodec` adds the snake_case converter for its enumerations and enforces neither rule, so a stored row that
omits a member or holds `null` in a string still reads. Both read through `Json.Read`, which turns a `JsonException`
into `StoredDataException` with the reason `its <what> is invalid: <message>`, where `<what>` is `payload`,
`verification` or `verdict`. A document that is the JSON `null` throws `its payload is a null document` for a payload
and `its <what> is empty` for a result document. `SpanJson` writes and reads the two documents of
[`spans`](#spans) with the same options and the same `Json.Read`. There `<what>` is `attributes` or `events`, and the
JSON `null` throws `its <what> is empty`.

## Failure modes

| Situation | What happens |
|---|---|
| `postgres.env` does not exist | `docker compose up` stops with `env file ... not found`. The keyed store throws `InvalidInputException` with `Secrets file '<path>' does not exist.`, and `PostgresTestDatabase` throws `InvalidOperationException` that points to the section "Database" of [Setup](../operations/setup.md) |
| The file holds no `POSTGRES_PASSWORD` or has a group or other permission bit | `SecretsFileStore` throws `InvalidInputException` that names the file and the key or the `chmod 600` fix. It never names a value |
| The password is wrong | The server answers with SQL state `28P01` and Npgsql throws `PostgresException`. Its message does not contain the password |
| `cade-postgres` is not running | Npgsql cannot connect and throws `NpgsqlException`, which `PostgresConnections.OpenAsync` turns into a `TransientException`. `PostgresTestDatabase` opens its own connections and turns the `NpgsqlException` into an `InvalidOperationException` that names `docker compose -f deploy/compose.yaml up -d --wait` |
| `postgres.env` changed after the volume was created | Postgres reads `POSTGRES_PASSWORD` only when it creates the data directory, so the database keeps the old password and every connection fails with `28P01`, see [Troubleshooting](../operations/troubleshooting.md) |
| A migration is invalid | The transaction rolls back, `MigrateAsync` throws the `PostgresException` and the database is unchanged |

## Tests

| Class | What it covers |
|---|---|
| `PostgresModuleTests` | the validation of the connection string, the keyed database store and its separation from the run store, the decoration of `IRunRecordStore` and the error without `AddFileStorage`. It needs no database |
| `EnumNamesTests` | the round trip of every name table but `MergeDecisionNames` and `StatisticsPeriodNames`, the snake_case spelling of the task state, task source, continuation source, owner command, pull request state, merge recommendation, run kind, run outcome, finding source, finding verdict, job outcome and job progress names, and the error and the `false` of `TryParse` for an unknown name. It lives in `tests/Cade.Tests/Domain` and needs no database |
| `OutboxPayloadCodecTests` | the round trip of the payloads, a tampered branch, a missing field, a `null` document, an unknown payload type, a push payload without `fastForwardOnly`, a stored `fastForwardOnly` read as its `PushMode`, an update pull request payload, both pull request payloads with their stored JSON, a pull request payload without `updateOnly`, the refusal of a label CADE does not write and a NUL character in a payload written as U+FFFD. It needs no database |
| `RunEvidenceCodecTests` | the snake_case spellings of the rung status, the decision and the recommendation, the `null` of a report without a verifier run and of a finding without a path, the replacement of a NUL character in every string of both documents as written and as read back, the round trip of both documents, the refusal of a verdict that requests changes without a reason and of a malformed document. It needs no database |
| `PostgresConnectionsTests` | a transient `NpgsqlException` and a `PostgresException` for too many connections become a `TransientException` with the message and the Npgsql exception inside, and a wrong password passes unchanged. It fakes each exception and needs no database |
| `IntakeSchemaTests` | the tables and columns of `0003_intake.sql`, the unique issue per repository and number, the unique task of an issue, the one owner of an action, an item included, the type `remove_labels` and the unique command per comment |
| `StateSinceTests` | each of nine statements sets `state_since`, with the requeue driven once with a spent and once with an unspent attempt, and the renewal of a lease keeps it |
| `PostgresSpanStoreTests` | a batch becomes one row for each span that `SpanJson.Read` reads back, a number is a JSON number, a span that comes twice stays one row, and old rows go with the first batch of a day and not with the next one of that day |
| `PostgresSpanQueriesTests` | a search by a task, by a run and by a night reads each picked trace whole and ordered by start, and an empty search reads nothing |
| `PostgresStatisticsQueriesTests` | a pull request with several done actions is one fact at the earliest and a pending action is none, an answer is paired with the question of its own attempt and left out when that question has no `askedAt` or one later than the comment, a decided merge and a decided split are waits and an open merge and a filing are not, a decided pull request keeps the number of its own delivery, and a stage span is a fact while an `attempt` span and an unknown stage word are not |
| `PostgresCommandQueriesTests` | the newest sent command of the attempt and the waiting period, no entry for a task without one, each status as its case, and the notes of a task in the order of the database clock, see [Panel](panel.md#tests) |
| `PostgresSchemaMigratorTests` | a fresh database gets every migration, a second run applies nothing, two concurrent runs apply each migration once, and the `check` constraints reject an unknown status, a half-set lease, a task that depends on itself and a decision before its proposal. On a database at `0004_retried_at.sql`, `0005_names_and_outcomes.sql`, `0006_stage_2_day.sql`, `0007_stage_2_night.sql`, `0008_outbox_traceparent.sql`, `0009_spans.sql`, `0010_post_command.sql`, `0011_agent_document.sql`, `0012_repository_copy.sql`, `0013_item_actions.sql` and `0014_role_settings.sql` apply in this order, and the first fills `agent_cli`, `agent_version` and the `reviewed_sha` of the open decision only, keeps the decided one and makes a second open `merge` decision violate `decisions_open`, and its guard refuses an `approve_split` decision and leaves the database at `0004_retried_at.sql` |
| `PostgresRepositoryCopyStoreTests` | the writes of the repository copy and which checks are due, see [Repository copy](repository-copy.md#tests) |
| `PostgresRepositoryCopyQueriesTests` | what the panel reads of the repository copy, see [Repository copy](repository-copy.md#tests) |
| `PostgresRoleSettingsStoreTests` | the rules of a save of role settings and what the store reads back, see [Role settings](role-settings.md#tests) |
| `PostgresConnectionTests` | the data source connects with the password file, and the error for a wrong password does not contain it |

`IntakeSchemaTests`, `StateSinceTests`, `PostgresSpanStoreTests`, `PostgresSpanQueriesTests`,
`PostgresStatisticsQueriesTests`, `PostgresCommandQueriesTests`, `PostgresRepositoryCopyStoreTests`,
`PostgresRepositoryCopyQueriesTests`, `PostgresRoleSettingsStoreTests`, `PostgresSchemaMigratorTests` and
`PostgresConnectionTests` carry `[Trait("Category", "Postgres")]` and need `cade-postgres`, see [Testing](testing.md). The
queue and the lock have their own classes, see [Task queue](task-queue.md#tests), and the outbox store is covered by `OutboxDispatcherTests` and `ItemOutboxTests`, see [Outbox](outbox.md#tests). `PostgresRunRecordStoreTests` also
needs `cade-postgres`, and [Run records](run-records.md#tests) lists its tests. So does `PostgresRunEvidenceStoreTests`, which
stores a report and a verdict on a `runs` row, checks the database time of `recordedAt`, checks that a verdict keeps an
earlier verification of the same row, checks that a NUL character in a report is stored as U+FFFD and checks the error for a missing run.
It also reads the evidence of an attempt back. The test seeds three runs and one run of another attempt, and checks the run ids by start time, the latest report, the latest verdict and the question, and the empty evidence of an attempt without runs or without results.
