# Intake

## Purpose

Intake turns the owner's GitHub issues into tasks. The owner writes an issue from the form in `harness/templates/` and
gives it to CADE, by adding the label `agent` on GitHub or with "Give it to CADE" in the panel. `IssuePoller` in
`src/Cade.Application/Intake/` reads those issues and the tasks of their
repository, and six jobs in that folder and its sub-folders do the rest of the pass. `IssueIngest` checks that each
issue is a ready task and queues it, so the second way in needs no task file. An issue that is not ready gets one
comment that lists what is missing, and the label `agent:needs-spec`. `IssueClosures` closes a task whose issue was
closed. `FindingVerdicts` records what the owner decided on a [filed issue](#filed-issues-and-the-owners-verdict).
`FailureReports` gives a task that stopped in `needs_human` one failure report on its issue, and `LabelRepairs` sets the
labels `agent:awaiting-owner`, `agent:needs-spec` and `agent:proposed` right again when they drifted from the state of
the task. `OwnerCommands` reads the owner's comments on waiting issues and on open pull requests of CADE and applies
each as a command, an answer, `/retry`, `/fix`, `/approve` or `/reject`, see [Owner commands](#owner-commands). An
approved split of an epic becomes issues that CADE opens with the label `agent`, see [Issues CADE creates](#issues-cade-creates).
A change that stays too large becomes a [proposed epic](#the-proposed-epic), which the
pipeline writes, and a finding that the triage wants filed becomes a [filed issue](#the-filed-finding).
`IssuePollerService` in `src/Cade.Worker/Hosting/Loops/` calls the poller once a minute. The service exists only when a
repository is configured, so a worker without intake sends GitHub no intake request. Every write to GitHub is an outbox
action, see [Outbox](outbox.md). The calls the poller makes to the task queue and the issue ledger are in
[Task queue](task-queue.md), and the task rules are in [Task states](task-states.md#task-file-sections).

## How it works

```mermaid
sequenceDiagram
    participant S as IssuePollerService
    participant P as IssuePoller
    participant J as The six jobs
    participant G as GitHub
    participant H as IHarness
    participant Q as ITaskQueue
    participant L as IIssueLedger
    participant O as IOutboxStore
    participant R as IRunEvidenceStore
    S->>P: PollOnceAsync, every PollSeconds
    P->>G: the token's user, which the host reads once per token
    loop each configured repository
        P->>G: list open issues with the label agent by the owner
        P->>L: IssueTasksAsync
        P->>J: IssueIngest.IngestAsync
        J->>H: ProjectOf, then HarnessPreflight.Check when the repository has a project
        alt a harness file problem
            J->>J: log the skip and take no issue in this pass
        else the harness reads or the repository has no project
            loop each owner issue without a task
                J->>L: RecordIssueAsync
                J->>H: ProjectOf
                alt no project
                    J->>O: post_comment no-project
                else problems
                    J->>O: post_comment and add_labels, keyed by the problems
                else ready
                    J->>Q: EnqueueAsync
                    J->>O: remove_labels when the issue carries agent:needs-spec or agent:proposed
                end
            end
        end
        P->>J: IssueClosures.CloseAsync
        loop each task that is not closed and whose issue is not listed
            J->>G: FindIssueAsync
            J->>L: CloseAsync when the issue is closed or gone
        end
        P->>J: FindingVerdicts.WriteAsync
        J->>L: FiledIssuesAsync
        loop each filed issue that is listed
            J->>L: AcceptFindingAsync
        end
        opt a filed issue is not listed
            J->>G: list open issues with the label agent:proposed by the owner
            loop each filed issue in neither list
                J->>G: FindIssueAsync
                J->>L: RejectFindingAsync when the issue is closed or gone
            end
        end
        P->>J: FailureReports.WriteAsync
        loop each task in needs_human without a report for its waiting period
            J->>R: ReadAttemptAsync
            J->>O: post_comment and add_labels for the failure report
        end
        P->>J: LabelRepairs.WriteAsync
        loop each settled task whose issue is listed
            J->>O: add_labels or remove_labels when the labels drifted
        end
        P->>J: OwnerCommands.ApplyAsync, with the tasks that the closures left open
        loop each task in awaiting_answer, awaiting_decision or needs_human, and each delivered task with an open pull request
            J->>G: list the comments of the issue or the pull request
            J->>R: ReadAttemptAsync, for an answer
            J->>L: OpenSplitAsync, for /approve or /reject
            J->>L: ApplyCommandAsync for the first owner comment that acts
            J->>O: post_comment for a comment that is ignored
        end
    end
```

One pass reads the secrets once. It then asks `IRepositoryHost.IdentityAsync` for the user of the token, which the host
reads from GitHub once per token and keeps. The poller logs `Intake acts for <login> (<id>)` on the first pass and again
only when the user differs from the one it logged last. A failed read is not kept, so the next pass tries again, and it
fails the whole pass. Then it handles the repositories of `Cade:Intake:Repositories` in the order of the configuration. The pass
returns an `IntakeReport` with four counts, summed over the repositories that finished. A repository whose ingest the
[Harness preflight](#harness-preflight) skipped adds nothing to the first three.

| Count | Meaning |
|---|---|
| `Issues` | The owner's open issues with the label `agent` that are not pull requests, whether or not they already have a task |
| `Enqueued` | Issues that became a task in this pass |
| `NotReady` | Issues without a task that are not ready or have no project. Each pass counts them again |
| `Closed` | Tasks that this pass moved to `closed` |

For each repository the poller does these steps.

1. It lists the open issues of the repository that carry the label `agent` and that the owner opened, and reads the issue
   tasks of the repository with `IIssueLedger.IssueTasksAsync`.
2. `IssueIngest` runs the [Harness preflight](#harness-preflight) and takes no issue in this pass when it finds a
   problem. Otherwise it takes each issue in number order. It skips a pull request, an issue whose author is not the owner
   and an issue that has a task in any state. The other issues go to the checks below.
3. `IssueClosures` asks `IRepositoryHost.FindIssueAsync` for each task that is not closed and whose issue is not in the
   list. A missing issue or a closed one calls `IIssueLedger.CloseAsync`.
4. `FindingVerdicts` records the owner's verdict on each filed issue whose decision is open, see
   [Filed issues and the owner's verdict](#filed-issues-and-the-owners-verdict).
5. `FailureReports` writes the report for each task in `needs_human` whose waiting period has no failure report, see
   [Failure reports](#failure-reports).
6. `LabelRepairs` compares the labels of the issue with the state for each task that is not closed, whose state is settled
   and whose issue is in the list, and writes the repairs, see [Label repair](#label-repair).
7. `OwnerCommands` reads the comments of each task that listens and that step 3 did not close, and applies the first
   command of the owner, see [Owner commands](#owner-commands).

`IssueGuard.RunAsync` runs the step of each issue in every job. A failure for one issue, in the checks of an issue, in the
closure check of a task, in the verdict on a filed issue, in the report of a task, in its label repair or in the comments
of its task, is logged as `Intake of issue <number> of <repository> failed` with the message redacted, and the pass goes
on with the next issue. That issue counts in `Issues` and in no other count. The verdict on a filed issue and the report,
the repair and the comments of a task change no count. A failure of the list itself, or an exception of the harness preflight that is not an `InvalidInputException`, is logged as
`Intake of <repository> failed`, and the pass goes on with the next repository. A stop ends the pass and is not logged.

### Who counts as the owner

The owner is the user of CADE's own token, read with `IRepositoryHost.IdentityAsync` at each pass. The
poller compares the author of an issue with that user by the numeric user id, never by the login. The list request also
filters on the login of the owner, and the poller checks the id again for every issue, because the filter is the host's
and the check is CADE's.

The token is the right anchor for three reasons. CADE acts with that token, so its user is by construction the account
that GitHub shows for every action of CADE. A login written into the configuration could drift from the token.
And a login can be renamed and then taken by someone else, while the id stays with the account.

A repository can be public, so anyone can open an issue or a pull request in it. These cases create no task, no `issues`
row and no outbox action.

| Case | Why |
|---|---|
| An issue by another author, even one whose login equals the owner's login | The id differs |
| A pull request that carries the label `agent` | The issues API returns pull requests too, and `IssueSnapshot.IsPullRequest` marks them |

CADE writes `agent` on an issue that exists only when the owner gave that issue to CADE in the panel. One action type
does it, `start_issue`, and the panel is its only writer, see [Actions of an item](panel.md#actions-of-an-item). CADE
still opens the issues of a split that the owner approved with the label, see
[Issues CADE creates](#issues-cade-creates). CADE never removes `agent`, and no label action can carry it. An
`add_labels` or `remove_labels` payload holds `WritableLabel` values, whose `Parse` refuses `agent`. A `change_labels`
payload holds `OwnerLabel` values, which refuse all six labels of CADE. So no code builds a label payload with `agent`,
and the payload codec refuses a stored one, see [Outbox](outbox.md#labels-cade-writes).

### Router

`IHarness.ProjectOf` gives the project of the repository from `harness/projects.json`, see
[Harness](harness.md#router). The list of repositories that the poller reads is operator configuration and the router is
a harness file, so a polled repository can have no project. The issue then gets one comment, `ReadinessComment.NoProject`,
under the purpose `no-project`, and no task. The poller still records the `issues` row, because the comment belongs to it.

### Harness preflight

`HarnessPreflight` in `src/Cade.Application/Intake/` is a class that takes the `IHarness` and every registered
`RunKindDefinition`, and `AddCadeIntake` registers it. Its `Check(repository)` reads every harness file of a repository
and every prompt template, in the order project instructions, verification, sidecars, policy and the template of each
`PromptKind`. Then it reads the project skill of every registered kind in the order of registration, with
`IHarness.ReadSkill` when the shape of the kind says `SkillNeed.Required` and with `IHarness.FindSkill` when it says
`Optional`, see [Harness](harness.md#project-skills). Of the six kinds `ReviewKind` and `PlanKind` require a skill, so
every project needs `review-skill.md` and `plan-skill.md`. `SweepKind` says `Optional`, so a project without
`sweep-skill.md` still takes issues. The other three read none. The three skills are the last reads, in the order review, plan and sweep. Each read validates its file and the first problem throws, so the order decides which problem a
harness with several broken files reports. Three callers run it. `cade enqueue` runs it before it migrates the database,
see [Setup](../operations/setup.md#enqueue-a-task), `IssueIngest` runs it once per repository in every pass, before
it takes any issue, and `NightLoop` runs it before the night of each repository, see [Worker](worker.md#night-loop).

`IssueIngest` first asks `IHarness.ProjectOf`, which reads `harness/projects.json`. A repository without a project is
not checked, so that each of its issues gets the comment of the [Router](#router) section. For any other repository it
runs the check. An `InvalidInputException` of either step, such as a missing `policy.json`, a `verifiers.json` that
breaks a rule or a missing `projects.json`, is logged once as the warning
`Intake of <repository> skipped, harness file problem: <message>` with the message redacted. The ingest then takes no
issue of that repository in that pass, records no `issues` row, posts nothing on the issues and counts nothing. A task
queued from such an issue would fail at its first claim, and the fault is in the operator's harness and not in the
issue, so the issue gets no comment. The closures, failure reports, label repairs and commands of the repository still
run in that pass. The warning repeats at every pass until the file is fixed, and the next pass after the fix takes the
issue. Any other exception, such as a harness file that the worker may not read, fails the whole repository for that
pass as a failed list does, see [Troubleshooting](../operations/troubleshooting.md#an-issue-with-the-start-label-gets-no-task).

### Definition of Ready

An issue is ready when `TaskSpec.Problems` finds nothing. The poller builds the markdown from `# <issue title>`, a blank
line and the body of the issue, so the same parser reads a task file and an issue. An issue form writes each field as
`### <Label>`, which the parser reads like `## <Label>`. The rules and their texts are in
[Task states](task-states.md#task-file-sections). The title also has to pass `TaskTitle`, which refuses control and format
characters, so a title that reverses its own reading in a list is not ready.

`EnqueueAsync` can still refuse a spec that parses. A dependency or a parent that is not a task and a feature that
depends on no spec task throw `InvalidInputException`. The poller turns that message into the one problem of the issue,
for example `Task sample-issue-5 depends on unknown task sample-issue-9.`

A ready issue becomes a task with the source `GitHubIssue`, the base branch of its `IntakeRepository`, priority 0, the
issue number and the labels the issue carries. When the issue carries `agent:needs-spec` or `agent:proposed`, the poller
writes one `remove_labels` action under the purpose `ready` with those of the two that it carries. They are removed once,
because the key of the action is fixed.

An issue with problems gets two actions of its `issues` row in one transaction, `post_comment` and `add_labels` with
`agent:needs-spec`. `ReadinessComment.For` writes the comment. It says that CADE did not start the issue because its task
is not ready, lists the problems as `- <problem>` lines inside a fenced block, and says that CADE checks the issue again
on the next pass. A list too long for one comment is cut by lines, see [Comment budget](#comment-budget).

The purpose of both actions is `ReadinessComment.PurposeFor`, which is `needs-spec-` and the first 12 lowercase hex
digits of the SHA-256 of the problems joined by a line feed. It hashes the problems as they are, so a cut in the comment
does not change the purpose. The key of an action is built from its issue row, its type
and its purpose, and a repeated key is ignored. So a pass that finds the same problems again writes nothing new, and each
distinct list of problems is reported once. An edit that changes the problems gives a new purpose, so the owner gets a new
comment for it. An edit that makes the issue ready makes the task, because the poller parses every owner issue that has
no task on every pass. The list already holds the body, so the check costs no extra request.

### Task ids and references

The task id of an issue is `<project>-issue-<number>`, built by `IssueTaskIds.For`, for example `claushh-issue-12`. The
branch is `agent/<task id>`. The router gives one project per repository, so the id is unique across repositories without
the login of the owner. The external id is `<owner>/<name>#<number>` with the repository in lowercase, because the queue
stores the repository of an issue in lowercase, and `NewTask.ForIssue` builds the id the same way. A task enqueued for
`Zambrzyckii/Claushh#12` and for `zambrzyckii/claushh#12` is one task.

In an issue task, a line `- #12` under `Depends on` and `#12`, `- #12` or a task id as the first line of `Parent` mean
the issue of the same repository. `TaskSpec.Parse` resolves the number with the project of the task's own id, so
`claushh-issue-20` reads `- #12` as `claushh-issue-12`.

### Closed issues

The poller closes the task of an issue that the owner closed. For each task that is not closed and whose issue is not in
the list, it reads the issue. A missing issue or a closed one calls `IIssueLedger.CloseAsync`, and the pass counts a task
only when the call returns `Applied`.

- A task in `queued`, `awaiting_answer`, `awaiting_decision`, `delivered` or `needs_human` closes with the reason
  `issue closed`.
- A task in a leased state or in `delivering` has no way to `closed`, so the call returns `NotApplicable`. The poller reads the
  issue again on the next pass and closes the task once it has left that state.
- An issue that is open but lost the label `agent` changes nothing, because removing a label is too weak a signal to stop
  work.
- An issue that GitHub answers with 404 or 410 (deleted) reads as missing, so `GitHubRepositoryHost.FindIssueAsync`
  returns null and the poller treats it like a closed issue. The task closes with the same reason and under the same state
  rules.
- A closed task keeps its issue row, so an issue that is opened again and still carries the label gives no new task.

### Filed issues and the owner's verdict

The owner judges a [filed finding](#the-filed-finding) on its issue, and `FindingVerdicts` in
`src/Cade.Application/Intake/FiledIssues/FindingVerdicts.cs` records his answer on the `file_finding` decision of the finding.
`IIssueLedger.FiledIssuesAsync` gives the issues of the repository that CADE filed for a finding whose decision is open. A
finding whose `create_issue` action has not finished or has failed has no issue, so it is not among them.

| The filed issue | Verdict |
|---|---|
| Is in the list of the pass, so it is open and carries `agent` | `accepted`, through `AcceptFindingAsync` |
| Is open without `agent` | None yet, the decision stays open |
| Is closed or missing | `rejected`, through `RejectFindingAsync` |

An issue in the list costs no request. When at least one filed issue is not in it, the job lists the open issues with the
label `agent:proposed` that the owner opened, once per pass. A filed issue in that list still waits. Only a filed issue in
neither list costs a `FindIssueAsync`, for example one that is closed or one that lost both labels. The pass reads its list
before the filed issues, so an issue that the outbox files in between is in neither list, reads as open and gets no
verdict.

Each verdict is written once with its time and logged as `Finding <id> accepted with issue <number> of <repository>` or
`Finding <id> rejected with issue <number> of <repository>`. It stays when the
owner changes the issue later. An issue that he closes and opens again with `agent` becomes a task, and its finding stays
`rejected`.

A failed list of the proposals is logged as `The proposed issues of <repository> could not be listed: <message>` with the
message redacted. The accepted verdicts are written before it, the later jobs of the pass still run, and the next pass asks
again.

`IssueIngest` takes an accepted issue like any other issue of the owner, in the same pass when it is ready. The enqueue
links the task to the `issues` row that the outbox wrote, and the ingest writes the removal of `agent:proposed`. An issue
that is not ready keeps the label until it has its task. [Label repair](#label-repair) removes one that is still there.

### Failure reports

A task that stopped in `needs_human` waits for the owner, so the poller tells him why on the issue. The poller reports a
task that is in `needs_human` and whose `IssueTask.FailureReported` is false. It does not matter whether the issue is in
the list of this pass, because the report is about the task.

A task whose `IssueTask.ProposalPending` is true waits for a later pass. Its `create_issue` action has not finished, so
the number of its [proposed epic](#the-proposed-epic) is not known yet. The report follows once the issue exists and names
it. When the action failed for good, the report follows at once and names only an epic of an earlier attempt, if there is
one. For each task to report the poller does these steps.

1. It reads the evidence of the attempt with `IRunEvidenceStore.ReadAttemptAsync(task, attempt)`, given the `TaskKey`. The result is an
   `AttemptEvidence` with the ids of the runs of that attempt by start time, and the latest verification report, the latest
   review verdict, the latest question, the latest accepted split and the problems of the latest refused split that any of
   those runs stored in `runs.result`. A task that never ran, for example one that went to `needs_human` because a task it
   depends on was closed, has attempt 0 and no runs, and its evidence is empty.
2. It builds the comment with `FailureComment.For(statusReason, evidence, proposedSplit)`, given
   `IssueTask.ProposedSplit`, the newest issue that CADE filed to replace the task, or null.
3. It writes two actions of the task with `IOutboxStore.EnqueueForTaskAsync`, `post_comment` with the report on the issue
   and `add_labels` with `agent:awaiting-owner`. The call expects the state `needs_human` and the attempt it read, so it
   writes nothing for a task that has moved on.

`FailureComment.PurposeFor` gives the purpose of both actions. It is `failure-report-` and the Unix seconds of the
`state_since` of the task, so `failure-report-<epoch>`. The key of an action holds the task, the attempt, the
type and the purpose, so one report is written for each waiting period. `IssueTasksAsync` builds the same key to set
`FailureReported`, from the same `FailureComment.PurposeFor`, so the two sides cannot drift. The attempt alone would not be
enough, because it rises only when a worker claims the task. A task that a closed dependency parked, that `cade retry`
queued again and that the merge observer parked again has the same attempt both times, and only `state_since` tells the
two periods apart.

The comment has these parts in this order. A part that has nothing to show is left out.

| Part | Content |
|---|---|
| Opening | `CADE stopped working on this task and needs you.` |
| Reason | the state reason of the task inside a fenced block, or `no reason was recorded` |
| `### Checks that failed` | for each failed rung of the latest report the name of the rung, then its summary and its details together inside one fenced block |
| `### Reviewer` | when the latest verdict requests changes, its reasons as `- <reason>` lines inside a fenced block |
| `### Split problems` | when a plan run of the attempt returned a refused split, every problem of the latest one as `- <problem>` lines inside a fenced block. The state reason names only the first |
| `Runs of this attempt` | the run ids, each in inline code. A run id is lowercase words joined by `-`, so it needs no fence |
| Proposed epic | when `ProposedSplit` is set, `CADE filed #<n> as a proposed epic. Add the label agent to it to run the planner, or close it. Close this issue once the split is on its way.` |
| Closing | `Reply /retry and a hint to start a new attempt with the hint added to the task, or close the issue to stop.` |

The text of the reason, the summaries, the details, the reasons of the reviewer and the split problems comes from the task,
the checks, the agent and a model, so it is untrusted. A summary can hold paths and scenario lines that the agent chose, and
`ItemList.OneLine` strips only `|` and line breaks, so it could hold `@user` or an image link. Only the name of the rung,
which CADE owns, stands outside a fence. Each of them goes inside a block that `CommentText.Fenced` makes, whose fence is longer than any run of
backticks in the text, so the text cannot close the block or start a mention outside it. Each of them is also cut to
`FailureComment.MaxDetailBytes`, which is 8 KiB, with `CommentText.Cut`. A summary and its details are cut together. When
all parts together still exceed `CommentText.MaxBytes`, `FailureComment.For` halves that limit and builds the text again,
down to 64 bytes. That limit holds for every part and starts at 8 KiB, so the report keeps this halving of its own and
does not go through `CommentBudget.Fit`, see [Comment budget](#comment-budget). When the text still does not fit, for
example with thousands of failed rungs, it leaves the evidence out and cuts the reason once, to 16 bytes less than half
the room that a report without a reason and without evidence leaves. So the opening, the proposed epic and the closing line
are never cut, and the comment always stays under the limit that the comment handler enforces, see
[Outbox](outbox.md#handlers). The handler
appends its own marker after that check. The evidence comes from the database, so the report costs
no GitHub request.

`RunEvidenceCodec` reads the stored documents back through the same constructors that built them. A verdict goes through
`ReviewVerdict.TryCreate`, so a document that was edited by hand to request changes without a reason is refused with
`StoredDataException`, and so is a document that is not JSON, holds an unknown status or names a verifier run that is no
run id. `FailureReports.ReadEvidenceAsync` catches exactly that exception, logs it as a failure of the issue and falls back
to the state reason alone, see [Failure modes](#failure-modes).

### Label repair

The poller sets the labels right again from the state of the task, because labels are written by outbox actions and the
owner can change them by hand. The poller reads only labels it already has. The list of the pass holds the labels of each issue, and the list is read before the tasks, so a repair can
only follow a newer state than the labels. The repair applies to a task that is not closed, whose issue is in the list and
whose state is settled. A task in a leased state or in `delivering` is skipped, because the pipeline is about to change
its labels itself.

| State of the task | Labels of the issue | Action | Purpose |
|---|---|---|---|
| `awaiting_answer` or `awaiting_decision` | lacks `agent:awaiting-owner` | `add_labels` | `restore-<epoch>` |
| `needs_human` with its failure report | lacks `agent:awaiting-owner` | `add_labels` | `restore-<epoch>` |
| `needs_human` without its failure report | any | none, because the report adds the label | |
| `queued` or `delivered` | carries `agent:awaiting-owner` | `remove_labels` | `clear-<epoch>` |
| any settled state | carries `agent:needs-spec` | `remove_labels` | `clear-needs-spec` |
| any settled state | carries `agent:proposed` | `remove_labels` | `clear-proposed` |

`<epoch>` is the `state_since` of the task in Unix seconds, from `LabelRepair.Purpose`. A task gets at most one action from
the first four rows and one from each of the last two rows, and all go in one call of `IOutboxStore.EnqueueForTaskAsync` with
the state and the attempt that the pass read, so the call writes nothing for a task that has moved on. The key holds the epoch, so a repair runs at most once for each waiting period. When the owner removes the
label again in the same period, the poller does not restore it again. An add or a remove that repeats a pending one
changes nothing on GitHub. The `delivered` row removes the label from the issue only. The pull request of a delivered task
carries it, see below. `agent:needs-spec` and `agent:proposed` have no epoch, because no state brings them back, so the key
holds the attempt and the purpose only. Each has its own purpose, so a removal of one never hides a removal of the other.

The labels `agent:routine` and `agent:needs-decision` are not repaired, because only the gate result of an attempt knows
which one applies.

#### Pull request repair

The merge observer does the same for `agent:awaiting-owner` on an open pull request, see
[Worker](worker.md#merge-observer). It reads the labels from the `PullRequest` that `PullRequestSnapshotAsync` fetches
anyway, and the state from the open delivery. The pull request of a `delivered` task gets the label back with the purpose
`restore-pr-<epoch>`. The pull request of a task in any other settled state loses it with the purpose `clear-pr-<epoch>`,
for example after `/fix` queued the task again. The target is the pull request number, because GitHub adds labels to a
pull request through the issues API.

### Owner commands

The owner steers a task with comments. The poller reads them for each task that listens and applies at most one command
for a task in a pass. A comment counts only when all of these hold.

| Condition | Why |
|---|---|
| The author id equals the id of the owner | A comment by another user changes nothing, whatever its login. The owner is the user of CADE's own token, see [Who counts as the owner](#who-counts-as-the-owner) |
| `CommandMarker.OwnerText` gives a text for the body, the key of the task and its attempt | CADE's own comments carry its marker, and the owner's token wrote them, so the author check alone would let CADE read itself. A command that the outbox posted for him carries a marker of its own, see below |
| `CreatedAt` is after the `state_since` of the task | A comment written before the task entered its state is no answer to it, see [Why only comments after the state began](#why-only-comments-after-the-state-began) |

A command of the owner can also arrive as a comment that the outbox posted for him, see
[Outbox](outbox.md#idempotency-keys). Such a comment ends with the marker `<!-- cade command=<key> -->`, and the key
names the task and the attempt that the command was sent in. `CommandMarker.OwnerText` gives the body without the lines
of markers when both are those of the task now, and nothing for any other comment with a marker of CADE. So the command
is parsed and applied like a comment that the owner typed, and the text that reaches the spec holds no marker. A command
of an earlier attempt is skipped without a reply.

A `post_owner_comment` action posts a comment of the owner too, see [Outbox](outbox.md#handlers). That comment ends with
the marker of its action, `<!-- cade key=<key> -->`. `CommandMarker.OwnerText` gives nothing for it, so the poller skips
it like every comment of CADE, and it is never an answer or a command.

`OwnerComment.Parse` reads the text that `CommandMarker.OwnerText` gave. The first word of the trimmed text decides, and
the first word ends at the first white space.

| Body | Result |
|---|---|
| Over 8 KiB in UTF-8, `OwnerComment.MaxTextBytes` | `InvalidComment` with `the comment is over 8 KiB`. The check comes first, so it holds for plain text too, and the poller decides below whether it answers |
| First word `/retry` | `RetryComment` with the rest of the body, trimmed, which may be empty |
| First word `/fix` and a rest | `FixComment` with the rest, trimmed |
| First word `/fix` and no rest | `InvalidComment` with `/fix needs a description of the change` |
| First word `/approve` and no rest | `ApproveComment` |
| First word `/approve` and a rest | `InvalidComment` with `/approve takes no argument` |
| First word `/reject` and a rest | `RejectComment` with the rest, trimmed, as the reason |
| First word `/reject` and no rest | `InvalidComment` with `/reject needs a reason` |
| Any other first word that starts with `/`, such as `/merge` or `/retrying` | `UnknownComment` with the word |
| Anything else | `PlainComment` with the trimmed body |

The words are matched exactly, so `/Retry` is unknown and `retry please` is plain text. A plain comment is never a
command, so discussion cannot act.

The state of the task decides where the poller listens and which command it takes.

| State | Where it listens | Command it takes |
|---|---|---|
| `awaiting_answer` | the issue | a plain comment, as the answer |
| `needs_human` | the issue | `/retry` |
| `awaiting_decision` | the issue | `/approve` or `/reject`, when the task has an open split |
| `delivered` with `merge_state` open and a pull request number | the pull request | `/fix` |

A task that the same pass closed because its issue was closed or gone is skipped, so a closing remark gets no reply. A
task whose issue only lost the label `agent` keeps listening. A task in any other state costs no comment request. That
includes a `delivered` task whose pull request was merged or closed, and every leased state. A task in
`awaiting_decision` is listened to whatever it waits for, also a held workflow change, which takes no command. For one
task that listens the poller does these steps.

1. It calls `IRepositoryHost.ListCommentsAsync` once with the time `state_since` minus one minute, and keeps the comments
   that pass the three conditions above, oldest first, by creation time and then by id.
2. For each comment it parses that text and takes the command that the table names for the state. A blank plain comment is
   skipped.
3. A command that the state takes goes to `IIssueLedger.ApplyCommandAsync`, see below. The first one that returns `Applied`
   ends the comments of the task for this pass, because the task no longer listens. The issue ledger records the comment id, so
   a comment returns `AlreadyThere` when it was used before, and the poller does nothing for it.
4. Any other comment that parses to a command gets one reply, see [Replies](#replies). A plain comment in any state but
   `awaiting_answer` gets nothing. That holds for a plain comment over 8 KiB too, such as a long log pasted on the issue
   of a failed task or on a pull request. An invalid comment gets its reply only when its trimmed body starts with `/`
   or the task is in `awaiting_answer`, where a plain comment is an answer.

In `awaiting_decision`, `/approve` and `/reject` first read the split of the task's open `approve_split` decision with
`IIssueLedger.OpenSplitAsync`. A task without one, such as a held workflow change, gets the reply of the wrong place and
nothing else. So does a task in any other state where CADE listens, also an epic in `needs_human` whose proposal was lost,
although its decision is still open.

`ApplyCommandAsync` gets the `OwnerCommand` with the `TaskKey`, the attempt of the pass, the `CommentId`, the kind (`Answer`,
`Retry`, `Fix`, `Approve` or `Reject`), the text and the creation time of the comment. The text of an approve is empty and
the text of a reject is its reason. It also gets the appendix for the spec and two actions that the issue ledger writes in
the same transaction as the move of the task.

| Action | Payload | Purpose |
|---|---|---|
| `remove_labels` | `agent:awaiting-owner` on the issue, or on the pull request for `/fix` | `command-<comment id>` |
| `post_comment` | the acknowledgement of the table below, on the place where the comment was written | `command-<comment id>` |

An approve gets the `create_issue` actions of the split after these two, see [Issues CADE creates](#issues-cade-creates).

The appendix is what `SpecAppendix` builds. Each part starts with a blank line and a `## ` heading, and every line of
text that CADE did not write follows as `> ` and the line. `ForExternalReview` quotes the texts of external reviewers the
same way. A line of the question, the answer, the hint or the request
therefore never starts with `## ` or `### `, and it cannot open a section of the task spec. `TaskSpec` reads the
appended headings as unknown sections, so the kind, the parent and the dependencies of the task stay as they were. A
line break of any style in the text becomes `\n`.

| Command | Appendix |
|---|---|
| Answer | `## Question from the agent` with the quoted question, then `## Answer from the owner (comment <id>)` with the quoted answer |
| Retry | `## Retry hint from the owner (comment <id>)` with the quoted hint, and nothing for an empty hint |
| Fix | `## Changes requested by the owner (comment <id>)` with the quoted request |
| Reject | `## Split rejected by the owner (comment <id>)` with the quoted reason |
| Approve | nothing, the task closes |

The question comes from `IRunEvidenceStore.ReadAttemptAsync`, the latest question of the attempt. The poller reads it only
when it is about to apply an answer. It uses the text `The question was not recorded.` when the attempt holds none, and
also when the stored result cannot be read, which is logged like a failure of the report.

A command applied through `ApplyCommandAsync` queues the task with three more attempts, the rule of `cade retry`, see
[Task queue](task-queue.md#owner-commands). An approve is the exception. It sets the decision to `approved` and closes
the epic task with the reason `split approved`. A reject sets the decision to `rejected` and then queues the task like
the other commands. The next plan run reads the reason in its task, and a task whose split was rejected twice goes to
`needs_human` when it is claimed, see [Task pipeline](task-pipeline.md#epics-and-the-split).

A `/fix` and a `/retry` with text make the continuation of an open pull request the owner's. An answer and a `/retry`
without text leave it what it was, so an external review round goes on with the texts of the reviewers.

#### Replies

`CommandReplies` holds the texts.

| Case | Reply |
|---|---|
| Answer applied | `CADE started a new attempt with your answer added to the task.` |
| Retry applied | `CADE started a new attempt.` |
| Fix applied | `CADE started a fix round on this pull request.` |
| Approve applied | `CADE closed this epic and is opening its issues.` |
| Reject applied | `CADE recorded your reason. It plans this epic again with the reason added, unless this was the second rejection, which stops the epic and asks you to write the issues.` |
| Anything ignored | `CADE ignored this comment, ` and the reason |

An ignored comment gets one `post_comment` on the place where it was written, written with
`IOutboxStore.EnqueueForIssueAsync` for the `issues` row of the task under the purpose `ignored-<comment id>`. The key is
fixed by the comment, so later passes add nothing and each comment is answered once.

| Reason | When |
|---|---|
| `the task is now <state>` | `ApplyCommandAsync` returned `NotApplicable`, because the task moved on or began another attempt after the pass read it. The state is the name that the database uses, for example `needs_human` |
| `<word> is not a command CADE knows, it knows /retry, /fix, /approve and /reject` | `UnknownComment` |
| the reason of the `InvalidComment` | `/fix` or `/reject` without text, `/approve` with text, or a comment over 8 KiB that starts with `/` or that arrives in `awaiting_answer` |
| `/retry works on the issue of a task that needs you` | `/retry` on a pull request, or on the issue of a task that waits for an answer. The reply comes only where CADE listens for that state, which is the issue of a task in `awaiting_answer`, `awaiting_decision` or `needs_human` and the pull request of a `delivered` task whose pull request is open. A `/retry` on any other pull request gets no reply |
| `/fix works on CADE's pull request while it is open` | `/fix` on an issue. The reply comes only where CADE listens, so a `/fix` on the issue of a task in any other state gets no reply |
| `/approve and /reject work on an epic whose split waits for you` | `/approve` or `/reject` where CADE listens and no split waits for the owner, which is every state but `awaiting_decision` and a task in `awaiting_decision` for a held workflow change |

The word of an unknown command is the owner's own text. It has no white space, but it can still hold markdown such as
`/![x](https://host/p.png)`, which would load an image. The poller therefore posts the word through
`CommentText.InlineCode`, a code span whose backtick run is longer than any run in the word, so the word cannot close the
span. A word that starts or ends with a backtick gets one space inside the span on both sides, as CommonMark asks.
GitHub renders no link, image or mention inside a code span. The reply text for an unknown command is a contract of the
comments CADE posts, and the code span is a change of that contract, for example `CADE ignored this comment, `/merge` is
not a command CADE knows, it knows /retry, /fix, /approve and /reject`.

The poller reads conversation comments only, the comments of an issue and the comments in the conversation tab of a pull
request. It never reads review comments on a line of the diff, and it never reads the body of a review.

The external reviewers that the project's `policy.json` lists do not go through this job. The merge observer reads their
comments, reviews and review comments on a delivered pull request once and starts one continuation with them, see
[Task pipeline](task-pipeline.md#the-external-review-round). It writes no `owner_commands` row. The owner's comments on a
pull request keep going through `/fix`, and his account does not belong in that list. A `/fix` that waits when the merge
observer reads the pull request goes first. The observer leaves the review for a later pass, so this job still finds the
task in `delivered` and applies the `/fix`.

#### Why only comments after the state began

A task waits for a new thing each time it enters `awaiting_answer`, `awaiting_decision`, `needs_human` or `delivered`. A comment from before
that is an answer to something else, for example talk on the issue before the agent asked, or a `/retry` that was applied
in an earlier period. The poller compares the creation time of the comment with `state_since`, which the queue, the two ledgers
and the outbox claim set with
`now()` in every statement that moves the task. The comparison is strict, so a comment created at the moment of the change
does not count.

The host filters the list on the update time of a comment, not on its creation time. So a comment that was written long
ago and edited just now comes back in the list, and the creation time decides. An edit never makes an old comment new.
An edit of a comment that was applied returns the same comment id, which the issue ledger refuses a second time, so a comment
acts at most once.

The one minute in the list request is a margin for the other direction. It lets the list include a comment that the host
dated shortly before `state_since`. It does not change the creation check, which is exact. The two clocks that the check
compares are the clock of the database server, which sets `state_since`, and the clock of GitHub, which dates the
comment. A server clock ahead of GitHub's dates `state_since` too late, so an answer written within that lead after the
state change has a creation time before `state_since`. The poller treats it as older and never applies it, and the owner
has to write it again. So the server runs with NTP time.

### Issues CADE creates

An approved split becomes one issue per child. `SplitIssues.ActionsFor` in `src/Cade.Application/Intake/Commands/SplitIssues.cs`
builds one `create_issue` action per child of the open split, in the order of `SplitProposal.CreationOrder`, so every
child comes after the children it depends on. Its payload is a `CreateIssuePayload` with the fields of the child, the
issue of the epic as the parent, the label kind `Start`, the id of the approving comment and the idempotency keys of the
actions of its dependencies. The issue ledger writes the actions with the approve, after the label removal and the
reply, under the task and the attempt of the epic, each with the purpose `child-<position>`. The outbox runs the actions
of one task in seq order, so the issues of the dependencies exist when a child is created, see
[Outbox](outbox.md#handlers).

A child names its dependencies by the keys that the ledger writes. `OwnerCommands` builds the keys and the command from
the same attempt, the one that the pass read in `IssueTask.Attempt`, and the ledger applies the command only while the
task is still at that attempt.

Four rules hold for every issue CADE creates.

| Rule | How |
|---|---|
| The label `agent` comes only from the owner's approval | `CreateIssuePayload` throws `InvalidInputException` with `An issue with the label agent needs the id of the owner's approving comment.` for the label kind `Start` without `ApprovedByCommentId`, also when the payload codec reads a stored payload. `CreateIssueHandler` is the only code that opens an issue with `agent`. On an issue that exists, `StartIssueHandler` adds it, for a click of the owner in the panel |
| A filed finding never carries `agent` | `CreateIssuePayload` throws `InvalidInputException` with `A filed finding carries the label agent:proposed.` for a payload with `Finding` and another label kind than `Proposed`, also when the payload codec reads a stored payload |
| The marker is the first line | The body is `IssueBody.Render` with the marker of the action's key first, before the first heading, where `TaskSpec` reads no section. The handler looks for the marker in the issues by the token's user, in any state and with any label, before it creates one, so a retry after a crash opens no second issue |
| The issue is recorded | The outbox claim inserts the `issues` row with `created_by` `cade` and the approving comment, the replaced task or the finding in the transaction that completes the action, see [Database](database.md#issues) |

The body of a child follows the rendering of the issue form, with the sections `### Goal`, `### Acceptance criteria`,
`### Kind`, `### Area`, `### Out of scope`, `### Parent` and `### Depends on`. The parent is `#<number>` and each
dependency is a line `- #<number>`. The token's user opens the issue, so it is an issue of the owner. The next pass
ingests it like an issue the owner wrote, and the enqueue links the new task to the `issues` row. The row keeps the
creator `cade` and the approving comment in either order of the enqueue and the completion of the action, see
[Database](database.md#issues).

#### The proposed epic

An issue task whose change is still over the size limit after its size round stops in `needs_human`, see
[Task pipeline](task-pipeline.md#fix-policy). The same transition writes one `create_issue` action with the purpose
`proposal`, which `ProposedEpic.ActionFor` in `src/Cade.Application/Intake/Failures/ProposedEpic.cs` builds.

| Field | Value |
|---|---|
| Title | `Split issue #<n> into smaller changes`, which has the same six words for every issue, so it always passes `TaskTitle`. The title of the issue is in the quoted text of the goal |
| Goal | `Issue #<n> is too large for one pull request after a fix round. Plan it as an epic. Its text follows.` and then the spec of the task, every line quoted with `> ` |
| Acceptance criteria | `- Every child fits the size limit of this project` and `- The children together deliver #<n>` |
| Kind | `epic` |
| Parent | the issue of the task's own parent, or none when the task has no parent or the parent is not an issue task |
| Label | `agent:proposed`, from `IssueLabelKind.Proposed`, without an approving comment |
| `ReplacesTask` | the task that stopped |

The quoting is `SpecAppendix.Quoted`, so no heading of the task opens a section of the new issue.
`OutboxMarker.WithoutMarkers` leaves out a line that holds `OutboxMarker.Prefix`. The text of an issue that CADE opened itself, such as a child of a split, starts with
its marker, and `CreateIssueHandler` refuses a body that holds one.

The label `agent:proposed` starts nothing, because the poller lists only issues with the label `agent`. To run the
planner on the issue, the owner adds `agent` on GitHub or uses "Give it to CADE" in the panel. Otherwise he closes the
issue, on GitHub or in the panel. Once the epic has its task, intake removes `agent:proposed`, see
[Label repair](#label-repair) for a removal that failed. The task that stopped stays in `needs_human` until he closes
its issue or replies `/retry`. The key of the action holds the attempt, so a retried task that ends over the limit again
gets a second proposed epic, and `ProposedSplit` names the newest one.

#### The filed finding

A finding with the verdict `file` of a triage becomes an issue for the owner to judge. `FindingFiling.FileAsync` in
`src/Cade.Application/Night/Triage/FindingFiling.cs` takes the accepted answer of the triage, see
[Agent run](agent-run.md#the-answer-of-a-triage). `FindingIssues` in `src/Cade.Application/Night/Triage/FindingIssues.cs` builds
the body and the `create_issue` action, and `IFindingStore.ApplyTriageAsync` writes the verdicts, the decisions and the
actions in one transaction, see [Database](database.md#findings). `TriageRuns` calls `FindingFiling` in the night, after it
saved the answer, see [Worker](worker.md#night-loop).

| Field | Value |
|---|---|
| Title | what the triage wrote, with Anthropic keys masked as described below |
| Kind | what the triage wrote |
| Acceptance criteria, area, out of scope | what the triage wrote, through `CommentText.Inert` |
| Goal | the goal that the triage wrote, through `CommentText.Inert`, a blank line, the line `Finding <id> from the <source> of <yyyy-MM-dd>:` with the UTC date of the finding, a blank line and the finding inside a fence |
| Parent, dependencies | none |
| Label | `agent:proposed`, from `IssueLabelKind.Proposed`, without an approving comment |
| `Finding` | the key of the finding |

The fence holds the text of the finding, then `Path: <path>` and `Evidence:` with the evidence when the finding has them.
An agent wrote all three. `SpecAppendix.Quoted` puts `> ` in front of every line, because `TaskSpec` reads headings and
knows no fence, so a `### Goal` in the text opens no section. `CommentText.Fenced` makes the fence longer than any run of
backticks in the text, so GitHub renders no mention, link or image in it. A path is cut at 4096 bytes. The id stands
without a `#`, which GitHub would turn into a link to an issue.

`OutboxMarker.WithoutMarkers` leaves out every line of the finding with a CADE marker. The fields of the triage stay
Markdown, so `CommentText.Inert` escapes the HTML comments in them and, as far as it can, the tags, the mentions and the
brackets that open a link, an image, a reference definition or a footnote. [Outbox](outbox.md#handlers) lists what it leaves
open. That breaks a CADE marker too and drops no line. The decision keeps the issue as the triage wrote it.

`BodyFor` masks Anthropic keys with `***`, because `CreateIssueHandler` refuses a text for the prefix `sk-ant-` alone and
`SecretSet.Redact` keeps a prefix that too few characters follow. The rules are in `src/Cade.Domain/Secrets/SecretPatterns.cs`.

| Text | What is masked |
|---|---|
| A field of the triage or a part of the finding, with a prefix that at least 20 letters, digits, `_` or `-` follow | the prefix and all of these characters |
| The same, with a prefix that fewer follow | the prefix, the rest of its line and the whole next line, because a line break, a quote or an ellipsis can have split a key. A next line with such a prefix takes one line more |
| The title | everything from the prefix to the next space, so the title stays valid |

The filed issue never holds the prefix, but the rest of a key that is split in another way can still get through. Examples are
a key that is split after 20 or more characters, a rest that stands more than one line below the prefix, and a rest behind a
space in the title. The mask also takes text that is no key, such as the criterion below a line that names the prefix.

Each field and each part of the finding is masked on its own, so no heading that CADE writes is lost. When the mask leaves no
letter and no digit in the goal or in the acceptance criteria, `BodyFor` leaves that field empty and `TriageAnswers.For`
refuses the answer.

`TriageAnswers.For` has already checked this body and the title, see [Agent run](agent-run.md#the-answer-of-a-triage). An
answer whose issue is over `CommentText.MaxBytes`, has a CADE marker in its title or opens a parent or a dependency is
refused, and its findings stay untriaged.

The label starts nothing. The owner starts the issue by adding `agent` on GitHub or with "Make it a task" in the panel.
He rejects it by closing it, also with "Reject the finding". The pass records either as his verdict, see
[Filed issues and the owner's verdict](#filed-issues-and-the-owners-verdict).

### The agent's question

The agent can stop an implement run with a question, see [Task pipeline](task-pipeline.md#questions). The poller takes no
part in posting it. `RunningStage` writes the comment and the label with the transition of the task to
`awaiting_answer`, so the dispatcher sends them like any other outbox action.

| What the owner sees | Source |
|---|---|
| a comment that starts with `The agent stopped to ask a question before it finished the task.`, holds the question inside a fenced block and ends with the instruction to reply on the issue. A comment that would be refused is posted as `QuestionComment.Withheld` instead, with the same first and last line, the reason in place of the question and no question | `QuestionComment.For`, or `QuestionComment.Withheld` through `CommentDraft.Prepare`, written as a `post_comment` with the purpose `question` |
| the label `agent:awaiting-owner` | an `add_labels` with the purpose `question`, and the repair of [Label repair](#label-repair) when the owner removes it |

The fence is longer than any run of backticks in the question, so the text of the agent cannot close it, and GitHub shows
no mention, link, image or issue reference inside it. The comment is checked like every comment that CADE posts, see
[Outbox](outbox.md). `RunningStage` stores the question with `SecretSet.Redact` applied, so a value of
`ISecretStore.Read` and a token of a known shape appear as `***`. It builds the comment from that question and prepares
it with `CommentDraft.Prepare`, which redacts it again and runs the same `CommentChecks.Check` as `PostCommentHandler`.
A comment that would still be refused there, for example because the question holds the marker text of CADE, is replaced
by `QuestionComment.Withheld`, which says that the question could not be shown and why and never holds the question
text. The task reaches `awaiting_answer` in both cases. A question too long for one comment is cut by lines, see
[Comment budget](#comment-budget), so its size never refuses it. A refusal that still happens at the outbox, for example
after the secrets file changed, fails the action for good and skips the pending label action, but only a task in
`delivering` and an epic that lost its split proposal move to `needs_human` by that, so the task would stay in
`awaiting_answer`.

### A held workflow change

The policy gate holds a change under `.github/workflows/` and never pushes it, see
[Trust ladder](trust-ladder.md#workflow-changes). `GatedStage` writes the labels and the comment with the transition of
the task to `awaiting_decision`, so the poller takes no part in posting them.

| What the owner sees | Source |
|---|---|
| a comment that starts with `CADE held this change back, because it changes GitHub Actions workflows, which CADE never pushes.`, holds the patch inside a fenced block in a collapsed `<details>` block and ends with the instruction to close the issue or make the change himself | `WorkflowHoldComment.For`, written as a `post_comment` with the purpose `workflow-hold` |
| the labels `agent:needs-decision` and `agent:awaiting-owner` | an `add_labels` with the purpose `workflow-hold`, and the repair of [Label repair](#label-repair) for `agent:awaiting-owner` |

The task waits until the owner closes the issue, which the poller turns into `closed`, see
[Closed issues](#closed-issues).

The owner replies with a plain comment on the issue. The pass that sees it applies it as an answer, see
[Owner commands](#owner-commands). The appendix of the spec holds the question from `runs.result`, which
`SaveQuestionAsync` stored, so the next attempt reads the question and the answer in its task. A task that came from a
file has no issue. It goes to `needs_human` with the first line of the question in its reason and nothing is posted.

### Comment budget

`PostCommentHandler` refuses a body over `CommentText.MaxBytes`, which is 60 000 bytes, see
[Outbox](outbox.md#handlers). A comment that carries one part of untrusted text therefore cuts that part through
`CommentBudget.Fit` in `src/Cade.Application/Intake/PostedComments/CommentBudget.cs`. The composer gives it a function
that builds the comment with the part cut to a given room by `CommentText.Cut`, which keeps whole lines and ends a cut
part with the line `[cut at <room> bytes]`. A room of 0 leaves the part empty, so the first room is the limit less the
size of the comment with an empty part. The fence around the part is longer than any run of backticks in it, and at
least three, so a part that fits its room can still make the comment too long. Then the room is halved and the comment
is built again, as long as the room is at least 64 bytes. When no such room fits, the part is left empty. The opening
and the closing line are never cut.

| Composer | Part that is cut |
|---|---|
| `GateComment.For` | the fired rules, see [Trust ladder](trust-ladder.md#gate-comment) |
| `WorkflowHoldComment.For` | the patch of the held changes, see [A held workflow change](#a-held-workflow-change) |
| `QuestionComment.For` | the question of the agent, see [The agent's question](#the-agents-question) |
| `ReadinessComment.For` | the list of problems. `ReadinessComment.PurposeFor` hashes the problems as they are, so a cut keeps the purpose and the keys of both actions |
| `EpicLifecycle` | the titles of the children that are not confirmed as opened, each in a code span and not in a fence, see [Task pipeline](task-pipeline.md#the-end-of-an-epic) |

`FailureComment.For` has several parts with one limit for each of them, so it keeps a halving of its own, see
[Failure reports](#failure-reports).

### Request budget

A pass sends one list request for each configured repository, with one request for each page of 100 issues. It sends one
`FindIssueAsync` for each task that is not closed and whose issue is not in the list, and none when every such task is
listed. While a filed issue without a verdict is not in the list, it sends one more list request for the label
`agent:proposed`, and one `FindIssueAsync` for each such issue that is in neither list. It sends the comment list of each task that listens, one request for each page of 100 comments, which covers the tasks in `awaiting_answer` or `needs_human`
and the delivered tasks with an open pull request. A comment or a label that the outbox delivers costs the requests of its
handler. The merge observer reads each open pull request on its own interval, see
[Worker](worker.md#merge-observer). For a project that lists external reviewers it also sends three list requests once for
each pull request, one request for each page of 100, which the formula leaves out. The requests per hour are

```text
3600 / PollSeconds * (repositories + repositories with a waiting filed issue
    + filed issues in neither list + tasks whose issue is not listed + tasks that listen)
  + 3600 / MergePollSeconds * open pull requests
  + the outbox writes
```

With the defaults of 60 seconds for both intervals, one repository, 10 waiting tasks, 10 open pull requests, no
unlisted task and no filed issue without a verdict, that is 60 x 21 + 60 x 10 = 1860 requests an hour, plus the outbox writes. A token of the owner is limited
to 5000 requests an hour, so the budget is under two fifths of it. An open pull request costs 120 requests an hour, 60
for its comments and 60 for the merge observer, and a waiting task costs 60. The budget holds below about 40 open pull
requests or 80 waiting tasks. A task whose issue lost its label costs 60 as well.
The filed issues that wait with `agent:proposed` cost 60 together for each repository, and an open one without both labels
costs 60 of its own.

The [repository copy](repository-copy.md#what-it-costs) draws on the same limit, and the formula and the numbers above leave
it out. With `Cade:RepositoryCopy:PollSeconds` at 60, one repository costs about 122 requests an hour for its lists and
labels while each list fits in one page of 100, and each open pull request of the owner 12 for its checks, or 120 while one of them runs or for ten minutes
after the pull request changed. With one repository and 10 such pull requests that is about 242 more requests an hour, and
1322 while all of them are read on every pass.

## Configuration

`IntakeOptions` binds the section `Cade:Intake`. `AddCadeIntake` validates it when the host starts. The default has no
repository, and then the issue poller, the night loop and the repository copier are not registered. The night loop goes
through the same list, see [Worker](worker.md#night-loop), and so does the copier, see [Repository copy](repository-copy.md).

| Key | Default | Meaning |
|---|---|---|
| `PollSeconds` | 60 | How often `IssuePollerService` runs a pass. It must be at least 30 |
| `Repositories` | empty | The repositories to read, to sweep in the night and, when `Cade:RepositoryCopy:PollSeconds` is above 0, to copy. Each entry has a `Repository` as `<owner>/<name>` and a `BaseBranch`, which is `main` by default |

An environment variable enables a repository, for example `Cade__Intake__Repositories__0__Repository=Zambrzyckii/Claushh`.
[Setup](../operations/setup.md#enable-intake-for-a-repository) has the steps.

| Check | Message |
|---|---|
| `PollSeconds` below 30 | `Cade:Intake:PollSeconds must be at least 30.` |
| A `Repository` that is not `<owner>/<name>` | the message of `RepositoryId.Parse` |
| A `BaseBranch` with whitespace or a control character | the message of `BranchName.Parse` |
| A repository listed twice, whatever the letter case | `Cade:Intake:Repositories lists <repository> twice.` |

## Failure modes

| Situation | What happens |
|---|---|
| The token's user cannot be read | The pass fails, `IssuePollerService` logs `The issue poller loop failed and goes on` and waits `PollSeconds`. The user is read again on the next pass |
| One repository cannot be listed, for example GitHub answers 403 | The poller logs a warning with the redacted message and goes on with the next repository |
| One issue fails, for example the database refuses its text or GitHub fails to read it | The poller logs a warning with the redacted message and goes on with the next issue. The issue is tried again in the next pass |
| The repository has no project | The issue gets one comment and no task. The comment is not repeated |
| A harness file of the repository is missing or breaks a rule, or `projects.json` is missing or invalid | The poller logs `Intake of <repository> skipped, harness file problem: <message>` once per pass and takes no new issue of the repository, and the issue gets no comment. Closures, failure reports, label repairs and commands still run. The next pass after the fix takes the issue |
| The issue has problems | The issue gets one comment and the label for each distinct list of problems, and no task |
| The issue is edited into a ready task | The next pass queues it and writes the removal of `agent:needs-spec` |
| The owner adds `agent` to a proposed epic | The next pass queues the epic and writes the removal of `agent:proposed` |
| The proposed issues of a repository cannot be listed, for example GitHub answers 403 | The poller logs `The proposed issues of <repository> could not be listed: <message>` with the redacted message and goes on with the failure reports. No filed issue is rejected in that pass, and the next pass tries again |
| The issue is closed while its task runs | The task keeps its state, and a later pass closes it |
| The worker stops during a pass | The pass ends at once. Each queue call and each outbox write is one transaction and a repeated outbox key is ignored, so a later pass repeats the work of an issue that has no task and nothing twice |
| The worker stops after a task was queued and before `agent:needs-spec` or `agent:proposed` was removed | The label stays on an issue that has a task, because a later pass skips an issue that has a task. The repair of the next pass removes it, see [Label repair](#label-repair) |
| A task goes to `needs_human` | The next pass writes the failure report and the label once for that waiting period |
| The stored evidence of the attempt cannot be read, for example a verdict that requests changes without a reason | The poller logs the `StoredDataException`, which names the `runs` row, as a failure of the issue and writes the report from the state reason alone, without the evidence. The label is set as for any report. Another failure, such as a lost connection, fails the step for that task and the next pass tries again |
| The owner removes `agent:awaiting-owner` from an issue that waits | The next pass restores it once for that waiting period |
| The comments of one task cannot be read, for example GitHub answers 403 | The poller logs `Intake of issue <number> of <repository> failed` with the redacted message and goes on with the next task. The next pass tries again |
| The owner writes a command and the task moved on before it was applied | `ApplyCommandAsync` returns `NotApplicable`, nothing is written for the command, and the comment gets one reply that names the state |
| The owner writes two commands before a pass | The first one acts. The second one is not read in that pass, and the next pass sees a task that no longer listens |
| The owner's answer is dated before the state change because the clocks differ | The comment is ignored and gets no reply. The owner writes it again |
| The worker stops after a command was applied and before its reply was delivered | The reply is an outbox action written in the transaction of the command, so the dispatcher sends it when the worker starts again |
| The worker stops after GitHub created a child issue and before the outbox recorded it | The retry finds the marker of the action in the issues by the token's user, in any state and with any label, and records that issue, so no second issue is opened |
| The comment with the split proposal of an epic fails for good, for example during an outage of GitHub | The outbox moves the epic from `awaiting_decision` to `needs_human`, and the next pass that reaches GitHub writes the failure report and the label. The owner replies `/retry` to have CADE plan again, see [Outbox](outbox.md#retries-and-failure) |
| A `create_issue` action fails for good, for example the body holds a secret | The action fails and the later pending actions of the epic's attempt are skipped, so the children after it are not opened. The epic stays `closed`, so no failure report is written. The next pass of the merge observer writes one comment on the epic that names the children that are not confirmed as opened, see [Task pipeline](task-pipeline.md#the-end-of-an-epic). When that comment fails for good or is skipped too, no later pass posts it and only the log and the `outbox_actions` rows show the problem |
| The `create_issue` action of a proposed epic fails for good, for example the quoted text is over `CommentText.MaxBytes` | No issue is opened. The task stays in `needs_human`, and the next pass writes its failure report without a line for it |
| The `create_issue` action of a filed finding fails for good, for example GitHub refuses the request or the fifth try fails | No issue is opened. The finding keeps the verdict `file` without an issue and its decision stays open. Only the log and the `outbox_actions` row show the problem |

## Tests

`IssuePollerTests` needs `cade-postgres` and carries the Postgres trait. `IntakeJobsTests`, `ReadinessCommentTests`,
`QuestionCommentTests`, `FailureCommentTests`, `OwnerCommentTests`, `SpecAppendixTests`, `CommandTextTests` and
`IntakeOptionsTests` need nothing. `IntakeJobsTests` builds each job except `FindingVerdicts` alone over fakes of its ports. `IssuePollerTests`
runs the poller on the services of `PipelineFixture`, with a `FakeRepositoryHost`. The fake returns every comment of an issue whatever the `since`
of the request, as a host that filters on update time returns an old comment that was edited, so the poller's own check
of the creation time is what the tests exercise. [Testing](testing.md) says how to run them.

| Test | What it proves |
|---|---|
| `QuestionCommentTests` | the question sits inside the fence of `CommentText.Fenced`, also when it holds a mention, an image, or a run of backticks, the comment ends with the way to answer, and a question that makes the comment exactly `CommentText.MaxBytes` is kept whole while one byte more is cut to fit |
| `Ready_issue_becomes_a_task` | the task `sample-issue-5` with the kind `chore`, the external id `test/sample#5`, the label and the report |
| `Second_pass_creates_no_second_task` | a second pass adds no task |
| `Issue_by_another_author_gives_no_task` | an author with another id and the owner's login gives no task, no `issues` row and no action |
| `Pull_request_with_the_label_gives_no_task` | a pull request with the label gives no task, no `issues` row and no action |
| `Unready_issue_gets_one_comment_and_the_label` | one comment with the problem inside a fence and one label action, and a second pass adds none |
| `Edited_issue_with_other_problems_is_reported_again` | other problems give a second comment |
| `Edited_ready_issue_becomes_a_task_and_loses_the_label` | the edit gives the task and one `remove_labels` of `agent:needs-spec` under the purpose `ready`, and the repair of the next pass adds one under `clear-needs-spec` and no more |
| `Unknown_dependency_is_reported_as_a_problem` | `- #9` without a task 9 names `sample-issue-9` in the comment |
| `Feature_without_a_spec_is_reported_as_a_problem` | a feature that depends on no spec task is not ready |
| `Repository_without_a_project_gets_one_comment` | the text of `ReadinessComment.NoProject` once, and no task |
| `Issue_title_with_a_control_character_is_not_ready` | the title rule of `TaskTitle` is reported |
| `Closed_issue_closes_a_waiting_task` | a `needs_human` task is closed and counted |
| `Closed_issue_closes_a_delivered_task` | a `delivered` task is closed and counted |
| `Deleted_issue_closes_its_task` | an issue that the host reports as missing closes its task |
| `Issue_that_throws_does_not_stop_the_next_one` | an issue whose text the database refuses is skipped and the next issue is queued |
| `Closure_check_that_throws_does_not_stop_the_next_one` | a failing read of one task's issue leaves that task and still closes the next one |
| `Closed_issue_leaves_a_running_task_for_a_later_pass` | a running task is not closed or counted, and the next pass closes it after it left the state |
| `Issue_without_the_label_keeps_its_task` | an open issue without the label changes nothing |
| `Reopened_issue_of_a_closed_task_gives_no_new_task` | the closed task stays the only task |
| `Failing_repository_does_not_stop_the_others` | a repository whose list throws is skipped and the next one is ingested |
| `Needs_human_task_gets_one_failure_report_per_attempt` | two passes write one comment with the key of the attempt and the epoch, and a second failure at attempt 2 writes a second one |
| `Failure_report_follows_a_closed_dependency` | a task in `needs_human` at attempt 0 with no run gets its report with the reason |
| `Failure_report_carries_the_evidence_of_the_attempt` | a failed rung and the run id of the attempt appear in the comment |
| `Failure_report_is_written_even_when_the_issue_is_not_listed` | the report does not need the issue in the list |
| `Failure_report_with_unreadable_evidence_falls_back_to_the_reason` | a tampered verdict still gives a report with the reason and no evidence, with its label, and the next task is reported too |
| `Corrupt_stored_evidence_falls_back_to_the_state_reason` | a stored report whose verifier run is no run id gives a report with the reason and without the failed checks or the run ids |
| `Waiting_task_gets_its_label_back`, `Every_waiting_state_gets_its_label_back` | `awaiting_answer` and `awaiting_decision` get one `add_labels` with the key `restore-<epoch>` |
| `Waiting_task_that_has_its_label_gets_no_action` | a waiting task whose issue carries the label gets no action |
| `Needs_human_task_gets_the_label_back_after_its_report` | a task in `needs_human` gets no restore in the pass that writes its report, and one in the next pass |
| `Task_that_does_not_wait_loses_the_label`, `Delivered_task_loses_the_issue_label` | `queued` and `delivered` tasks get one `remove_labels` with the key `clear-<epoch>` |
| `Task_in_a_leased_state_or_delivering_is_not_repaired` | the five leased states and `delivering` get no repair, even when the issue carries both labels |
| `Issue_with_a_task_loses_needs_spec` | one `remove_labels` of `agent:needs-spec` with the key `clear-needs-spec`, and a second pass adds none |
| `Repair_runs_once_per_waiting_period` | two passes write one restore, and a new `state_since` writes a second |
| `Repair_leaves_a_task_whose_issue_is_not_listed` | an issue without the label `agent` is not repaired |
| `Owner_answer_requeues_with_the_question_and_answer` | an answer queues the task with three more attempts, ends the spec with the quoted question and answer, records the command and writes the `remove_labels` and `post_comment` actions under `command-<id>` |
| `Answer_without_a_recorded_question_says_so` | the appendix holds `The question was not recorded.` |
| `Comment_older_than_the_waiting_state_is_not_an_answer`, `Comment_created_at_the_state_change_is_not_an_answer` | a comment that the list returns although it was created before or at `state_since`, as an edited old comment is, changes nothing and gets no reply |
| `Comments_are_listed_from_a_minute_before_the_waiting_state` | the `since` of the list is `state_since` minus one minute |
| `Comment_by_another_user_is_ignored` | an author with another id and the owner's login changes nothing and gets no reply |
| `Comment_with_the_cade_marker_is_ignored` | a comment of the owner's account that holds the marker changes nothing |
| `A_command_of_the_panel_is_applied_without_its_marker` | a comment with the marker of a `post_command` key of the task and its attempt is applied as the answer without the line of the marker, and the spec holds no `<!-- cade` |
| `A_command_of_an_older_attempt_is_skipped` | the same comment with a key of the attempt before applies no command and writes no reply |
| `Retry_command_requeues_with_its_hint`, `Retry_without_a_hint_adds_nothing_to_the_spec` | `/retry` queues a `needs_human` task and appends the hint, or nothing for an empty hint |
| `Broken_harness_still_applies_commands` | with a `policy.json` that breaks a rule, a queued task whose issue is gone is closed, the `needs_human` task gets its failure report, an `awaiting_answer` task whose issue lacks `agent:awaiting-owner` gets its `restore` label repair and `/retry` still queues the `needs_human` task, while a new ready issue gets no task and no `issues` row and the report counts one closure and nothing else |
| `Unreadable_harness_file_skips_every_job_of_the_repository` | with the tasks, issues and `/retry` of the row above, a `policy.json` that is a dangling link makes `HarnessPreflight.Check` throw an `IOException` that is not an `InvalidInputException`, so the pass runs none of the six jobs of the repository. The report counts nothing, the new issue gets no task and no `issues` row, the task whose issue is gone stays `queued`, the `needs_human` task stays `needs_human` with no command applied, no outbox action is written, and the log holds one `Intake of test/sample failed: <message>` line and no `harness file problem` line |
| `Fix_command_on_the_pull_request_requeues_a_delivered_task` | `/fix` on the pull request queues the task, appends the request, and removes the label and replies on the pull request |
| `Fix_command_on_the_issue_gets_one_reply_and_changes_nothing`, `Retry_on_the_pull_request_gets_one_reply_there`, `Retry_while_waiting_for_an_answer_gets_one_reply` | a command in the wrong place gets one reply with its reason, also after two passes |
| `Unknown_command_gets_one_reply`, `Invalid_fix_gets_one_reply_on_the_pull_request` | the reply names the word inside a code span, or the invalid reason |
| `Unknown_command_word_is_posted_as_inline_code`, `Unknown_command_word_with_backticks_cannot_close_its_code_span` | an image link or a backtick in the word stays inside the code span |
| `Oversize_plain_comment_gets_no_reply_on_a_failed_task`, `Oversize_plain_comment_gets_no_reply_on_the_pull_request`, `Oversize_answer_gets_one_reply`, `Oversize_command_gets_one_reply_in_every_listening_state` | a body over 8 KiB is answered only when it starts with `/` or the task waits for an answer |
| `Closing_remark_on_a_closed_issue_gets_no_reply`, `Task_whose_issue_lost_the_label_keeps_listening` | a task closed in the pass is not read, and an unlisted open task is |
| `Plain_comment_on_a_failed_task_gets_no_reply`, `Plain_comment_on_the_pull_request_gets_no_reply` | plain text outside `awaiting_answer` gets nothing |
| `Only_the_first_command_of_a_pass_acts`, `Comments_are_taken_oldest_first` | the first comment by creation time acts and the second is neither applied nor answered |
| `Edited_comment_acts_once` | the same comment id returned again after the task waits once more adds no row and no action |
| `Command_on_a_task_that_moved_on_gets_a_reply_with_its_state`, `Command_on_a_task_that_started_another_attempt_is_not_applied` | a `NotApplicable` result gets the reply `the task is now <state>` and records nothing |
| `Task_that_does_not_listen_costs_no_comment_request`, `Delivered_task_with_a_finished_pull_request_is_not_listened_to` | no comment list for `queued`, `delivering`, `closed` and for a delivered task whose pull request is merged or closed |
| `Failing_comment_list_does_not_stop_the_next_task` | a failing list for one task still lets the next task apply its answer |
| `IssueIngest_enqueues_a_ready_issue` | `IssueIngest` records the issue, queues the task `sample-issue-5` with the external id `test/sample#5`, logs it and counts it as enqueued |
| `One_failing_issue_does_not_stop_the_others` | an issue whose step throws is logged once with the redacted message and counts in `Issues` only, and the next issue is still queued |
| `Broken_harness_skips_ingest_of_the_repository` | an `InvalidInputException` of a harness read gives zero counts, no task, no `issues` row, no comment and one warning `Intake of test/sample skipped, harness file problem: <message>` with the secret redacted |
| `Missing_project_still_comments_on_the_issue` | a repository without a project, whose every harness read throws, is not checked, so its issue still gets the `no-project` comment and no warning is logged |
| `OwnerCommands_applies_a_retry` | `OwnerCommands` lists the comments from a minute before `state_since` and applies `/retry` with its hint, its appendix and the two actions under `command-<id>` |
| `FailureReports_posts_once_per_waiting_period` | `FailureReports` writes the report and the label under `failure-report-<epoch>`, nothing once the report is recorded, and a new pair for a new `state_since` |
| `LabelRepairs_restores_awaiting_owner` | `LabelRepairs` writes one `add_labels` of `agent:awaiting-owner` under `restore-<epoch>` for a task in `awaiting_answer` whose issue lacks it |
| `IssueClosures_closes_the_task_of_a_closed_issue` | `IssueClosures` closes the task of a closed issue, returns its key and logs the closure |
| `Retry_takes_the_rest_as_its_hint`, `Fix_needs_a_request`, `Unknown_slash_word_is_unknown`, `Plain_text_is_plain`, `Similar_word_is_not_a_command`, `Text_over_8_KiB_is_invalid` | the grammar of `OwnerComment.Parse`, including the byte limit at its edge |
| `A_composed_command_parses_to_its_kind` | `CommandText.Compose` gives for each of the five kinds a comment that `OwnerComment.Parse` reads as that kind with the trimmed text, and an approval takes no text |
| `A_text_the_poller_would_misread_is_refused` | an empty answer, fix or rejection, an answer that starts with a slash, a text with a CADE marker and a text over 8 KiB are refused, each with its own sentence |
| `Answer_quotes_question_and_answer`, `Empty_retry_hint_adds_nothing`, `Headings_name_the_comment` | the text of each `SpecAppendix` part |
| `Quoted_heading_cannot_open_a_section`, `Retry_and_fix_text_cannot_open_a_section_either`, `Text_without_a_trailing_newline_still_starts_a_new_line` | text with `## Kind` or `### Depends on` lines leaves the parsed kind and dependencies of the spec unchanged, and each part starts on its own line |
| `Comment_lists_every_problem_inside_a_fence` | the text of `ReadinessComment.For` |
| `Readiness_comment_at_the_limit_fits` | a problem that makes the comment exactly `CommentText.MaxBytes` is kept whole, and one byte more is cut to fit with the closing line kept |
| `Purpose_depends_only_on_the_problems` | equal lists give equal purposes, different or reordered lists different ones, and each follows the task id rule |
| `Poll_interval_must_be_at_least_30`, `Repository_must_be_owner_and_name`, `Repository_listed_twice_is_rejected` | the three checks of the table above, through the composed host with exit code 3 |
| `Intake_and_night_loops_are_registered_only_with_repositories` | `AddCommand` registers `IssuePollerService` and `NightLoopService` for `worker` with a repository and not without one |
