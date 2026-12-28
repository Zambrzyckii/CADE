# Run records

## Purpose

This page describes what the worker stores about one run and how a run is identified. A run record is a JSON file
with the outcome of the run and the versions of everything that took part, so a result can be traced back to the
task, the image, the model and the harness. The same facts also go into one row of the `runs` table. The record types
are in `src/Cade.Domain/Runs/Record/`, the port is `src/Cade.Application/Ports/Runs/IRunRecordStore.cs`, the pull request body is
in `src/Cade.Application/Delivery/PullRequests/`, the file store is in `src/Cade.Adapters.Local/Runs/` and the table store is
`src/Cade.Adapters.Postgres/Runs/PostgresRunRecordStore.cs`. The `Run` entity in `src/Cade.Domain/Runs/Run.cs` collects the
facts of a run, `RunFinalizer` in `src/Cade.Application/Runs/` builds the record from them,
`src/Cade.Worker/Commands/` reads the task file, and `src/Cade.Application/Ports/IHarness.cs` and
`src/Cade.Adapters.Local/Harness/GitHarness.cs` give the harness version.

## How it works

### Run id

`RunId.For(task, startedAt)` in `src/Cade.Domain/Runs/RunId.cs` returns `<taskId>-<UTC yyyyMMddHHmmss>`, for example
`t1-20261210080910`. The time is converted to UTC and formatted with `CultureInfo.InvariantCulture`. `Run.Start` builds
the id with the time that `RunService` reads from its `TimeProvider`. The run id names the workspace directory
(`StorageLayout.WorkspaceFor`) and the container, `cade-run-<runId>` (`SandboxName.For`).

`RunId.For(task, startedAt, role, sequence)` adds a `RunRole` and a sequence, so the runs of one attempt differ even when
the clock stands still. `Run.Start` maps the `RunKind` of the run to its role, and the role is never stored.
An implement run keeps the format above and accepts only sequence 1. A review run is
`<taskId>-<UTC yyyyMMddHHmmss>-review-<sequence>` and a fix run `<taskId>-<UTC yyyyMMddHHmmss>-fix-<sequence>`, for
example `t1-20261210080910-fix-2`. The sequence counts the runs of that kind within the attempt from 1, and a smaller one
throws `ArgumentOutOfRangeException`. `RunService` passes the `Round` of a `FixRequest`, `ContinueRequest` or
`ReviewRequest` to `Run.Start` as the sequence, and 1 for an `ImplementRequest`.
This is an addition to the contract of the run id. The record of a review or fix run has the `kind` `Review` or `Fix`
and its own run directory.

