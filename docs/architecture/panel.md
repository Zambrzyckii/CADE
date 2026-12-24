# Panel

## Purpose

The panel is where the owner sees what CADE does. It only reads. CADE holds its read side, which is the port
`IPanelQueries` in `src/Cade.Application/Ports/IPanelQueries.cs`, the rows that the port returns, the queries in Postgres
behind it and the rule that says which run is live. No process serves it yet.

## How it works

`PostgresPanelQueries` in `src/Cade.Adapters.Postgres/Panel/` implements the port, and `AddPostgres` registers it. It
writes nothing and takes no lock on a row. It is apart from the task queue and the ledgers, so a change of a page cannot
change a rule of the queue. The rows are records in `src/Cade.Application/Panel/` and hold domain types.

A read that needs more than one statement and compares their results runs them in one `REPEATABLE READ` transaction, so
all of them see the database as it was at one moment. That is so for the nights, for what waits and for one task. The
evidence of a failed task is read after that transaction has ended.

### The lists

| Method | What it returns | Read from |
|---|---|---|
| `ListActiveAsync` | the tasks in `queued`, in a leased state or in `delivering`, the one that entered its state first comes first | `tasks` and `issues` |
| `ListWaitingAsync` | everything that waits for the owner, the longest wait first, see [What waits for the owner](#what-waits-for-the-owner) | `tasks`, `issues`, `runs`, `decisions` and `findings` |
| `ListRunsAsync` | the runs that started at or after a time, the newest first | `runs`, with `tasks`, `issues` and `jobs` |
| `ListNightsAsync` | the jobs of the newest nights, one for each repository of a night, the newest night first, each with its runs and findings, the oldest first | `jobs`, `runs`, `findings` and `issues` |
| `ListTasksAsync` | the tasks that changed last, the last change first | `tasks`, `issues`, `runs` and `decisions` |
| `FindTaskAsync` | one task with its text and every run of it, the oldest first, or null | the same |
| `FindRunAsync` | one run, or null while it works, because its row is written when it ends | `runs`, with `tasks`, `issues` and `jobs` |
| `EndedAmongAsync` | those of the given runs that have a row | `runs` |

`ListTasksAsync` and `ListNightsAsync` send the same number of statements however many rows they return.
`ListWaitingAsync` sends one more for each task in `needs_human`, through `IRunEvidenceStore.ReadAttemptAsync`.

- `ActiveTaskRow.HasLiveLease` is true while `lease_expires_at` is after the `now()` of the database.
- `TaskRow` counts the runs of its task and adds up the costs that are known. It also tells the kind of the newest run,
  whether the checks of that run failed, the decision of its verdict and whether the task has an open split.
- `RunRow` takes the report of the checks, the verdict, the question and whether there is a split from `runs.result`, see
  [Result document](database.md#result-document). `RunEvidenceCodec` reads the report and the verdict.
- The repository of the run of a task comes from `tasks.repo` and the one of a job from `jobs.repo`.
- `NightRow.IsWindowOver` is true once the end of the window plus the given time limit of a run has passed, by the clock
  of the database. `ListNightsAsync` counts nights by their date, so two repositories of one night count once.
- `NightFinding.DuplicateOfIssue` is the issue that a duplicate repeats. A duplicate of another finding gives the issue
  of that finding, or the issue that the other finding repeats. It is empty when neither is there. A chain of more
  duplicates is not followed.

### What waits for the owner

`WaitingItem` in `src/Cade.Application/Panel/WaitingItem.cs` has six cases, and a task stands in the list at most once.
The state of a task picks the case. `Merge` also needs an open pull request, and an open `approve_split` decision
separates `Split` from `HeldChange`.

| Case | Listed when | It carries |
|---|---|---|
| `Question` | the task is in `awaiting_answer` | the task, and the question of the newest run of the current attempt that holds one, with its time and the kind of that run |
| `Failure` | the task is in `needs_human` | the task, and the failed rungs and the reasons of the reviewer of the current attempt, read with `IRunEvidenceStore.ReadAttemptAsync` |
| `Merge` | the task is `delivered` and its pull request is open | the task, and of its open `merge` decision the category, the proposal, its time and the reasons of the verdict of its run |
| `Split` | the task is in `awaiting_decision` and has an open `approve_split` decision | the task and the children of the split in the payload of that decision |
| `HeldChange` | the task is in `awaiting_decision` and has no such decision | the task |
| `Finding` | a finding has an open `file_finding` decision | the finding with its repository, the reason of the triage, and its issue once the outbox has created it |

A task carries its state reason. A task without a stored question and a task without a merge decision are still listed. A
task has been waiting since `state_since` and a finding since the `proposed_at` of its decision. An open decision of a
task in another state is not listed, because a closed issue leaves such a row behind.

### Which run is live

The run events of [Run events](run-events.md#reading-the-stream) can be incomplete, and an event can be lost. So Postgres
decides what is live, and an event alone makes nothing live. `LiveRuns.Of` in `src/Cade.Application/Panel/LiveRuns.cs`
takes one run of the log, all runs of the log, the runs that have a row, the active tasks and the nights. It answers with
a `RunLiveness`. The first rule that fits decides.

1. A run that has a row is `Ended`.
2. A run whose start the log does not hold is `Interrupted`.
3. A run of a task is `Live` when the task is active in a leased state with a live lease, its attempt is the attempt of
   the start, and no other run of the log for the same task and attempt started later. Otherwise it is `Interrupted`.
4. A run of a job is `Live` when the nights hold the job without an outcome and its `IsWindowOver` is false, so it stays
   live until the end of the window plus the time limit of a run. Otherwise it is `Interrupted`.

A working worker renews the lease of its task, so an expired lease means that nobody works on the task. A worker that
died leaves the task in a leased state, and only the time of the lease tells.

## Failure modes

A stored word that the code does not know, a time or a document that cannot be read and a value that its type refuses
throw `StoredDataException` with the table and the key of the row. The whole list fails, not only that row.

A payload of an open split that cannot be read is reported as the table `runs` with the id of the plan run, not as the
row of the decision, because the payload is the split that the run recorded.

## Tests

| Test | What it proves |
|---|---|
| `LiveRunsTests.Postgres_decides_what_is_live` | each of the four rules and each part of a match, with rows built by hand and no database |
| `PostgresPanelQueriesTests.Everything_that_waits_is_listed_once` | one task or finding of each case is listed once and in the order of its wait, and tasks in the other states, a merged task, a closed task with an open split and a decided filing are not. A held change with an open `merge` decision is not a split, and a question comes from the current attempt |