`RunId.For(task, startedAt, RunRole.Verifier, sequence)` returns the id of a verifier run, `<taskId>-<UTC yyyyMMddHHmmss>-verify-<sequence>`,
for example `t1-20261212120000-verify-2`. The sequence starts at 1 and a smaller one throws
`ArgumentOutOfRangeException`. A verifier run has an id for its network, its containers, its checkout and its run
directory, and no row in `runs` and no record. See [Verification ladder](verification-ladder.md#verifier-runs).

`RunId.Parse(value)` reads an id back from text, for the run ids that `runs.id` and the stored verification report hold. It
accepts exactly the ids that the methods above build, a task id, `-` and 14 digits, optionally followed by `-review-<n>`,
`-fix-<n>`, `-verify-<n>`, `-plan-<n>`, `-sweep-<n>` or `-triage-<n>` with `n` at least 1 and without a leading zero. The task id inside may itself hold words
such as `review` or `fix`. Anything else throws `InvalidInputException` with
`Run id '<value>' is invalid, <rule>.` The Postgres adapter turns that exception into a `StoredDataException` that names
the `runs` row, see [Database](database.md).

### Task file

`TaskFile.Read(path)` in `src/Cade.Worker/Commands/TaskFile.cs` reads a task and returns a `TaskSpec` with `Id`,
`Title`, `Body`, `Kind`, `Parent` and `DependsOn`. The file name gives the id, and `TaskSpec.Parse` in `src/Cade.Domain/Tasks/TaskSpec.cs` checks the
text. A broken rule throws `InvalidInputException` with the message `Task file '<path>' is invalid, <rule>.`

| Part | Rule |
|---|---|
| `Id` | The file name without `.md`. `TaskId` allows lowercase letters `a` to `z`, digits and single `-` between words, so `fix-login-page` is valid and `fix_login` or `fix--login` is not |
| `Title` | The first line, written `# <Title>`. `TaskTitle` requires no control or format characters, 3 to 8 words separated by single spaces, an uppercase first letter and no `.` at the end |
| `Body` | The whole file. It must contain a heading `## Goal` or `### Goal`, a heading `## Acceptance criteria` or `### Acceptance criteria` and a heading `## Kind` or `### Kind` |
| `Kind` | The first non-empty line of the section `## Kind`, one of `spec`, `feature`, `fix`, `chore` and `epic` |
| `Parent` | The task id on the first non-empty line of the optional section `## Parent`, or none |
| `DependsOn` | The task ids of the optional section `## Depends on`, one `- <task id>` line each, in file order. See [Task states](task-states.md#task-file-sections) |

A heading of either form, `## ` or `### `, matches without regard to case and ignores whitespace at its end, so `## Depends On`, `### depends on` and a `## Depends on`
heading with spaces after it are the same heading as `## Depends on`. The values below a heading are case sensitive.

`TaskId` tests one character at a time and not with a regular expression that ends in `$`, which also matches before a
trailing newline. A task id with a trailing newline is therefore refused. The id becomes part of the branch name and
the run id, and a line break there would end up in a git refspec and in a path.

### Harness version

`IHarness.ReadVersion()` returns a `HarnessVersion`. It holds two `TreeVersion` values, each with a `Sha` and a
`WorkingTreeState` of `Clean` or `Dirty`. `GitHarness` implements the port. It finds the git repository that contains
the harness folder with `Repository.Discover`. `RunPreparation` reads the value, `ProvenanceFactory` puts it into
`RunProvenance.HarnessVersion`, and `FileRunRecordStore` writes it into four fields of `record.json`, where `Dirty` becomes
`true`.

| Record field | Value |
|---|---|
| `RepoCommit` | `RepositoryTree.Sha`, the sha of `HEAD` |
| `RepoDirty` | `RepositoryTree.State`, whether the repository has uncommitted changes. Untracked files count |
| `HarnessTree` | `HarnessTree.Sha`, the sha of the tree of the harness folder at `HEAD`, the same value as `git rev-parse HEAD:harness` |
| `HarnessDirty` | `HarnessTree.State`, whether there are uncommitted changes under the harness folder only |

`GitHarness.ReadVersion` throws `InvalidInputException` when the folder is not inside a repository, when the
repository has no commit, or when the folder is not committed at `HEAD`. The texts are in
[Harness](harness.md#version-stamp).

The harness is versioned by this tree hash because it lives in the same repository as the worker.
A commit outside `harness/` leaves
`HarnessTree` unchanged, so two runs that used the same prompts, settings and image recipe show the same value. The
dirty flags tell whether the committed value is the whole truth. A run made with uncommitted harness changes is
marked, and its tree hash does not describe what actually ran.

### Run record

`RunRecord` in `src/Cade.Domain/Runs/Record/RunRecord.cs` has four parts.

| Part | Type | Holds |
|---|---|---|
| `Identity` | `RunIdentity` | the `RunId`, the `TaskId`, the `RepositoryId`, the base `BranchName`, the base `CommitId`, which is `null` when the failure came before the workspace existed, the `RunKind`, the `JobKey` of the job that owns the run, which is `null` for the run of a task, and the attempt of the lease, which is `null` for the run of a job |
| `Provenance` | `RunProvenance` | the `HarnessVersion`, the image id, the runtime name, the `AgentVersion` and the model |
| `Telemetry` | `AgentTelemetry` | the session, the result line, the tool call count, the exit code and the `Termination`. It is `null` when the agent never started |
| `Result` | `RunResult` | the `RunOutcome`, the list of error messages, the start time, the duration and how the document of the run ended |

`RunKind` in `src/Cade.Domain/Runs/RunKind.cs` is `Implement`, `Review`, `Fix`, `Plan`, `Sweep` or `Triage`.
`Run.Start` maps `Plan` to `RunRole.Plan`, whose id ends in `-plan-<sequence>`, and `Sweep` and `Triage` to the roles of
the same name, whose ids end in `-sweep-<sequence>` and `-triage-<sequence>`.
`RunService` takes the kind from the
`RunKindDefinition` that serves the request and passes it to `Run.Start`, and `Run.Identity` returns it. An
`ImplementRequest` records `Implement`, a `FixRequest` and a `ContinueRequest` record `Fix`, a `ReviewRequest` records
`Review`, a `PlanRequest` records `Plan`, a `SweepRequest` records `Sweep` and a `TriageRequest` records `Triage`. The
night loop sends the last two, see [Worker](worker.md#night-loop). A plan, a sweep and a triage run have a fresh workspace from the base branch, like an implement run. A fix run continues from the head commit of an attempt and a review run has no workspace, see
[Agent run](agent-run.md#fix-runs). `RunPipeline` runs the steps of the same definition,
see [Task pipeline](task-pipeline.md#run-step-lists).
`RunService` also passes the `Attempt` of the request to `Run.Start`, and `Run.Identity` returns it. It is the attempt of
the lease and `null` for the run of a job. `record.json` does not hold it.

`ProvenanceFactory.For(prepared, telemetry, request)` builds the `RunProvenance`. `AgentVersion` holds the name of the agent CLI,
`Claude Code`, taken from `IAgentCli.Name`, and a version. The version is the one in the init line of the session when
it reports one. Otherwise it is the tag of the image reference, or the whole reference when it has no tag. The model is
the one in the init line, or else the `Model` of the `AgentProfileOptions` instance that the definition of the run's kind
names, `Cade:Agent` for an implement or fix run, `Cade:Review` for a review run, `Cade:Plan` for a plan run, `Cade:Sweep` for a sweep run and `Cade:Triage` for a triage run. The runtime name is `ISandboxRuntime.Name` and the image id is
the one that `RunPreparation` resolved. `RunFinalizer` builds the record when the outcome is known, from the telemetry
the run has by then.

`IRunRecordStore.SaveAsync(record, ct)` in `src/Cade.Application/Ports/Runs/IRunRecordStore.cs` stores a record and returns
where an operator finds it. `FileRunRecordStore` in `src/Cade.Adapters.Local/Runs/` creates the run directory when
needed, writes `record.json` in it and returns the path. The directory comes from `RunDirectoryLayout.DirectoryFor`
and the file name is `RunDirectoryLayout.RecordFile`. `RunFinalizer` saves with `CancellationToken.None`, so a cancelled
run still leaves its record. When `RunFinalizer` could not save the record, the report holds `SaveResult.NotSaved` with
the reason, and the task goes to `needs_human`.

`RunRecordDocument` in the same folder holds one flat property for each field of
the file, and `RunRecordDocument.From(record)` maps the four parts onto them. The JSON uses camelCase names and is
indented, and an enum is written as its name, for example `"outcome": "NoChanges"`. The table lists the fields in
the order of the file, under the names of the properties of `RunRecordDocument`. The first letter is lower case in
the file.

Eight changes of `record.json` need a reader of the file to change.

- The field `kind`, written right after `runId`, is new.
- The outcome `Committed` replaces the earlier outcome of a run that opened a pull request. The run now ends after the
  secret scan, and the push and the pull request are outbox actions of the task, see
  [Task pipeline](task-pipeline.md).
- The field `pullRequest` is gone.
- The outcome `Reviewed` is new. `record.json` writes it by name, `"outcome": "Reviewed"`, so a reader that rejects an
  unknown outcome must accept it.
- The outcome `BranchMoved` is new and is written by name as well, `"outcome": "BranchMoved"`.
- The fields `agentCli` and `agentVersion` replace `claudeVersion`.
  `RunRecordDocument.Parse(json)` still reads an older file with `claudeVersion` and no `agentVersion`, as the CLI
  `Claude Code` with that version.
- The field `jobId` is new. `RunRecordDocument.Parse(json)` reads an older file without it as a run of a task.
- The field `document`, written last, is new, so the file has 28 fields. `RunRecordDocument.Parse(json)` reads an older
  file without it as a run without a document.

| Field | Taken from | Meaning |
|---|---|---|
| `RunId` | `Identity.Run` | The run id |
| `Kind` | `Identity.Kind` | The kind of the run, written as the name of the `RunKind`, for example `Implement` |
| `TaskId` | `Identity.Task` | The id of the task, or the id of the spec that CADE wrote for the run of a job, see [Agent run](agent-run.md#runs-of-a-job) |
| `Repo` | `Identity.Repository` | The target repository as `<owner>/<name>` |
| `BaseBranch` | `Identity.BaseBranch` | The branch the workspace was cloned from |
| `BaseCommit` | `Identity.BaseCommit` | The commit of that branch the run started from, or an empty string when there is none |
| `RepoCommit` | `Provenance.HarnessVersion.RepositoryTree.Sha` | The commit of the CADE repository |
| `RepoDirty` | `Provenance.HarnessVersion.RepositoryTree.State` | Whether the CADE repository had uncommitted changes |
| `HarnessTree` | `Provenance.HarnessVersion.HarnessTree.Sha` | The tree hash of `harness/` |
| `HarnessDirty` | `Provenance.HarnessVersion.HarnessTree.State` | Whether `harness/` had uncommitted changes |
| `AgentCli` | `Provenance.AgentVersion.CliName` | The name of the agent CLI, `Claude Code` so far |
| `AgentVersion` | `Provenance.AgentVersion.Version` | The version of the agent CLI |
| `Model` | `Provenance.Model` | The model name |
| `ImageId` | `Provenance.ImageId` | The id of the sandbox image |
| `Runtime` | `Provenance.Runtime` | The sandbox runtime that ran the agent |
| `SessionId` | `Agent.Session` | The Claude Code session id, or `null` when no session started |
| `Subtype` | `Agent.Finished` | The `subtype` of the result line, or `null` when there was no result |
| `IsError` | `Agent.Finished` | The `is_error` of the result line, or `null` |
| `NumTurns` | `Agent.Finished` | The number of turns the result line reports, or `null` |
| `TotalCostUsd` | `Agent.Finished` | The cost the result line reports, or `null`. It is an estimate |
| `ToolCalls` | `Telemetry` | The number of tool calls counted in the transcript, or 0 when the agent never started |
| `ExitCode` | `Telemetry` | The exit code of the container, or `null` when it was not read, for example after a timeout |
| `StartedAt` | `Result.StartedAt` | When the run started |
| `Duration` | `Result.Duration` | How long the run took, written as a `TimeSpan` string |
| `Outcome` | `Result.Outcome` | One of the outcomes below |
| `Error` | `Result.Errors` | The error messages joined as described below, or `null` when there are none |
| `JobId` | `Identity.Job` | The key of the job that owns the run, a number, or `null` for the run of a task. Nothing reads it at this commit |
| `Document` | `Result.Document` | How the [document of the agent](#the-document-of-an-agent) ended, written as the name of the `AgentDocumentOutcome`, for example `Kept`, or `null` for a run without a document |

`SessionId`, `Subtype`, `IsError`, `NumTurns` and `TotalCostUsd` have the same meaning as the fields of
`SessionStarted` and `SessionFinished` in [Agent run](agent-run.md).

#### Errors

`Run.Errors` is a list that becomes `RunResult.Errors`. It gets its entries from seven places, and an eighth entry exists
only in the report.

| Entry | Added by |
|---|---|
| the message of an exception | `RunService`, when the pipeline throws anything but a cancel. It adds the raw message and finishes the run with `OrchestratorError` |
| the refusal of the workspace of a continuation, such as `The branch <branch> no longer holds the last pushed commit <sha>.` | `CreateWorkspaceStep`, when a `StateChangedException` refuses the origin `FromBranch`. It finishes the run with `BranchMoved` |
| `secret found in commit: <label>` | `ScanCommitStep`, when it finishes the run with `SecretDetected` |
| `the reviewer returned no verdict` | `AnswerStep` of `ReviewKind`, as `ReviewKind.NoVerdict`, when the reviewer finished cleanly without a verdict. It finishes the run with `AgentFailed` |
| `could not archive the workspace: <message>` | `RunFinalizer`, for a workspace to be archived that could not be written to its archive. The folder stays on disk. It comes after the entries that are already there |
| `could not delete the workspace: <message>` | `RunFinalizer`, for a workspace that could not be removed. The outcome stays as it was, and the workspace is archived, so an archive failure can follow this entry |
| `could not delete the git directory: <message>` | `RunFinalizer`, when `IWorkspaceStore.DeleteGitDirectory` throws. The outcome stays as it was |
| `could not save the run record: <message>` | `RunFinalizer`, when `IRunRecordStore.SaveAsync` throws. Nothing was saved to hold it, so the entry is only in the record of the returned `RunReport` |

A cancelled run adds no entry, so its `Error` is `null` unless the finalizer adds one of the failures above.

The entry `could not archive the workspace: <message>` replaces the earlier entry `could not hide the workspace git
directory: <message>`, and `could not delete the git directory: <message>` is new. Both change the text of the `error`
field of `record.json` and of the column `error` of `runs`, so a reader that matches on the old text must change.

#### Redaction

`RunFinalizer` is the one place that redacts the errors of a run. It passes every entry of the list through
`SecretSet.Redact` before it builds the `RunResult`. `SecretSet.Redact` first replaces every loaded secret value with
`***`. It replaces longer values first, so a value that contains another is masked whole. It then replaces every token
that matches `SecretPatterns` with `***`. The patterns are `sk-ant-` followed by at least 20 characters of letters,
digits, `_` or `-`, `ghp_`, `gho_`, `ghu_`, `ghs_` or `ghr_` followed by at least 30 letters or digits, and `github_pat_`
followed by at least 22 letters, digits or `_`. A token of a known format is masked also when its value was never
loaded, and a bare prefix or a shorter run stays as it is. The list of the record never holds a secret value, whichever
step or exception the text came from. `RunService` logs the text of an exception only after the same replacement, and
it never hands the exception object to the logger.

The report of the verification ladder is redacted in `VerifyingStage`, not here. `runs.result.verification` holds the
summary, the details and the fired entries after the same replacement, see
[Verification ladder](verification-ladder.md#how-the-stages-drive-the-ladder). The notes of the pull request are built from the same
redacted report on the attempt, and the failure report of an issue reads the stored one, so neither carries a secret value.

`RunResult.Error` in `src/Cade.Domain/Runs/Record/RunResult.cs` joins the list into one string. `RunRecordDocument` writes it as
the `Error` field and `PostgresRunRecordStore` stores it in the column `error`, so the file and the table never join
differently. An empty list gives `null`. A list with one message gives that message. For more, it takes each next
message in turn. It removes one trailing period from the
text so far, and then appends `. Also ` and the next message. An empty text so far is replaced by the next message.
So `["first.", "second"]` is written as `first. Also second`.

#### Finalization

`RunFinalizer.FinishAsync` is fixed code that runs after the pipeline on every path. It does these things in order.

1. When the run has a workspace, it archives or deletes it by `RunOutcome.ArchivesWorkspace`. It calls
   `IWorkspaceStore.Archive`, which archives the folder to `<DataRoot>/kept/<runId>.tar`, and logs the archive, or it
   calls `IWorkspaceStore.DeleteWorkspace`. A delete that throws is caught and added to the errors, and the workspace is then
   archived instead. An archive that fails is added to the errors and leaves the folder in place. The outcome
   survives both. Then it calls `IWorkspaceStore.DeleteGitDirectory` to delete the git directory of the run, unless the outcome
   `KeepsGitDirectory`. Only `Committed` does, because the push action of the task reads that git directory. A failure
   there is added to the errors too.
2. It builds the `RunProvenance` with `ProvenanceFactory` and the `RunResult` with the redacted errors.
3. It saves the `RunRecord` with `CancellationToken.None`. An exception from the store is caught and logged with the
   secrets replaced. The finalizer adds `could not save the run record: <message>`, redacted, to the errors of the
   record in the report and gives the same text as the reason of `SaveResult.NotSaved`.
4. It returns a `RunReport` with the outcome, the `RunRecord`, the `SaveResult`, which is `Saved` with the path of the
   record or `NotSaved` with the reason, the `Workspace`, the `CommitId` of the run and the `ArchiveResult`, `Archived`
   or `NotArchived`. The archive result is `null` when the workspace was deleted or never existed. A workspace whose
   delete failed is archived, so the report carries it.
   `TaskPipeline` reads the workspace and the commit from the report to write the delivery actions.

### Runs table

`PostgresRunRecordStore` in `src/Cade.Adapters.Postgres/Runs/` decorates `IRunRecordStore`, and `AddPostgres` registers the
decoration over the store that `AddFileStorage` registered. `AddPostgres` throws `InvalidOperationException` with
`AddPostgres needs AddFileStorage first.` when no `IRunRecordStore` is registered. The columns are described in
[Database](database.md#runs).

1. `SaveAsync` saves through the inner store first, so `record.json` exists whatever happens next.
2. It runs one `insert ... select` from the owner of the run. Without a job in the identity, the owner is the `tasks` row
   whose `slug` is the task id of the run. The row gives `task_id`, and `attempt` is the `Attempt` of the identity, so a
   run that finalizes after a lost lease stays with the attempt that made it. An identity without an attempt takes the
   `attempt` of the row. With a job, the owner is the `jobs` row with that key. It gives `job_id`, and `task_id` and
   `attempt` stay null. A run with a job never reads `tasks`, so it cannot land on a task whose slug equals the id of its
   spec.
3. It returns the location that the inner store returned.

The other columns come from the record. `base_commit` is `null` when the record has no base commit, where `record.json`
has an empty string. The base commit of a fix run is the head commit that it continued from, not the base commit of the attempt. `duration_ms` is the whole milliseconds of the duration, `error` is `RunResult.Error` and
`record_path` is the location of the inner store. `RunKindNames` and `RunOutcomeNames` beside the enums in
`src/Cade.Domain/Runs/` spell the kind and the outcome as the lowercase database names. A run that ended
in `Committed` is stored as `committed`, and the outcome `Reviewed` is stored as `reviewed`. The migration
`0002_review_outcome.sql` added that name to the `check` constraint of the column. `PostgresRunEvidenceStore` fills the
column `result` of the row, see [Database](database.md#result-document).

The table is the source of truth for queries and the files stay for the operator. The agent fingerprint has no column
of its own. It is derived from `agent_cli`, `agent_version` and `model` of each `runs` row.

### Outcomes

| `RunOutcome` | Meaning |
|---|---|
| `Committed` | The agent changed files, the changes were committed in the git directory of the run and the commit passed the secret scan. Nothing was pushed, because the push and the pull request are outbox actions of the task |
| `NoChanges` | The agent finished and the workspace equals the base commit, so nothing was committed |
| `AgentFailed` | The agent run ended in an error |
| `TimedOut` | The agent did not finish within `TimeoutSeconds` and was stopped |
| `OrchestratorError` | The worker itself failed, and the agent did not |
| `SecretDetected` | The commit holds a secret value or an `sk-ant-` string, so nothing was pushed. `Error` names the label of the secret and never its value |
| `Cancelled` | The cancellation token was cancelled after the run id existed, by Ctrl+C, SIGTERM or SIGQUIT or because the worker lost the lease of the task. No later step started and `Error` is `null` unless the workspace could not be archived or its git directory deleted |
| `Reviewed` | A review run finished and has a verdict to report. It is a success that keeps nothing, because a review run has no changes of its own. `AnswerStep` of `ReviewKind` writes it |
| `Planned` | A plan run finished with a split, accepted or refused. It is a success that keeps nothing. `AnswerStep` of `PlanKind` writes it |
| `Swept` | The agent of a sweep run finished cleanly, with or without findings. It is a success that keeps nothing. `FinishSweptStep` writes it |
| `Triaged` | A triage run finished with an answer. It is a success that keeps nothing, and it says nothing of the rules of the answer, which are checked after the run. `AnswerStep` of `TriageKind` writes it |
| `BranchMoved` | The workspace store refused the workspace of a continued pull request, so the run has no workspace and the agent did not run. The branch no longer exists on the remote, or it no longer holds the commit CADE pushed last because the mirror does not know that commit or the tip is neither that commit nor a descendant of it, or git could not find a branch, commit or object while the store created the workspace. `CreateWorkspaceStep` writes it, and `Error` is the refusal of the workspace |

`RunOutcomes` in `src/Cade.Domain/Runs/RunOutcomes.cs` adds three extension members. `IsSuccess` is true for
`Committed`, `NoChanges`, `Reviewed`, `Planned`, `Swept` and `Triaged`, `ArchivesWorkspace` is true for every other outcome and `KeepsGitDirectory` is true for
`Committed` only. `RunFinalizer` uses `ArchivesWorkspace` to decide which workspaces to archive, and it also archives a
workspace whose delete failed. It uses `KeepsGitDirectory` to decide whether to delete the git directory.

### Files of a run

Each run has one directory, `<DataRoot>/runs/<runId>/` ([Overview](overview.md)). `FileRunOutputStore` creates it when
the agent starts, and `FileRunRecordStore` creates it when the record is saved and it is still missing.
`StorageLayout.Runs` is `<DataRoot>/runs`. `FileRunRecordStore` builds the path of the record from
`RunDirectoryLayout`, as `<DataRoot>/runs/<runId>/record.json`. The two other files are written by the run output
store, see below.

| File | Written by |
|---|---|
| `record.json` | `FileRunRecordStore.SaveAsync`, at the end of every run that got past the input checks, unless the write itself throws |
| `transcript.jsonl` | `FileRunOutputStore`, one line per stdout line of the sandbox, noise included |
| `stderr.log` | `FileRunOutputStore`, one line per stderr line of the sandbox |
| `handoff/` | `FileHandoffStore.Create`, a folder that the sandbox sees at `/handoff`. The agent writes `handoff.md` into it, see [Harness](harness.md#the-handoff) |
| `document/` | `IAgentDocumentStore.Keep`, the checked and redacted copy of a document of the agent, see [The document of an agent](#the-document-of-an-agent) |

A verifier run has a directory of the same kind. `VerifierRunner` opens the same output store for the verifier run id, and
the directory then holds `transcript.jsonl` with the stdout lines of every check, one after the other, and `stderr.log`.
It holds no `record.json` and no `handoff/`.

`FileRunOutputStore` in `src/Cade.Adapters.Local/Runs/` implements the port `IRunOutputStore`. `AgentRunner` opens one
`IRunOutput` for the run id and writes every sandbox line to it. The file names are `RunDirectoryLayout.TranscriptFile`
and `RunDirectoryLayout.StderrFile`, and the directory is `RunDirectoryLayout.DirectoryFor(run)`, which is
`<DataRoot>/runs/<runId>/`. `OpenAsync` creates the directory when it is missing and overwrites an existing file. Both
files flush after each line.

A run that fails in the input checks (secrets file, task file, harness files and the git repository that holds them, git identity, image id) creates no directory and no
record. In the record, `Runtime` is `docker`, `AgentVersion` is the version from the init line or else the tag of
the image, or the whole image reference when it has no tag, and `Model` is the model from the init line or else the
configured one. `Duration` is the time of the
whole run, and `BaseCommit` is empty when the failure came before the workspace existed.

### The document of an agent

An agent can leave a document for the owner. It is the file `document.md` in the handoff folder, with its pictures in
the folder `pictures` beside it. The port `IAgentDocumentStore` in
`src/Cade.Application/Ports/Runs/IAgentDocumentStore.cs` keeps a checked and redacted copy of it in the folder
`document/` of the run and reads that copy.

`Keep(run, redact)` reads the handoff folder of the run and writes the copy.

- The sandbox of the run is removed before the call.
- It returns `null` when there is no `document.md`, or it has no byte or nothing but a byte order mark, and then nothing
  is kept, whatever `pictures` holds.
- It returns `Kept` when the copy is written.
- Any other value is the reason why nothing of the document was copied.
- The first line of the table below that applies decides.
- A `document.md` that cannot be opened or read is `NotStored` at once, and `pictures` is not looked at.
- It follows no link.
- It never opens a file that has no byte, so it cannot wait on a pipe.
- It reads `pictures` one level deep, and it opens no entry when there are too many.
- A byte order mark at the start of `document.md` is dropped, one and no more, before anything else is done with the text.
- The text of the copy is the text of the agent passed through `redact`, written as UTF-8.
- A picture is copied byte for byte.
- A picture holds a secret when `redact` changes its name or its bytes, which are read as Latin-1 text for that.
- A time limit that `redact` runs into on a picture counts as a secret.
- A secret that a picture draws as pixels or holds in a compressed part is not found.
- It throws nothing for what the agent left.
- A refusal and a failure are logged as a warning with the run and the word of the outcome.
- No text of the document is logged.
- The files of the agent stay in the handoff folder.

| What the store finds | `AgentDocumentOutcome` |
|---|---|
| No `document.md`, one without a byte or one that holds a byte order mark alone | none, `Keep` returns `null` |
| `document.md` is a link | `Linked` |
| `document.md` is a folder | `NotText` |
| `document.md` is longer than `AgentDocumentLimits.MaxTextBytes`, 64 KiB | `TextTooLarge` |
| Its bytes are no UTF-8 text, or the text holds the character U+0000 | `NotText` |
| `pictures` is a link | `Linked` |
| `pictures` is there and is no folder | `NotAPicture` |
| `pictures` holds more than `AgentDocumentLimits.MaxPictures` entries, which is 8 | `TooManyPictures` |
| An entry of `pictures` is a link | `Linked` |
| An entry is a folder, is no regular file, has no byte, or its name is no `PictureName` | `NotAPicture` |
| An entry is longer than `AgentDocumentLimits.MaxPictureBytes`, 2 MiB | `PictureTooLarge` |
| The first bytes of an entry name no picture format that fits the ending of its name | `NotAPicture` |
| The bytes or the name of an entry hold a secret | `PictureHoldsSecret` |
| A file cannot be opened or read, `pictures` cannot be listed, the redaction of the text runs into the time limit of its patterns, or the copy cannot be written | `NotStored` |
| Nothing of the above | `Kept` |

`FindCopy(recordPath)` and `FindPicture(recordPath, name)` read the copy.

- Both read the folder `document` beside the file that `recordPath` names, and never the handoff folder.
- `FindCopy` returns the text of the copy and the names of its pictures in ordinal order.
- `FindCopy` returns `null` when the text of the copy is not there, cannot be read, is a link, has no byte or is over
  the limit of a text.
- `FindPicture` returns the bytes of one picture and its format.
- `FindPicture` returns `null` when the file is not there, cannot be read, is a link, has no byte or is over the limit of
  a picture.
- `FindPicture` also returns `null` when the first bytes of the file name no format that fits the ending of its name.
- Both return `null` when `recordPath` names no folder.

### Pull request body

`PullRequestBody.Build(task, issue, changes, identity, provenance, agent, notes)` in
`src/Cade.Application/Delivery/PullRequests/PullRequestBody.cs` returns the body of the pull request. The sections
before the table are in [Git delivery](git-delivery.md#pull-request-body). The table follows the heading `## Evidence`
and a blank line. It has the header `| Field | Value |` and these rows.

| Row | Value |
|---|---|
| Kind | the kind of the task in lower case, such as `chore` |
| Run | `identity.Run` |
| Base commit | `identity.BaseCommit`, or an empty text when it is `null`. `DeliveryActions` passes `Attempt.BaseCommit`. For a plain task, also after ladder fix rounds, that is the base commit of the implement run, the same value as `identity.BaseCommit`. For a continuation it is the merge base of the branch and the base branch, not the branch tip the continuation run started at |
| CADE commit | `provenance.HarnessVersion.RepositoryTree.Sha`, followed by ` (dirty)` when its state is `Dirty` |
| Harness tree | `provenance.HarnessVersion.HarnessTree.Sha`, followed by ` (dirty)` when its state is `Dirty` |
| `provenance.AgentVersion.CliName` | `provenance.AgentVersion.Version` |
| Model | `provenance.Model` |
| Image | `provenance.ImageId` |
| Runtime | `provenance.Runtime` |
| Turns | `agent.Finished.NumTurns`, or `not reported` when there is no result line |
| Cost (USD, estimate) | `agent.Finished.TotalCostUsd`, or `not reported` when there is no result line or it reports no cost |
| one row for each `StageNote` | the stage name and its result, in the order of the notes. A note built through the constructor shows the result as a code span, and `StageNote.Trusted` builds a note that shows it as plain text |

Numbers are formatted with `CultureInfo.InvariantCulture`, so the cost of `0.12m` is `0.12` on a machine with a
Polish culture too. The method takes no `RunResult`, so the caller can build the body before the outcome is known.
`DeliveryActions.For` passes the identity, the provenance and the telemetry of the agent from the `RunRecord` of the
implement run, and the notes of the attempt, which are the ladder notes of `LadderNotes.For(attempt)` followed by the note `Policy gate` that `GatedStage` adds, which holds the category, the number of fired rules and the autonomy level, see [Trust ladder](trust-ladder.md).
The telemetry comes from the implement run even when fix runs followed, and the push carries the commit of the head run.

Every cell of the table is cleaned. In a cell that CADE wrote, which is a field, a stage name or a note built through `StageNote.Trusted`, a `|` becomes `\|`. In every other note, which can hold text
that CADE did not write, a `|` becomes `¦` and the result is a code span. In both, every control character, a carriage return or
a line feed included, becomes a space, so a note cannot break the table.

### Secret scan

`IWorkspaceGit.FindSecret(workspace, commit, needles)` checks the agent's commit before it is pushed. The Claude
token is readable inside the sandbox, so an agent that was talked into writing it to a file would otherwise get it
pushed to a public repository. `ScanCommitStep` builds the needles with `SecretScanPolicy.NeedlesFor(secrets)`. It
gives one `SecretNeedle` for each loaded secret, in the order of `SecretSet.All`, with the key name as label, and then
the text `sk-ant-` with the label `Anthropic key prefix`.

1. `LibGit2WorkspaceGit` opens the orchestrator's git directory of the run with `OwnedGitDirectory.OpenBare` and hands it to
   `CommitSecretScanner`. The agent's `.git` is never read.
2. It compares the tree of `workspace.BaseCommit` with the tree of the commit, with rename detection forced on, and takes
   every added, modified or renamed file. Binary files are included.
3. For each of them it searches the UTF-8 bytes of the path, and of the old path of a rename, for the UTF-8 bytes of
   each needle in order. A directory name is part of the path.
4. It reads the full content of each file and runs the same search on its bytes.
5. It returns the first matching `SecretNeedle`, whose label is `CLAUDE_CODE_OAUTH_TOKEN`, `CADE_GITHUB_TOKEN` or
   `Anthropic key prefix`, and returns `null` when nothing matches. `ScanCommitStep` writes only the label, as
   `secret found in commit: <label>`. The `ToString()` of a `SecretNeedle` returns the label.

The scan looks for the exact bytes of the values. It does not see a value that the agent encoded, split or
transformed, so it is a last check and not a replacement for keeping the tokens out of reach.

## Failure modes

| Situation | Result |
|---|---|
| A task file breaks a rule | `TaskFile.Read` throws `InvalidInputException` naming the path and the rule |
| The harness folder is outside a repository, the repository has no commit, or the folder is not committed | `IHarness.ReadVersion` throws `InvalidInputException` |
| No `tasks` row has the slug of the run | `PostgresRunRecordStore.SaveAsync` throws `InvalidOperationException` with `No task <slug> exists for run <run id>.` after `record.json` was written |
| No `jobs` row has the key of the run's job | `PostgresRunRecordStore.SaveAsync` throws `InvalidOperationException` with `No job <key> exists for run <run id>.` after `record.json` was written |
| The insert into `runs` fails, for example because the database is down | `SaveAsync` throws the Npgsql exception after `record.json` was written |
| The run directory or `record.json` cannot be written, or the insert into `runs` fails | The store throws, `RunFinalizer` catches it, adds the error `could not save the run record: <message>` to the record and returns a report with `SaveResult.NotSaved` and that text as its reason. The task goes to `needs_human` with that reason |
| `record.json` already exists in the run directory | `SaveAsync` overwrites it |
| The workspace location is not a direct child of `<DataRoot>/workspaces/` | `FindSecret` throws `UntrustedWorkspaceException` before it opens anything |
| The commit or the base commit is not in the git directory | `FindSecret` throws `InvalidOperationException` |

## Tests

None of these tests needs the sandbox images or the network. The ones that write to the `runs` table need the service `cade-postgres` and carry the Postgres trait, see [Testing](testing.md). The tests of the secret types, the secrets file and the paths are listed in
[Configuration](../operations/configuration.md) and [Testing](testing.md).

| Test | What it proves |
|---|---|
| `Valid_file_loads_id_title_and_body` | the id comes from the file name and the title from the first line |
| `Invalid_titles_are_rejected` | a one word title, a lowercase start, a trailing period and nine words are refused |
| `Invalid_file_name_is_rejected` | `Bad_Name.md` is refused |
| `Invalid_ids_are_rejected` | an empty id, uppercase, `_`, a leading or trailing `-`, `--`, a space and non-ASCII letters are refused |
| `Trailing_newline_is_rejected` | the id `fix-login\n` is refused |
| `Invalid_titles_report_the_rule` | `TaskTitle.TryParse` returns the text of the broken rule |
| `Control_or_format_character_is_rejected` | a title with a line break, a tab, a bell, a bidirectional override or a zero-width space is refused |
| `Missing_heading_is_named` | a task without `## Goal` or without `## Acceptance criteria` is refused with the heading in the message |
| `Missing_kind_is_rejected` | a task without `## Kind` is refused with the heading in the message |
| `Message_starts_with_the_source` | the message of `TaskSpec.Parse` begins with the source it was given |
| `Harness_tree_matches_the_folder_tree_at_HEAD` | `HarnessTree.Sha` equals `git rev-parse HEAD:harness`, `RepositoryTree.Sha` equals `HEAD` and both states are `Clean` |
| `Harness_tree_is_unchanged_by_commits_outside_the_harness` | a commit outside `harness/` changes `RepositoryTree.Sha` and not `HarnessTree.Sha` |
| `Dirty_flags_follow_uncommitted_changes` | an untracked file outside the harness makes only `RepositoryTree.State` `Dirty`, a change inside makes both `Dirty` |
| `Run_id_is_task_id_and_utc_timestamp` | the time `2026-12-10T10:09:10+02:00` gives `t1-20261210080910`, so the time is converted to UTC |
| `Implement_run_id_keeps_its_format` | an implement run id has no suffix and sequence 2 throws `ArgumentOutOfRangeException` |
| `Review_and_fix_run_ids_carry_kind_and_sequence` | the ids end in `-review-1` and `-fix-2`, and a sequence below 1 throws |
| `Runs_of_one_attempt_differ_under_a_fixed_clock` | seven runs of one attempt at one instant give seven distinct ids |
| `Parse_reads_a_run_id_back` | an implement, a review, a verifier, a plan, a sweep and a triage run id come back unchanged from `RunId.Parse` |
| `Parse_refuses_text_that_is_not_a_run_id` | an empty text, a capital letter, a space and a backtick throw `InvalidInputException` |
| `Run_id_grammar` | an implement, a review, a fix and a verifier run id and the run id of a task whose id ends in `review-2` come back unchanged, and `foo`, `task-2026`, a kind without a sequence, sequence 0 and a sequence with a leading zero throw `InvalidInputException` with the rule |
| `Verifier_run_id_carries_its_sequence` | sequence 2 gives `t1-20261212120000-verify-2` and sequence 0 throws `ArgumentOutOfRangeException` |
| `Success_and_retention_are_opposite` | for each outcome except `BranchMoved`, `Planned`, `Swept` and `Triaged`, `IsSuccess` is true for `Committed`, `NoChanges` and `Reviewed` only, and `ArchivesWorkspace` is its opposite |
| `Only_a_committed_run_keeps_its_git_directory` | `KeepsGitDirectory` is true for `Committed` and false for the other outcomes except `BranchMoved`, `Planned`, `Swept` and `Triaged`, which it does not cover |
| `Record_is_written_with_the_documented_field_names` | `record.json` has the 28 property names in the documented order, with the values taken from the four parts, the outcome `Committed` and no `pullRequest` |
| `Record_names_its_kind` | `record.json` has `"kind": "Implement"` right after `runId` |
| `Outcome_is_written_as_a_string` | `record.json` has `"outcome": "NoChanges"` |
| `Reviewed_outcome_is_written_by_name` | `record.json` has `"outcome": "Reviewed"` |
| `Errors_are_joined_with_Also` | the errors `first.` and `second` are written as `first. Also second` |
| `No_errors_write_null` | an empty error list writes `null` |
| `Missing_agent_writes_nulls_and_zero_tool_calls` | without a base commit and without telemetry, `baseCommit` is an empty string, the session and result fields and the exit code are `null` and `toolCalls` is 0 |
| `Save_returns_the_record_path` | `SaveAsync` returns `<runs>/<runId>/record.json` and the file exists |
| `The_record_file_carries_the_document` | a record with the outcome `Linked` of a document writes `"document": "Linked"` and reads back as `Linked`, and the same file without the field `document` reads as `null` |
| `Record_with_claude_version_still_reads` | a saved record rewritten with `claudeVersion` in place of `agentCli` and `agentVersion` reads back through `RunRecordDocument.Parse` as `Claude Code` with that version, equal to the record |
| `Body_has_task_text_and_run_table` | the body starts with `## Task`, holds the task text and has the table rows, with the cost as `0.12` under the `pl-PL` culture |
| `Missing_cost_shows_not_reported` | a result line without a cost shows `not reported` |
| `Body_follows_the_pull_request_template` | the `## ` lines of the body equal those of `harness/templates/pull_request_template.md`, in order |
| `Issue_task_body_closes_the_issue_without_copying_it` | the body starts with `Closes #12`, names the issue and holds neither the goal nor the title of the task |
| `File_task_body_keeps_the_task_text` | a file task has no `Closes` line and its text is under `## Task` |
| `Changed_files_are_listed_inside_a_fence` | modified, added, binary, renamed and deleted files give the lines of the list, and a path with `@someone` sits between the fence lines |
| `Path_with_backticks_cannot_close_the_fence` | a path with three backticks and a line break gets a four-backtick fence |
| `Missing_change_set_is_not_recorded` | without a change set the section says `Not recorded.` |
| `Body_names_the_kind` | `Kind: chore.` and the first row `| Kind | chore |`, also under the `tr-TR` culture |
| `Rung_summary_in_the_evidence_cannot_mention` | a rung summary with `@someone` and an image shows inside a code span |
| `Rung_summary_with_a_pipe_and_a_newline_stays_in_its_cell` | a pipe, a backslash before a pipe and a line break leave the row with the cell count of the header, and the image syntax inside the code span |
| `Plain_step_note_renders_quoted` and `Trusted_step_note_renders_plain` | a note built with the constructor is a code span and a note built through `StageNote.Trusted` is plain |
| `Body_stays_under_the_size_limit_with_thousands_of_files` | 5 000 changed files give a body within 60 000 bytes whose list ends with `and <n> more files`, and the listed lines plus `<n>` make 5 000 |
| `Huge_rung_summary_is_cut_and_the_body_stays_within_the_limit` | a rung summary of 100 000 bytes and one full of backticks and pipes are cut to 1 024 bytes with a visible marker, the rows keep the cell count and the body stays within 60 000 bytes |
| `Path_with_a_line_break_stays_on_one_line_inside_the_list_fence` | a path and an old path with a line break and a fence line give one line each in the list |
| `Every_table_cell_is_cut_to_a_bounded_size` | a model name of 100 000 bytes, a trusted note of 100 000 bytes and a stage name of 5 000 bytes give rows under 2 200 bytes that end with the cut marker |
| `Quoted_cell_marker_names_the_budget_it_cut_to` | a note of 5 000 bytes whose code span does not fit 1 024 bytes is cut to 1 022 bytes and its marker says `[cut at 1022 bytes]` |
| `Task_text_that_fits_is_kept_byte_for_byte` | a task text with a fence opened on a list line is in the body unchanged |
| `Task_text_exactly_at_the_room_is_shown_and_one_byte_more_is_not` | a text that makes the body exactly 60 000 bytes is shown, and one byte more gives the line with its size and no part of the text |
| `Step_note_cannot_be_trusted_from_outside_the_assembly` | `StageNote.Trusted` and the setter of `Result` are not public |
| `Long_task_text_is_replaced_by_a_line_naming_its_size` and `Short_task_text_is_not_cut` | a task text over 100 000 bytes with 3 000 files gives the line with the size, no part of the text and a body within 60 000 bytes, a short text is kept whole |
| `Token_value_in_a_new_file_is_found` | a new file with the Claude token gives `CLAUDE_CODE_OAUTH_TOKEN` |
| `Token_value_in_a_file_name_is_found` | a new file whose name holds the GitHub token gives `CADE_GITHUB_TOKEN` |
| `Token_value_in_a_directory_name_is_found` | a new file in a directory named like the Claude token gives `CLAUDE_CODE_OAUTH_TOKEN` |
| `Sk_ant_pattern_in_a_modified_file_is_found` | a tracked file that gains `sk-ant-abc` gives `Anthropic key prefix` |
| `Clean_commit_returns_null` | a commit without a secret gives `null` |
| `FindSecret_finds_a_token_in_the_old_path_of_a_renamed_file` | a file renamed away from a path that holds the Claude token gives `CLAUDE_CODE_OAUTH_TOKEN`, because the scanner forces rename detection |
| `Run_keeps_its_kind_in_the_identity` | the kind given to `Run.Start` is the `Kind` of `Run.Identity` |
| `No_errors_give_null`, `One_error_is_unchanged`, `Two_errors_are_joined_with_Also`, `A_trailing_period_is_dropped_before_Also` and `Three_errors_are_joined_in_order` | `RunResult.Error` joins the errors with the rule above |
| `Saved_record_becomes_a_row_with_every_value` | every column of the `runs` row equals the value of the record, with the kind `implement` and the outcome `agent_failed`. It needs `cade-postgres` |
| `Row_takes_the_attempt_of_its_lease` | a record with attempt 2, saved while the `tasks` row is at attempt 3, gives a row with `attempt` 2. It needs `cade-postgres` |
| `Row_without_an_attempt_takes_the_one_of_the_task` | a record without an attempt gives a row with the `attempt` of the `tasks` row. It needs `cade-postgres` |
| `Record_without_a_base_commit_stores_null` | the column `base_commit` is `null`. It needs `cade-postgres` |
| `Run_without_a_task_row_throws_after_the_file_is_written` | the exception names the task and `record.json` exists. It needs `cade-postgres` |
| `Every_stored_outcome_name_is_accepted_by_the_database` | the `check` constraint of `runs.outcome` accepts every name that `RunOutcomeNames.Name` returns, `reviewed` included. It needs `cade-postgres` |
| `Every_document_word_passes_the_check` | a record with each `AgentDocumentOutcome` saves, and `runs.document` holds the word of `AgentDocumentOutcomeNames`, or null for a record without a document. It needs `cade-postgres` |
| `Run_kind_names_are_lowercase` and `Run_outcome_names_are_snake_case` | `RunKindNames` writes `implement` and `fix`, and `RunOutcomeNames` writes `committed` and `orchestrator_error` |
| `Reviewed_outcome_name_is_reviewed` | `RunOutcomeNames` writes `reviewed` |
| `Run_record_store_is_decorated` and `Postgres_without_file_storage_throws` | `AddPostgres` wraps the file store and refuses to run without it |
| `Outcome_is_set_once` | a second `Run.Finish` throws `InvalidOperationException` and the first outcome stays |
| `Facts_are_recorded_once` | the workspace, the agent result and the commit each throw `InvalidOperationException` when they are recorded a second time |
| `Errors_keep_their_order` | an error added before `Finish`, the error of `Finish` and an error added after it come out in that order |
| `Identity_carries_the_base_commit_of_the_workspace` | `Run.Identity` has no base commit until a workspace is attached, and then the commit of that workspace |
| `Agent_version_comes_from_the_session` | the version in the init line wins over the image tag |
| `Agent_version_falls_back_to_the_image_tag` | with no telemetry, or telemetry without a session, the tag of the image is used |
| `Agent_version_without_a_tag_is_the_image_reference` | an image reference with no tag gives the whole reference |
| `Model_falls_back_to_the_configured_model` | without a session the model of an implement run is the `Model` of the `Cade:Agent` instance of `AgentProfileOptions` |
| `Review_run_falls_back_to_the_review_model` | without a session the model of a review run is the `Model` of the `Cade:Review` instance of `AgentProfileOptions`, and a fix run keeps the one of `Cade:Agent` |
| `A_run_whose_workspace_cannot_be_created_records_the_error_without_the_token` | the error of the record holds `***` where the message held the GitHub token |
| `A_run_whose_workspace_cannot_be_archived_records_why` | the archive failure is appended to the earlier error as `<error>. Also could not archive the workspace: <message>` |
| `A_run_whose_git_directory_cannot_be_deleted_keeps_its_outcome_and_records_why` | for a run with `NoChanges`, the outcome is kept and the error is `could not delete the git directory: <message>` |
| `A_run_whose_workspace_cannot_be_deleted_keeps_its_outcome_and_records_why` | the outcome is `Committed`, the error is `could not delete the workspace: <message>` and the leftover workspace is archived |
| `Body_names_the_runtime` and `Body_lists_step_notes_after_the_record` | the runtime row and the note rows of the pull request body |
