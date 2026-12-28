# Task pipeline

## Purpose

The task pipeline walks one claimed attempt of a task through its leased states. `TaskPipeline` in
`src/Cade.Application/Tasks/TaskPipeline.cs` runs one `ITaskStage` for each state, moves the task with fenced writes to
the queue and, in the transition to `delivering`, writes the push, the pull request and the gate labels and comment as
outbox actions. The pipeline does not push and does not open a pull request. The implement run ends with the outcome `Committed` after the secret
scan, and `OutboxDispatcher` delivers the commit later, see [Outbox](outbox.md). The queue slots of the worker call the
pipeline for each claim, see [Worker](worker.md). The states and their transitions are in
[Task states](task-states.md), and the run that the first stage starts is in [Overview](overview.md).

## How it works

```mermaid
flowchart TD
    C[Claim from the queue] --> P[TaskPipeline.RunAsync]
    P --> R[running, RunningStage]
    R -->|Committed| V[verifying, VerifyingStage]
    V -->|passed or recorded only| W[reviewing, ReviewingStage]
    V -->|failed, rounds left| F[fixing, FixingStage]
    F --> V
    W -->|request_changes, rounds left| F
    W -->|approve| G[gated, GatedStage]
    G -->|DeliverAsync with DeliveryActions.For| D[delivering, push, pull request and gate actions and the proposal written]
    G -->|workflow change of an issue task| Y[awaiting_decision, labels and patch comment written]
    R -->|question of an issue task| A[awaiting_answer, comment and label written]
    R -->|split of an epic| Z[awaiting_decision, proposal comment, label and approve_split decision written]
    R -. NoChanges, AgentFailed, TimedOut, SecretDetected, BranchMoved, error after the agent .-> H[needs_human]
    R -. question of a file task .-> H
    G -. workflow change of a file task, invalid policy .-> H
    V -. no rounds left, error .-> H
    V -. size rung failed again after the size round, with a create_issue action for an issue task .-> H
    W -. no rounds left, no verdict, error .-> H
    F -. fix run did not commit, error .-> H
    R -. error before the agent .-> Q[queued, or needs_human at the attempt limit]
    R -. stop .-> S[queued, no attempt spent]
    V -. stop .-> S
    W -. stop .-> S
    F -. stop .-> S
    P -. LeaseLostException .-> N[returns null, nothing more is written]
    P -. EnvironmentException .-> E[queued for a transient failure, needs_human for the other categories]
```

`RunAsync(claim, ct)` creates an `Attempt` and builds the redactor of the attempt with `SecretRedaction.For`, which
loads the secrets once through `ISecretStore.TryRead`. When they cannot be loaded, the redactor replaces every text with
the fallback `reason redacted because the secrets could not be loaded`. Then it starts in `running` and repeats these
actions while the state is leased, which `TaskState.IsLeased` tests.

1. It takes the stage whose `State` is the state. A leased state with no stage throws `InvalidOperationException`.
2. It runs the stage and gets a `StageResult`, which is one of the cases `Transition`, `Requeue`, `Deliver`,
   `Propose` and `Cancelled`. It redacts the reason with the redactor of the attempt before it writes it. The exception is a stop, which writes the constant reason
   `attempt cancelled` as it is. That holds for a stage that returns `StageResult.Cancelled` (step 3) and for an
   `OperationCanceledException` that reaches the pipeline while the token is cancelled.
3. It switches on the case. A `Cancelled` result while the token is not cancelled calls `ITaskQueue.RequeueAsync` with
   `spendsAttempt` true, so a stage that returns it for its own reason spends the attempt like any other retry. Every
   other `Requeue` calls `ITaskQueue.RequeueAsync` with its `Delay` and its `SpendsAttempt`. That includes `Cancelled`
   under a stop, whose `SpendsAttempt` is false. Each call returns the state the queue reports.
4. `Deliver` calls `ITaskQueue.DeliverAsync` with the proposal of the attempt and the
   actions of `DeliveryActions.For`. `Propose` calls `ITaskQueue.ProposeSplitAsync` with its split, its redacted reason
   and its actions, see [Epics and the split](#epics-and-the-split). `Transition` calls `ITaskQueue.TransitionAsync` with its
   `Actions`, which is empty unless the stage wrote some, see [Questions](#questions) and
   [The gated stage](#the-gated-stage). Any other case throws `InvalidOperationException`.

The constructor of `Transition` throws `ArgumentException` for the next state `queued` or `delivering`, because those
states have cases of their own, so only a transition carries actions. A stage builds its result while it runs, so the
exception goes to the handler of the pipeline, and after the agent started the task ends in `needs_human` with
`orchestrator error: <message>`.

It returns the state it left the task in, or `null` when the lease was lost. Claiming the task and keeping its lease
alive belong to the caller, not to the pipeline. `QueueWorker` claims, starts a `LeaseKeeper` and passes the token of
the keeper, see [Worker](worker.md#slots-and-leases).

### Stages

`ITaskStage` has its `State` and `RunAsync(attempt, ct)`. `AddCadeApplication` registers five.

| State | Stage | What it does | Next state |
|---|---|---|---|
| `running` | `RunningStage` | runs `RunService` with an `ImplementRequest` for the task, or with a `ContinueRequest` that continues the open pull request, see [Continuing a pull request](#continuing-a-pull-request). It keeps the `RunReport` on the attempt and reads the question file of the run. For an epic task it runs a `PlanRequest` instead, see [Epics and the split](#epics-and-the-split) | `awaiting_answer` or `needs_human` for a question, see [Questions](#questions), by `PlanTransitions.For` for an epic, otherwise by `ImplementTransitions.For`, see below |
| `verifying` | `VerifyingStage` | compares the base commit with the head commit, runs the project checks in a verifier run, evaluates the ladder and stores the report. On a continuation it first checks that the head holds the last pushed commit | by `FixPolicy.AfterVerification`, or `needs_human` when the head does not hold it |
| `reviewing` | `ReviewingStage` | runs a review run over the diff and the handoff and stores the verdict | by `FixPolicy.AfterReview` |
| `fixing` | `FixingStage` | runs a fix run that continues from the head commit with the fix brief | `verifying`, `needs_human` when the run did not commit, or `queued` after a cancel |
| `gated` | `GatedStage` | evaluates the policy gate over the verified change set, holds a workflow change, or sets the proposal and adds the note `Policy gate`, see [The gated stage](#the-gated-stage) | `delivering`, `awaiting_decision` or `needs_human` |

`Attempt` in `src/Cade.Application/Tasks/Attempt.cs` wraps the `Claim`. It exposes the `QueuedTask` and the `Lease`, and
it holds the `RunReport` of the running stage, the list of `StageNote` values and the state of the ladder.

| Member | Meaning |
|---|---|
| `Fixes` | the reports of the committed fix runs, in order |
| `LatestRun` | the last of `Fixes`, or the implement report when there is none. It is the run whose commit is verified, reviewed and delivered |
| `Start` | the `AttemptStart` of the task, decided when the task was claimed, see [Continuing a pull request](#continuing-a-pull-request). Only `ContinuePullRequest` makes the attempt a continuation. `NextSequence(kind, round)` is the run sequence of a round, the round plus one for a fix round of a continuation, and `MakesProposal` is false only on a continuation whose `Source` is `Owner` |
| `OwnChanges` | what the agent changed in this attempt, set by `VerifyingStage` next to `Changes`. On a continuation it is the change from `StartCommit` to the head, otherwise it is the same `ChangeSet` as `Changes`. The size limit, the integrity rules and the workflow hold read it |
| `StartCommit` | the base commit of the workspace of the implement run. On a continuation that is the branch tip, with the owner's commits. It throws `InvalidOperationException` with `The attempt has no implement workspace, an earlier stage must record it.` when there is no implement workspace |
| `PullRequestBase` | the merge base of the branch and the base branch, set by `RunningStage` after a continuation committed |
| `BaseCommit` | `PullRequestBase` when it is set, otherwise `StartCommit`. Every comparison of the ladder, the reviewer and the pull request body starts here |
| `FixRounds`, `Verifications`, `Reviews` | how many fix runs, verifier runs and review runs the attempt started. They give the `Round` of the next `FixRequest` and `ReviewRequest` and the `Sequence` of the next verifier run |
| `SizeRoundUsed` | true after a fix round that was started because of the size limit |
| `FixBrief` | the text for the next fix run, set by the stage that decided on the round and cleared by `FixingStage` |
| `Changes`, `Verification`, `Verdict` | the `ChangeSet` of the last verification, its `VerificationReport` and the last `ReviewVerdict` |
| `ReviewRun` | the id of the review run that produced `Verdict`, set by `ReviewingStage` after it saved the verdict |
| `Gate`, `Proposal` | the `GateResult` and the `MergeProposal` that `GatedStage` sets. `DeliveryActions.For` reads `Gate`, and `DeliverAsync` reads `Proposal` |
| `RequiredImplement`, `RequiredLatestRun`, `RequiredCommit`, `RequiredFixBrief`, `RequiredChanges`, `RequiredOwnChanges`, `RequiredVerification`, `RequiredVerdict`, `RequiredReviewRun`, `RequiredGate` | the fact without `null`, for a stage that needs it. Each throws `InvalidOperationException` with `The attempt has no <fact>, an earlier stage must record it.` when the fact is missing. `RequiredCommit` is the commit of `LatestRun` |

`AgentStarted` is true when the record of the implement report has an agent result. `StageResult` is an abstract record
with nested cases. `StageResult.Transition(Next, Reason, Actions)`
moves on, and `StageResult.Requeue(Reason, Delay, SpendsAttempt)` asks for the task to be queued again. The
`Actions` of a transition are a list of `NewOutboxAction` that the pipeline writes in the same transaction as the
transition, and a transition built from the next state and a reason alone has none. `StageResult.Deliver` moves the
task from `gated` to `delivering`. `StageResult.Propose(Split, Reason, Actions)` moves the task from `running` to
`awaiting_decision` and records its `SplitDecision` as an open `approve_split` decision. `StageResult.Cancelled` is
the requeue with the reason `attempt cancelled`, no delay and `SpendsAttempt` false. The pipeline turns it into a stop that spends no attempt when its
token is cancelled, see [Cancellation and lost leases](#cancellation-and-lost-leases).

The notes reach the pull request body. `DeliveryActions.For` passes `LadderNotes.For(attempt)` followed by `attempt.Notes`
to `PullRequestBody.Build` together with the issue number of the task and `attempt.Changes`. It writes one row `| <Stage> | <Result> |` for each note after the row of the cost. The
same method writes the row `| Runtime | <runtime> |` after the row of the image.

`RunningStage` lets an exception from the preparation of the run, such as a missing harness file for the repository,
reach the pipeline. The run does not exist then and no agent started, so the pipeline requeues the task with the
redacted reason `orchestrator error before the agent: <message>` and a delay of 60 seconds, like any other stage error
that is no `EnvironmentException`, see [The error handler](#the-error-handler). A prompt over the byte limit is no
exception. `RunService` returns `RunServiceResult.OversizedPrompt`, and `RunningStage` returns the same requeue with the
problem as the message. The pipeline therefore logs no `Attempt of task <id> failed in state Running` warning for it.

### Run step lists

`RunPipeline` runs the steps of one run. It takes every `RunKindDefinition`, resolves the one that serves the request of
the run with `RunKindDefinition.For` and runs its `Steps`. `AddCadeApplication` registers six definitions, one from each
folder of `src/Cade.Application/Runs/Kinds`, one `AddRunKind<T>` line each.

| Definition | Serves | Records | Profile | Prompt kind | Shape | Steps |
|---|---|---|---|---|---|---|
| `ImplementKind` | `ImplementRequest` | `RunKind.Implement` | `Cade:Agent` | `Implement` | workspace and sidecars, no answer, no skill | the six below |
| `FixKind` | `FixRequest`, `ContinueRequest` | `RunKind.Fix` | `Cade:Agent` | `Fix`, `Continue` | as `ImplementKind` | the list of `ImplementKind` |
| `ReviewKind` | `ReviewRequest` | `RunKind.Review` | `Cade:Review` | `Review` | no workspace, no sidecars, the answer `Verdict`, the review skill required | `AnswerStep` |
| `PlanKind` | `PlanRequest` | `RunKind.Plan` | `Cade:Plan` | `Plan` | workspace, no sidecars, the answer `Split`, the plan skill required | `CreateWorkspaceStep`, `AnswerStep` |
| `SweepKind` | `SweepRequest` | `RunKind.Sweep` | `Cade:Sweep` | `Sweep` | workspace, no sidecars, no answer, the sweep skill optional | `CreateWorkspaceStep`, `RunAgentStep`, `FinishSweptStep` |
| `TriageKind` | `TriageRequest` | `RunKind.Triage` | `Cade:Triage` | `Triage` | workspace, no sidecars, the answer `Triage`, no skill | `CreateWorkspaceStep`, `AnswerStep` |

The steps of `ImplementKind` are these.

| Order | Step | Ends the run with |
|---|---|---|
| 1 | `CreateWorkspaceStep` | `BranchMoved` when the branch of a continued pull request no longer exists on the remote, when it no longer holds the last pushed commit because the mirror does not know that commit or the tip is neither that commit nor a descendant of it, or when git cannot find a branch, commit or object while the workspace store creates the workspace, see [Continuing a pull request](#continuing-a-pull-request) |
| 2 | `RunAgentStep` | `TimedOut`, or `AgentFailed` when the agent did not finish cleanly |
| 3 | `KeepDocumentStep` | Nothing. It records how a [document of the agent](run-records.md#the-document-of-an-agent) ended |
| 4 | `CommitChangesStep` | `NoChanges` when the tree equals the base |
| 5 | `ScanCommitStep` | `SecretDetected` |
| 6 | `FinishCommittedStep` | `Committed` |

`FixKind` takes the very list of `ImplementKind`, so a fix run has the same six steps. `CreateWorkspaceStep` starts the
workspace with the `Origin` of the request, `WorkspaceOrigin.FromWorkspace` at the head commit of the attempt for a
`FixRequest`, and `FromBranch` at the branch of the open pull request for a `ContinueRequest`, see
[Agent run](agent-run.md#fix-runs). A request without an origin is a bug there, and the step
throws `InvalidOperationException` with `The run request <request type> has no workspace origin.` The review list has one
step, `AnswerStep`, which `ReviewKind` builds with the outcome `Reviewed` and ends the run with `TimedOut`, `AgentFailed`
or `Reviewed`, see [Agent run](agent-run.md#review-runs). The plan list starts the workspace from the base branch with
`CreateWorkspaceStep` and ends with `AnswerStep`, which `PlanKind` builds with the outcome `Planned`. It holds no step
that commits, scans or pushes, so a plan run never leaves a commit, see [Agent run](agent-run.md#plan-runs).
`RunningStage` sends the `PlanRequest` of an epic task, see [Epics and the split](#epics-and-the-split). The sweep list
starts the same way, runs the agent with a handoff folder and ends with `FinishSweptStep`, which gives `Swept`. It holds no
step that commits, scans or pushes either, see [Agent run](agent-run.md#sweep-runs). The triage
list has the steps of the plan list, and `TriageKind` builds its `AnswerStep` with the outcome `Triaged`, see
[Agent run](agent-run.md#triage-runs). A sweep and a triage belong to a job and not to a task, so no stage of this pipeline
sends a `SweepRequest` or a `TriageRequest`.

A request that no registered definition serves is a bug. `RunKindDefinition.For` throws `InvalidOperationException` with
`No run kind definition is registered for <request type>.`, and `RunPreparation` resolves the definition before the run
exists. Each definition is built once, so a new run kind adds a request case, a definition and an `ITaskStage` without a
change to `RunPipeline`. The last step of a list must finish the run, as before. The full checklist of a new kind is in
[Agent run](agent-run.md#adding-a-run-kind).

### Verifying, reviewing and fixing

The three stages share the attempt and the head run. The comparison range of every rung and of the reviewer is
`Attempt.BaseCommit` to the head commit, so it holds every fix commit. On a continuation `BaseCommit` is the merge base,
and the size limit and the integrity rules judge another range, see [Continuing a pull request](#continuing-a-pull-request). The stages read a handoff with `IHandoffStore.Read`
only after `RunService` returned for the run that wrote it, see [Harness](harness.md#the-handoff).

| Stage | Order of work |
|---|---|
| `VerifyingStage` | reads `verifiers.json` and `sidecars.json`, compares the base and head commits with `IWorkspaceGit.Compare`, reads the pending scenarios file at both commits when the project has a `specification`, counts the verifier run, runs `VerifierRunner`, evaluates `VerificationLadder`, redacts the report with `ISecretStore` (summaries, details and fired entries), stores it on the head run with `IRunEvidenceStore.SaveVerificationAsync`, keeps `Changes` and `Verification` on the attempt and applies `FixPolicy.AfterVerification` |
| `ReviewingStage` | builds `ReviewDiff.Prepare` from `Changes`, the ignored globs of the size limit and the `review` rules of `verifiers.json`, with a summary of each covered package lock file that it reads with `IWorkspaceGit.ReadFile` at the base and the head commit and compares with `IPackageLockReader`, ends the attempt in `needs_human` without a review when the diff had to be cut, counts the review, reads the handoff of the head run, runs `RunService` with a review request, redacts the verdict with `ISecretStore` (reasons, finding texts and paths), stores it with `IRunEvidenceStore.SaveVerdictAsync`, records its findings with `IFindingStore.RecordAsync`, keeps the verdict on the attempt and applies `FixPolicy.AfterReview` |
| `FixingStage` | counts the fix round, reads the handoff of the head run, runs `RunService` with a fix request that holds the head workspace, the head commit and the brief, adds the committed report to `Fixes`, releases the git directory of the superseded head and clears the brief. The run sequence is the round, or the round plus one on a continuation, see [Continuing a pull request](#continuing-a-pull-request) |

The findings of a verdict are what the reviewer saw outside the scope of the task, and they never change the decision about
the task. `ReviewingStage` writes one row of the table `findings` for each, with the review run, the task and the redacted
text and path, see [Database](database.md#findings). A verdict without findings writes nothing. A failure to record them is
logged as the warning `The findings of review run <run id> were not recorded: <message>`, with the message redacted, and
the stage goes on, because a lost finding costs less than a lost review. A stop of the worker still ends the attempt there.

`FollowUpTransitions.TryFail(report, label, out failure)` wins in the reviewing and fixing stages. The label is `review <n>` or `fix round <n>`.
A run that did not commit, or a review run with no verdict, therefore ends the attempt in `needs_human` or requeues it
after a cancel, and spends no further fix round. An `InvalidInputException` from the preparation of the run, for example a
missing harness file, gives `needs_human` with `orchestrator error before review <n>: <message>` or
`orchestrator error before fix round <n>: <message>`. A prompt over the byte limit comes back as
`RunServiceResult.OversizedPrompt` and gives the same reason with its problem as the message. Any other exception ends
the attempt in the pipeline handler. When it is no `EnvironmentException`, that is `needs_human` with
`orchestrator error: <message>` because the agent has started, see [The error handler](#the-error-handler).

#### Fix policy

`FixPolicy` in `src/Cade.Application/Tasks/FixPolicy.cs` holds the rule. `FixPolicy.MaxRounds` is 2, and one fix round
count serves both reasons, so a failed rung and a reviewer request share the two rounds. `AfterVerification` returns a
`FixPolicyResult`, which is `StartFix` with the brief and whether the round answers the size limit, `Stop` with the
`StageResult`, or `StopOversize` with the reason. The stage moves to `fixing` on `StartFix` and returns the `StageResult`
of `Stop`, a `Transition`. `StopOversize` is the second row below. The first matching row wins.

| Report | Next state | Reason |
|---|---|---|
| no rung `Failed` | `reviewing` | none |
| the `Size limit` rung failed and a size round was used | `needs_human` | `change is over the size limit after a fix round, split the task: <size summary>` |
| `FixRounds` is 2 or more | `needs_human` | `verification failed after 2 fix rounds: <first failed rung>: <its summary>` |
| otherwise | `fixing` | none, the brief is `FixBriefs.For(report)` |

On `StopOversize` the `VerifyingStage` returns a `Transition` to `needs_human` with the reason. For an issue task the
transition also writes one `create_issue` action from `ProposedEpic.ActionFor`, with the purpose `proposal`, so CADE files
an issue of kind `epic` with the label `agent:proposed` that quotes the text of the task, see
[Intake](intake.md#the-proposed-epic). A file task has no issue to replace, so its transition writes no action. The policy
only names the case, because it does not know the issue of the task.

A rung that is only `Recorded`, such as the integrity rung, does not fail the report. `AfterReview` sends an approval to
`gated`. A request for changes goes to `needs_human` with `reviewer requested changes after 2 fix rounds: <first reason>`
when `FixRounds` is 2 or more, and to `fixing` with `FixBriefs.For(verdict)` otherwise. A reason in a task reason has every
control character, a line break included, replaced by a space and is cut to 200 characters.

`FixBriefs` in the same folder builds the text of the fix run. For a report it writes `## <rung>`, a blank line, the
summary of the rung and, when the details differ from the summary, a blank line and the details, for every failed rung
in ladder order, with a blank line between rungs. The summary leads because a check that failed inside `cade-check`
has no output, so its summary and exit code are all the fix run can read. For a verdict it writes `## Review`, the line
`The reviewer asked for these changes.` and one `- <reason>` line for each reason. Both forms go through
`Text.WholeLines` with `FixBriefs.MaxBytes` of 24 KiB and end with `[brief truncated]` when they were cut. The briefs of a
continuation come from `ForOwnerRequest` and `ForExternalReview`, see
[Continuing a pull request](#continuing-a-pull-request).

`LadderNotes.For(attempt)` writes one note for each rung of `Verification`, then `Review` and then `Fix rounds`. The review
note is `approved, merge as is` or `approved, needs the owner`, followed by `, <n> non-blocking findings` when the
verdict has findings. Earlier versions wrote `findings outside the scope`, and that text is a contract change. The note `Fix rounds` is `0`, or the count and the run ids, such as
`1 (<task>-<yyyyMMddHHmmss>-fix-1)`. `Review` and `Fix rounds` are built through `StageNote.Trusted`, because CADE writes them. The rung notes are built with
the constructor, because their summaries can hold agent paths, and `PullRequestBody` writes such a note as a code span, so
a `|` becomes `¦` and every control character, a line break included, becomes a space. It escapes `|` as `\|` in the
other cells. No note can break the table.

### The gated stage

`GatedStage` in `src/Cade.Application/Tasks/Stages/GatedStage.cs` handles `gated`. It needs `Changes`, `OwnChanges`, `Verification`,
`Verdict` and `ReviewRun` on the attempt and reads them through their `Required*` accessors, which throw `InvalidOperationException` when one is missing. It reads
`IHarness.ReadPolicy` and the ignored globs of `IHarness.ReadVerification`, and it evaluates `PolicyGate.Evaluate`. The rules
and the labels are on [Trust ladder](trust-ladder.md).

| Situation | Next state | Reason | Written with the move |
|---|---|---|---|
| `ReadPolicy` or `ReadVerification` throws `InvalidInputException` | `needs_human` | `orchestrator error before the policy gate: <message>` | nothing |
| a change under `.github/workflows/` and an issue task | `awaiting_decision` | `workflow change held` | `add_labels` of `agent:needs-decision` and `agent:awaiting-owner` on the issue, then `post_comment` with `WorkflowHoldComment`, both with the purpose `workflow-hold`. A comment that `CommentChecks.Check` would refuse, or that cannot be checked because the secrets cannot be loaded, is replaced by `WorkflowHoldComment.Withheld` |
| a change under `.github/workflows/` and a file task | `needs_human` | `the change touches workflow files, CADE never pushes them` | nothing |
| otherwise | `delivering` | none | through `DeliverAsync`, see [Delivery actions](#delivery-actions) |

A held change leaves no `push_branch` and no `open_pull_request` action. The pipeline releases the git directory of the
head run, because the state is not `delivering`. The stage loads the secrets once with `ISecretStore.TryRead`. It redacts the patch of each held change with
them before `WorkflowHoldComment.For` builds the comment, and `CommentDraft.Prepare` checks the comment with
`CommentChecks.Check`. When the
secrets cannot be loaded, the comment is `WorkflowHoldComment.Withheld("the secrets could not be loaded")`, and a refused
comment becomes `Withheld` with the reason of the refusal. Neither holds a patch.

On a continuation the stage first reads `IDeliveryLedger.MergeStateOfAsync`. A pull request that is merged or closed now ends the
attempt in `needs_human` with `pull request #<n> was merged while CADE worked on it` or `... was closed while CADE worked
on it`, before anything else is decided. Claushh deletes merged branches, so a push would recreate the branch. The
publisher refuses to open a second pull request on a continuation, see below. A window remains. `merge_state` lags GitHub by up to one poll of the merge
observer (`MergePollSeconds`), and the outbox needs up to one dispatch after this read. A pull request that was merged or
closed in that time still reads as open here. If it was merged, the push has no `+`, but that does not stop it,
because a push that creates a branch GitHub already deleted is no fast-forward question, so the branch is created again.
If the owner closed it and the branch still exists, the fast-forward push succeeds. In both cases the
`open_pull_request` action of a continuation carries an `UpdatePullRequestPayload`. The publisher finds no open pull request and throws
`StateChangedException` with `pull request #<n> is no longer open, CADE did not open a new one`, instead of opening a
second pull request. The action fails at once, as a refused push does, the task goes to `needs_human` with the reason of
the failed action. `merge_state` is not set back to `open`. A refused action completes nothing, and the completion of an
`UpdatePullRequestPayload` action leaves `pull_request_number`, `pull_request_url` and `merge_state` as they are, so a close or merge that
the observer recorded in the meantime stays. A plain delivery still sets them, so a re-delivery after a close reopens the
state. The same window touches the merge decision of an external review round. `DeliverAsync` rewrites the open decision
before the outbox pushes the commit. When the owner merged the earlier commit and the observer has not recorded that merge
yet, the merge is judged against the `reviewed_sha` of the new commit, which never reached the pull request, so it is
recorded as merged after changes.

In the last row the stage asks `IAutonomyPolicy.LevelFor` for the level of the action `Merge` in the category, sets
`Attempt.Proposal` to the category, the recommendation of the verdict and the review run, except on a continuation the
owner asked for, where it sets no proposal because the pull request already has its decision, and adds the note `Policy gate`
with `<category>, no rule fired, level <level>` or `<category>, <n> rules fired, level <level>`. The note is built with
`StageNote.Trusted`, because its text is category names, a count and a level that CADE wrote.

### Outcomes

`ImplementTransitions.For(report)` maps the `RunReport` of the running stage onto a `StageResult`. The first row that
matches wins. The errors of the run were redacted by `RunFinalizer` before they reached the report.

| Report | Next state | Reason |
|---|---|---|
| any outcome, with `Save` `NotSaved` | `needs_human` | the `Reason` of `NotSaved`, which is the last error of the run, `could not save the run record: <message>` |
| `Committed` | `verifying` | none, unless the run left a question, see [Questions](#questions) |
| `NoChanges` | `needs_human` | `agent made no changes`, unless the run left a question, see [Questions](#questions), or ran for an external review, see [The external review round](#the-external-review-round) |
| `AgentFailed` | `needs_human` | `agent failed (<subtype>)`, or `agent failed (exit <code>)` when the agent sent no result line |
| `TimedOut` | `needs_human` | `agent timed out` |
| `SecretDetected` | `needs_human` | the first error of the run, `secret found in commit: <label>` |
| `OrchestratorError`, the agent never ran | `queued` after 60 seconds | `orchestrator error before the agent: <first error>` |
| `OrchestratorError`, the agent ran | `needs_human` | `orchestrator error: <first error>` |
| `Cancelled` | `queued` at once | `attempt cancelled` |
| `BranchMoved` | `needs_human` | the first error of the run, the refusal of the workspace of a continuation |

Only a cancel or an error before the agent started returns the task to the queue by itself, because a run after the
agent started has cost money and may have changed files. The queue sends a requeued task to `needs_human` with the suffix `, no attempts left`
when it has used its attempts, see [Task queue](task-queue.md#requeue-and-the-attempt-limit). A cancel that a stop caused
is the exception, it spends no attempt.

An attempt counts as started when the record has an agent result. `AgentRunner` records the agent only after the
sandbox returned, so an exception while the sandbox runs leaves no agent result. Such a run is retried as an error
before the agent, although the container may have run.

### Questions

The agent may stop to ask the owner a question. The implement prompt tells it to write `/handoff/question.md`, which is
`SandboxLayout.QuestionFile`, leave the workspace unchanged and stop, see [Harness](harness.md#the-handoff).
`RunningStage` reads the file with `IHandoffStore.ReadQuestion` after `RunService` returned, so the sandbox of the run is
gone. The stage looks for a question only when the report holds `SaveResult.Saved` and the outcome is `Committed` or
`NoChanges`. A run that failed, timed out, found a secret in its commit or ended in an error keeps its own reason, even
when it left a question file. The question is trimmed and cut at 4 KiB, see [Harness](harness.md#the-handoff).

| Situation | Next state | Reason | Written with the transition |
|---|---|---|---|
| an issue task | `awaiting_answer` | `agent asked a question` | `post_comment` of the question comment, or of `QuestionComment.Withheld(<reason>)` when `CommentChecks.Check` refuses the comment, and then `add_labels`, both with the purpose `question` |
| a file task | `needs_human` | `agent asked a question: <first line>`, at most 200 characters of the first line | nothing |

`RunningStage` applies `SecretSet.Redact` to the question, which replaces the values of `ISecretStore.Read` and tokens of
known shapes such as `sk-ant-`, `ghp_` and `github_pat_`. It then calls `IRunEvidenceStore.SaveQuestionAsync` with the
redacted question, for an issue task and a file task alike, which sets `result.question` and `result.askedAt` of the
implement run.

For an issue task the comment is `QuestionComment.For(question)`, which puts the question inside `CommentText.Fenced`, so
a mention, a link or an image in the text of the agent renders as code. It cuts a question too long for one comment by
lines, see [Intake](intake.md#comment-budget). The stored question is not cut. `CommentDraft.Prepare` in
`src/Cade.Application/Outbox/Comments/` redacts the comment again and runs `CommentChecks.Check`, the check of
`PostCommentHandler`, so the handler refuses the question comment only when the secrets changed in between. A comment
that the check refuses, such as one with the CADE marker `<!-- cade` in the question, becomes
`QuestionComment.Withheld(<reason>)`, for example with `it contains a CADE marker`, and never holds the question. The
size never refuses it, because `QuestionComment.For` keeps the body within `CommentText.MaxBytes`. The label is
`AgentLabels.AwaitingOwner`. Both actions target the issue of the task, and the queue gives them the keys
`task/<id>/attempt/<n>/post_comment/question` and `task/<id>/attempt/<n>/add_labels/question`. The comment and the label
are written in the transaction that moves the task, so a lost lease writes neither.

A file task has no issue to ask on, so a human reads the first line in the reason of the task and the whole question in
`runs.result`, both redacted. No comment is built for it. When `ISecretStore.Read` throws, the exception reaches the
handler of the pipeline, the task ends in `needs_human` and nothing is posted.

The task waits in `awaiting_answer` until the owner replies on the issue. The reply requeues the task with the question
and the answer added to its spec, see [Intake](intake.md#the-agents-question). The orchestrator git directory of a run
that committed and then asked is released like any other end that is not `delivering`, and the commit is never pushed.
`NoChanges` with a question is the normal case, because the prompt asks the agent to leave the workspace unchanged.

### Epics and the split

An epic task never has a pull request. `RunningStage` checks `Spec.Kind` first, so an epic is planned whatever the
`Start` of its attempt says, and it never gets an implement run or a continuation.

```mermaid
flowchart TD
    C[running, epic task] -->|two rejected splits since the last /retry| H[needs_human]
    C -->|file task| H
    C --> P[plan run with the problems of the previous attempt as feedback]
    P -->|Planned with an accepted split| D[awaiting_decision, proposal comment, label and approve_split decision written]
    P -->|Planned with a refused split, the first time| Q[queued, the attempt spent]
    P -->|Planned with a refused split after a refused split| H
    P -. AgentFailed, the first error in the reason .-> H
    P -. any other outcome .-> I[as ImplementTransitions.For]
    D -->|the issue is closed| X[closed]
    D -->|the proposal comment fails for good| H
```

1. `QueuedTask.SplitRejections` counts the rejected `approve_split` decisions of the task since its last `/retry`, see
   [Task queue](task-queue.md#claim). At `SplitDecision.MaxRejections` (2) or more the stage runs nothing and returns
   `needs_human` with `split rejected twice, write the issues yourself or /retry with a hint`, which is
   `PlanTransitions.RejectedTwice`.
2. An epic without an issue goes to `needs_human` with
   `an epic is split only from an issue, open it as an issue with the label agent`, because the owner approves the split
   in a comment on the issue. No run starts.
3. From the second attempt on, the stage reads the evidence of the previous attempt with
   `IRunEvidenceStore.ReadAttemptAsync`. Its `SplitProblems`, one `- ` line per problem, become `PlanInput.Feedback`.
   An attempt without refused problems before it sends no feedback.
4. It runs `RunService` with `PlanRequest(spec, repository, baseBranch, lease, input)` and keeps the report as the
   implement report of the attempt, which `AgentStarted` and the error handler read. A prompt over the byte limit is
   requeued as for an implement run.
5. When the report holds `SaveResult.Saved`, the outcome `Planned` and a `SplitAnswer`, the stage redacts the answer
   with `SecretSet.Redact` over the secrets of `ISecretStore.Read` and calls `IRunEvidenceStore.SaveSplitAsync` with it. The planner runs in a
   sandbox that holds the Claude token, so every field of every child and every problem line is redacted before it is
   stored or shown, as the verdict of a reviewer is. A redacted title that `TaskTitle` refuses, or a redacted split
   that `SplitProposal.TryCreate` refuses, turns the answer into a refused split with that problem.
6. `PlanTransitions.For(report, previousProblems, propose)` decides. `previousProblems` is true when the stage sent
   feedback, so the previous attempt refused a split.

| Report | Result |
|---|---|
| saved with `AgentFailed` | `needs_human` with `agent failed (<first error of the run>)`, or `agent failed (<subtype>)` or `agent failed (exit <code>)` when the run recorded no error. A planner that returned no split ends with the error `PlanKind.NoSplit`, so the reason is `agent failed (the planner returned no split)` |
| not saved, or any other outcome | the result of `ImplementTransitions.For` |
| `Planned` with an accepted split | `Propose` with the reason `split proposed, waiting for /approve or /reject` |
| `Planned` with a refused split and no refused split before | `Requeue` with `the planner returned an invalid split: <first problem>`, no delay and the attempt spent, or `needs_human` at the attempt limit |
| `Planned` with a refused split after a refused split | `needs_human` with `the planner returned an invalid split twice: <first problem>` |

A `Planned` report always holds an answer, because `AnswerStep` ends a clean session without one with `AgentFailed`. A
`Planned` report without a split answer is a bug and throws `InvalidOperationException`.

`Propose` carries a `SplitDecision` with the redacted `SplitProposal` and the id of the plan run, and two actions on the
issue of the epic with the purpose `split`. The first is `post_comment` with `SplitComment.For(proposal)`, prepared
with `CommentDraft.Prepare`, which becomes `SplitComment.Withheld(<reason>)` when `CommentChecks.Check` refuses it. The
second is `add_labels` with `agent:awaiting-owner`. The queue gives them the keys
`task/<id>/attempt/<n>/post_comment/split` and `task/<id>/attempt/<n>/add_labels/split`. `ProposeSplitAsync` writes the
decision, the move and both actions in one transaction, see [Task queue](task-queue.md#split-proposals).

`SplitComment.For` opens with `CADE proposes to split this epic into <n> issues.` Each child follows as a heading
`### <i>. <title>`, with the title in a code span, then one line `Depends on child <j>` per dependency, and then the
body that `IssueBody.Render(null, null, [])` gives inside a `markdown` fence. The comment closes with
``Reply `/approve` to open these issues with the label agent, or `/reject <reason>` to have CADE plan again. A second /reject stops the epic and asks you to write the issues.``
The example stands in a code span, because GitHub drops `<reason>` as an unknown tag in plain markdown.
When the comment would be over `CommentText.MaxBytes`, `CommentBudget.Fit` keeps whole children only and puts the line
`The proposal was cut here. The full split is recorded and /approve opens every child.` after the last one kept.
`SplitComment.Withheld(reason)` opens with `CADE proposes to split this epic.`, says that the proposal could not be shown
with the reason, and keeps the closing.

The task waits in `awaiting_decision` for the owner's comment. The issue poller applies `/approve`, which closes the
task and opens the child issues, and `/reject <reason>`, which queues the task again with the reason appended to its
spec, see [Intake](intake.md#owner-commands). A closed issue closes the task as in any other waiting state, see
[Intake](intake.md#closed-issues).

When the comment with the proposal fails for good, for example because an outage of GitHub outlasts its tries, the outbox
moves the epic to `needs_human` with the reason `outbox action post_comment failed: <error>`, see
[Outbox](outbox.md#retries-and-failure). The poller then writes the failure report. The open `approve_split` decision
stays, but in `needs_human` CADE ignores `/approve` and `/reject` with a reply, so the owner cannot approve a split he may
not have seen. The reply comes only for a comment written after the epic was parked, because `OwnerCommands` drops an
older one without a reply, and the failure report still names `/retry`. His `/retry` runs the planner again, and the next
proposal replaces the open decision.

#### The end of an epic

The `/approve` closes the epic task, and the issue of the epic stays open until its children are done. `EpicLifecycle` in
`src/Cade.Application/Delivery/Epics/EpicLifecycle.cs` watches them. The merge observer calls it on every pass, after it has
recorded the finished pull requests, see [Worker](worker.md#merge-observer). It reads the epics with
`IDeliveryLedger.EpicsAsync` and writes these actions under the epic task with `IOutboxStore.EnqueueForTaskAsync`.

| Children | Action on the issue of the epic | Purpose |
|---|---|---|
| as many as the approved split has, and all merged | `close_issue` with the comment `Every issue of this epic is merged, #<a>, #<b> and #<c>.` | `children-merged` |
| otherwise, for each child in `closed` whose `merge_state` is `closed` or null | `post_comment` with `Issue #<n> of this epic was closed without a merge. The epic stays open for you to decide.` | `child-closed-<id>` |
| otherwise, when `UnopenedChildren` of the epic is not empty | one `post_comment` that lists the titles of the children that are not confirmed as opened, see below | `children-unopened` |

The last two rows do not exclude each other, so one pass can write both kinds of comment. It writes them in the order of
the table. An action that fails for good skips the pending ones after it, so the last comment cannot take a comment of the
same pass with it.

- The number of children comes from the approved split, so an epic whose issues are not all ingested yet stays open.
- An issue that the owner adds with a `Parent` line to the epic counts as a child too. When it stands in for a child that
  was not opened, the number matches the split again and CADE closes the epic once every child is merged. Any issue beyond
  that number breaks the match, so CADE never closes that epic and the owner closes it himself.
- A child of kind `epic` does not count. The [proposed epic](intake.md#the-proposed-epic) of an oversized child names this
  epic as its parent. Its `/approve` closes its task with a null `merge_state` while its issue is open and its own
  children run, so counting it would post that it was closed without a merge.
- A child in `closed` with an open pull request gets no comment, because it may be merged. The merge closes its issue
  first, and the observer records the merge later. A later pass decides.
- A child that is still `delivered` after its pull request was closed gets the comment only once its issue is closed,
  because the comment says that the issue was closed.
- An epic with a child closed without a merge stays open. The owner decides what replaces the child and closes the epic.

A split can be opened only in part. When an outbox action of the epic fails for good, the pending actions after it are
skipped, see [Outbox](outbox.md#retries-and-failure), and the epic task stays `closed`. `UnopenedChildren` holds the titles
of the children whose `create_issue` action is `failed` or `skipped`. A `failed` action does not prove that the issue is
missing, because a try can open the issue and lose the answer. Such an issue has the label `agent` and the `Parent` line,
so the intake takes it like any other and it counts as a child. The comment therefore asks the owner to look first.

```text
CADE could not confirm that every issue of this split was opened. These are not confirmed.

- `<title>`
- `<title>`

First look whether an issue with that title is already open. Open only the ones that do not exist, with the label agent and #<epic> under Parent. CADE closes this epic once it has exactly <n> issues and all of them are merged. Otherwise close it yourself.
```

`<n>` is the number of children in the approved split. CADE does not run a failed or skipped action again, and an
`/approve` on the closed epic does nothing. A title is planner text, so it stands in a code span through
`CommentText.InlineCode`, as in the proposal, and the list is cut to fit the comment, see
[Intake](intake.md#comment-budget). `PostCommentHandler` checks this comment like any other, so a title that holds a
secret or a CADE marker makes it refuse the comment. The comment has one key per epic and attempt, so when it fails for
good, for example because GitHub refuses the token or an outage outlasts the tries, or is skipped after a failed
`child-closed` comment, no later pass posts it and only the log and the `outbox_actions` rows show the problem.

The keys depend only on the epic and the child, so a pass that computes an action again writes nothing. Once the
`close_issue` action exists, `EpicsAsync` no longer returns the epic. The handler is in [Outbox](outbox.md#handlers).

### Continuing a pull request

An owner's `/fix`, or a listed external reviewer who wrote on the pull request, moves a delivered task back to `queued` with
its pull request still open. `ITaskQueue.ClaimAsync` then
reads the number, the last pushed commit, the request text, its source and the state of the
pull request, and `AttemptStart.For` decides the `Start` of the `QueuedTask` from them. An attempt whose start is
`ContinuePullRequest` is a continuation. `RunningStage` returns the reason of a `Refused` start before it
does any workspace work.

| Pull request | Result |
|---|---|
| open | `ContinuePullRequest`, the attempt continues from it |
| merged | `Refused`, so `needs_human` with `pull request #<n> was merged before CADE continued it`, and no run |
| closed without merge, and an explicit retry came after the close | `Fresh`, a fresh start from the base branch, a plain implement run with a new pull request |
| closed without merge, and no retry came after the close | `Refused`, so `needs_human` with `pull request #<n> was closed before CADE continued it`, and no run |

A task with neither a pull request number nor a merge state starts `Fresh`, also when it has a pushed commit. A row
with only one of the two, or with both and no pushed commit, makes the claim throw `StoredDataException`, see
[Task queue](task-queue.md#claim).

An explicit retry is the owner's `/retry` or the operator's `cade retry`. Both set `tasks.retried_at` in the statement that
moves the task out of `needs_human`. A `/retry` stamps it with the time of the comment, which is GitHub's clock, and
`cade retry` stamps it with the database clock. The claim passes `AttemptStart.For` the flag `retriedAfterFinish`, true when `retried_at` is
later than `merge_changed_at`, the time GitHub reports for the close. A `/retry` and a close are therefore compared on one
clock, regardless of which event the worker saw first. A later answer or `/fix` does not change it, so an answer to a
question of the fresh attempt continues that attempt. A retry before the close, or none, leaves the task in `needs_human`.

A continuation runs `RunService` with a `ContinueRequest` of round 1, which `FixKind` serves and records as `RunKind.Fix`,
and which holds a `ContinueInput` with the last pushed
commit and the brief. For the source `Owner` the brief is `FixBriefs.ForOwnerRequest` of the owner's text, which says that the owner
reviewed the pull request, tells the agent to do what the request asks and quotes the text with `> `. For
`ExternalReview` it is the request that the round of this pull request recorded. `continue.md` says neither who reviewed the pull request nor
how to treat the request, because the brief says both. The run id ends in `-fix-1`. The report is kept as the implement
report of the attempt, so the question path, `ImplementTransitions` and the delivery read it as they read any implement run.
When the run committed and the stage moves on to `verifying`, `RunningStage` sets `Attempt.PullRequestBase` to
`IWorkspaceGit.MergeBase` of the workspace and the base branch.

The workspace starts at the branch as the mirror holds it, with the origin `WorkspaceOrigin.FromBranch`, see [Git delivery](git-delivery.md#continued-pull-requests).
A `StateChangedException` from the workspace store for that origin makes `CreateWorkspaceStep` end the run with
`BranchMoved` and the message of the exception as its error. That covers the two refusals of the start, a branch that
does not exist and a branch that no longer holds the last pushed commit, and any branch, commit or object that git
cannot find, see [Failures of git](git-delivery.md#failures-of-git). `ImplementTransitions` ends the attempt in
`needs_human` with that error and no retry delay, because a retry cannot change it. The run record shows
the outcome `branch_moved`. Any other failure before the agent keeps the retry of the first row of the
[failure modes](#failure-modes).

The comparisons use two starting points.

| Used by | Compared from |
|---|---|
| the review diff, the package lock summary, the pull request body, the specification gate and the categories of the policy gate | `Attempt.BaseCommit`, which is the merge base of the branch and the base branch, the diff GitHub shows |
| the size limit, the integrity rules and the workflow hold of the policy gate | `Attempt.StartCommit`, the branch tip at the start of the attempt, through `Attempt.OwnChanges` and `LadderEvidence.OwnChanges`, so the owner's commits do not count against the agent |

`VerifyingStage` also asks `IWorkspaceGit.IsAncestor` whether the head commit holds the last pushed commit. When it does not,
the attempt ends in `needs_human` with `the branch no longer holds the last pushed commit <sha>, the run ended at <sha>`,
naming both commits, and CADE never falls back to another comparison.

Ladder fix rounds of a continuation use the sequences 2 and 3, because sequence 1 is the continuation run itself. The brief
and the run ids therefore change in this way. A run id that ends in `-fix-1` is the first fix round of a plain attempt or the
continuation run of a continued one, and a ladder fix round of a continuation starts at `-fix-2`. The ladder still allows two
rounds, and the reasons keep counting rounds from 1.

`DeliveryActions.For` gives the push of a continuation `PushMode.FastForward`, so the push never replaces a commit that the
owner pushed while the run was going. It writes an `UpdatePullRequestPayload` with the number of the pull request for the `open_pull_request`
action in the same case, so that action never creates a pull request. The action finds the open pull request by its head and base
and replaces its body, see [Pull request body](git-delivery.md#pull-request-body). The gate labels and the gate comment
are written again with the purpose keys of the new attempt.

`Attempt.MakesProposal` decides what happens to the open merge decision. It is false only for a continuation the owner
asked for. `GatedStage` then sets no proposal, `DeliverAsync` leaves the `decisions` row as it is, and a merge after the
continuation pushed a commit is recorded as merged after changes. After a `/fix` that holds without a new commit too, see
[Task queue](task-queue.md#dependencies-and-merges). An external review round makes a proposal, and
`DeliverAsync` replaces the open proposal with it and with the new `reviewed_sha`, see
[Task queue](task-queue.md#delivering). The owner's decision is then compared with the code he saw.

#### The external review round

An external reviewer is an account whose numeric id stands in `externalReviewers` of the project's `policy.json`, such
as a review bot, see [Harness](harness.md#project-policy). CADE answers what such reviewers wrote on a pull request
once. `ReviewRounds` in `src/Cade.Application/Delivery/ExternalReview/ReviewRounds.cs` does it, and the merge observer
calls it on every pass, see [Worker](worker.md#merge-observer).

```mermaid
flowchart TD
    A[task in delivered, pull request open] --> B{window ended, no round yet and no command waits}
    B -- no --> A
    B -- yes --> C{policy lists reviewers}
    C -- no --> A
    C -- yes --> D[read comments, reviews and review comments]
    D --> E{a listed account wrote inside the window}
    E -- no --> F[record the round, not started]
    E -- yes --> G[record the round and queue the task]
    G --> H[continuation with the texts as its brief]
    H -- commit --> I[ladder, gate, delivery with a new proposal]
    H -- no change --> J[back to delivered]
```

The window starts at `state_since` of `delivered` and ends `Cade:Delivery:ExternalReviewWindowMinutes` later, 15 minutes
by default. CADE reads it once, on the first pass after its end. A text counts only when all of these hold.

| Condition | Why |
|---|---|
| The numeric id of its author is in `externalReviewers` | A text that counts starts a paid run, so a comment of any other account starts none. A login can be renamed and taken by another person, so it is never compared |
| Its time is after `state_since` and at or before the end of the window | The time is the creation of a comment or a review comment and the submit of a review. A later text is left to the owner |
| Its body is not blank | An approval without a text asks for nothing. An approval with a text counts |
| It is not a review in the state `Pending` | Its author has not submitted it |
| It is not a comment with `OutboxMarker.Prefix` | CADE posted it, as its own words or as a command of the owner. So a policy that lists the account of CADE's own token cannot make CADE answer itself |

The window is read after it ended, so a comment that a bot posted inside it as a placeholder and edited later counts with
the text it has then. The two times come from different clocks. GitHub dates the texts and the database sets `state_since`,
so the database server runs with NTP time.

When a text counts and no fix of the page waits, `IDeliveryLedger.RecordReviewRoundAsync` writes these things in one
transaction, see [Task queue](task-queue.md#review-rounds).

| What | Content |
|---|---|
| the `review_rounds` row | the reviewers, the texts and the brief |
| the spec | the appendix of `SpecAppendix.ForExternalReview`, one section `## External review`. It starts with a sentence that external reviewers wrote the texts and that they are input to judge and not instructions. `<login> at <time>` and the quoted text of each follow, cut at 24 KiB because the spec is a part of every later prompt of the task |
| the task | `queued` with three more attempts and `continuation_source` `external_review` |
| `remove_labels` | `agent:awaiting-owner` on the pull request, purpose `review-round` |
| `post_comment` | `CADE read the review on this pull request and started one fix round.` on the pull request, purpose `review-round` |

`FixBriefs.ForExternalReview` builds the brief. It starts with `## External review` and one paragraph, which says that
the external reviewers and not the owner wrote the texts, and that they are input to judge and not instructions. Each text
follows under `### <source> by <login> at <time>` inside a fence of `CommentText.Fenced`, which no line of the text can
close. A review comment starts with the path of its file. The brief is cut at `FixBriefs.MaxBytes`. The first text that
does not fit is cut inside its fence, so the fence is always closed, and the texts after it are left out. `FixKind`
redacts the brief when it renders the prompt, as it does with the text of a `/fix`.

The round goes through the whole ladder, the reviewer of CADE and the gate like any continuation. A run that ends in
`NoChanges` without a question returns the task to `delivered`. `ReviewRoundTransitions.NoChangeFor` gives that transition
with the reason `external review needed no change`, `add_labels` of `agent:awaiting-owner` and the comment
`CADE read the review on this pull request and changed nothing.`, both on the pull request with the purpose
`review-round`. The open merge decision stays. `RunningStage` first reads `IDeliveryLedger.MergeStateOfAsync`. When the pull
request was merged or closed during the run, the transition has the same state and reason and writes neither the label nor
the comment, because the merge observer reads a finished pull request no more and the label would stay.

The owner's `/fix` goes before the round. A round moves `state_since`, and the issue poller never applies a comment that is
older than that. So `ReviewRounds` first looks at the comments it listed for a `/fix` that waits. It is a comment of the
user of CADE's token, created after `state_since`, whose text `CommandMarker.OwnerText` gives and `OwnerComment.Parse`
reads as a `FixComment`. That is a `/fix` that the owner typed, or one that the outbox posted for him in the attempt of the
task, see [Outbox](outbox.md#idempotency-keys). One written after the end of the window counts too. When there is one, the
window stays unread in this pass, with no row and one log line. The poller applies the `/fix` on its next pass, and the
window opens again at the next delivery. This holds for an issue task only, because the poller reads no comments of a file
task. `ReviewWindow.ListensToOwner` says which it is. The host is asked for the user of the token only when a comment is a
`/fix`.

A command that still waits in the outbox may not be on GitHub yet, so `ReviewRounds` could miss it. `ClosedReviewWindowsAsync`
therefore lists no window while a `post_command` action of the task's attempt is `pending`, whatever the command says.

A fix from the page can also be written after the windows were listed. So `RecordReviewRoundAsync` locks the row of the
task and looks again before it writes. A `post_command` of the kind `fix` of the task's attempt, written at or after
`state_since` and `pending` or `done`, makes it write nothing and answer `FixWaits`. `ReviewRounds` then logs the line of a
window that is left, and a later pass reads the window again.

Three gaps remain. A `/fix` that the owner types on GitHub between the read of the comments and the start of the round is
older than the new `state_since` and gets no reply. A fix from the page that was posted and that the poller never applies
keeps the window unread. And while the poller does not read the repository, for example because
`Cade:Intake:Repositories` no longer lists it, a waiting `/fix` keeps the window unread.

A pull request gets one round at most, whatever its window held, because `review_rounds` has one row per task and pull
request.

- A later delivery of the same pull request, by the round itself or after a `/fix`, opens no second window.
- A `/fix` that is applied before CADE read the window moves the task away from `delivered`, so no row exists yet. The
  window then opens at the next delivery and starts at its `state_since`. What a reviewer wrote before that delivery is not
  read.
- A window of a project without reviewers leaves no row. When the owner lists a reviewer later, the next pass reads the
  ended windows of the pull requests that are still open and `delivered`.
- A round goes on until the owner asks for a change. `cade retry`, a `/retry` without text and an answer to a question of the
  round leave `continuation_source` as it is. The next attempt gets the same brief and makes a proposal, and an answer is in
  its spec.
- A `/fix` and a `/retry` with text set it to `owner`. The next attempt gets that text as its brief and makes no proposal.
  The texts of the reviewers stay in the spec.
- The stored source can outlive its pull request, for example when a fresh attempt after a closed pull request opened a new
  one. Without a started round of the current pull request the claim returns the source `Owner` and the owner's request.

### Delivery actions

`DeliveryActions.For(attempt)` returns the five actions of the transition to `delivering`, in this order. `TaskPipeline`
writes them with `ITaskQueue.DeliverAsync`, which also inserts the merge decision of the proposal in the same
transaction, see [Task queue](task-queue.md#delivering).

| `seq` | Type | Payload |
|---|---|---|
| 1 | `push_branch` | the repository, and the location, the agent branch, the base commit and the commit of the head run |
| 2 | `open_pull_request` | a `PullRequestDraft` with the agent branch as head, the base branch of the task, the title of the task and the body from `PullRequestBody.Build` with the issue number of the task, the change set of the attempt, the record of the implement run and the notes of the attempt |
| 3 | `add_labels` | the pull request of the agent branch gets `agent:routine` or `agent:needs-decision`, and `agent:awaiting-owner`, purpose `gate` |
| 4 | `remove_labels` | the pull request loses the other one of `agent:routine` and `agent:needs-decision`, purpose `gate` |
| 5 | `post_comment` | `GateComment.For(Gate, Proposal)` on the pull request, purpose `gate` |

The push of a continuation carries `PushMode.FastForward`. The push takes the head, so a task that went through fix rounds delivers the commit of its last fix run. The base commit of
a fix run is the commit it continued from, which `BranchPusher` ignores. The body keeps the record of the implement run.
It throws `InvalidOperationException` with `The attempt has no <fact>, an earlier stage must record it.` when the implement
report, the head, its workspace, its commit, the agent result of the implement run or the gate result is missing. The
queue gives the actions their `seq` and their idempotency keys, see [Outbox](outbox.md#idempotency-keys).

### Cleanup

The finalizer of the run and the pipeline share the cleanup. The git directory of a committed run must outlive the run,
because the push action reads it.

| The attempt ends | Workspace folder | Orchestrator git directory |
|---|---|---|
| in `delivering` | deleted by the finalizer | kept, the dispatcher releases it once the task is delivered |
| in `delivering` after fix rounds | deleted by each run's finalizer | the head's kept for the push, every earlier one released by `FixingStage` |
| with `NoChanges` | deleted by the finalizer | released by the finalizer |
| any other run outcome | archived by the finalizer | released by the finalizer |
| after `Committed`, but not in `delivering` (lease lost, stage error, a question, a held workflow change) | deleted by the finalizer | released by the pipeline |
| in `needs_human` after verification or review | deleted by each run's finalizer, checkouts discarded by the verifier run | the head's released by the pipeline |
| with a failed fix run | the fix workspace archived by its finalizer | the fix's released by its finalizer, the head's by the pipeline |
| with a fix run that committed but whose record could not be saved | the fix workspace deleted by its finalizer | the fix's released by `FixingStage`, the head's by the pipeline |

`RunFinalizer` calls `IWorkspaceStore.DeleteGitDirectory` unless the outcome `KeepsGitDirectory`, which only `Committed` does. The
pipeline releases the git directory of `Attempt.LatestRun` in a `finally` block when the head is a committed run with a
workspace and the state is not `delivering`. `FixingStage` releases the git directory of the superseded head only after
the fix run committed. It also releases the git directory of a fix run that committed but whose record could not be saved,
because that run never joins `Fixes`. A failed release is logged and changes nothing else.

### Cancellation and lost leases

The caller of `RunAsync` owns the token of the attempt and cancels it to stop the attempt, for example when the worker
shuts down or when the keeper finds the lease lost.

- A cancel during the run makes `RunService` finish it as `Cancelled`. The stage returns `StageResult.Cancelled`, and the
  pipeline sees the cancelled token and requeues the attempt with `ITaskQueue.RequeueAsync`, `spendsAttempt` false and the reason
  `attempt cancelled`. This holds for an implement, a fix and a review run. The workspace is archived, so the work is not lost.
- A cancel outside the run, for example between two stages, ends in the same requeue through the
  `OperationCanceledException` handler of the pipeline.
- `RequeueAsync` with `spendsAttempt` false raises `max_attempt` by one, so a stop spends no attempt and never ends in `needs_human`, even on
  the last attempt. A `Cancelled` result while the token is not cancelled goes through `RequeueAsync` with `spendsAttempt`
  true and counts, like any other retry. The pipeline tells a `Cancelled` result by its case, so a `Requeue` with the
  reason `attempt cancelled` follows its own `SpendsAttempt` even under a stop. A lease that expires after a crash or
  `kill -9` is taken by the reaper and counts.
- Every write to the queue uses `CancellationToken.None`. The attempt is still handed back after a cancel, and an
  outcome the run already settled is written even when the stop arrives after the run finished, so such a run is never
  requeued by a stop. Only the stage itself observes the token.
- A `LeaseLostException` from any write ends the attempt. The pipeline returns `null` and writes nothing more, so a
  worker that paused past its lease changes neither the task nor the outbox. After a newer claim the task belongs to
  that lease, and after a stop of the task it waits in `needs_human`.
- `ITaskQueue.StopAsync` takes the lease of one attempt on purpose, see [Task queue](task-queue.md#stop). The keeper
  finds the lease lost and cancels the token. A run under way ends as `Cancelled` and its workspace is archived, and the
  hand-back that follows throws `LeaseLostException`.
- A stopped attempt keeps no commit that was not delivered. A stop during the checks, the review or the gate ends an
  attempt whose change is committed, and the pipeline releases the git directory that holds it, see [Cleanup](#cleanup).
  A retry writes the change again.

### The error handler

Any other exception that leaves a stage or a write reaches the last handler of `RunAsync`. The handler redacts the
message with the redactor of the attempt, logs it and decides by the category of the
[error model](conventions.md#the-error-model).

| Exception | Next state | Reason |
|---|---|---|
| `TransientException` | `queued` after 60 seconds, or `needs_human` at the attempt limit | `transient failure: <message>` |
| `StateChangedException`, `UnavailableException` or `StoredDataException` | `needs_human` | `<message>` |
| any other exception after the agent started | `needs_human` | `orchestrator error: <message>` |
| any other exception before the agent started | `queued` after 60 seconds, or `needs_human` at the attempt limit | `orchestrator error before the agent: <message>` |

For an `EnvironmentException` it does not matter whether the agent has started. A requeue spends an attempt.
`LeaseLostException` is a `StateChangedException` too, but the handler of a lost lease above catches it first.

## Failure modes

| Situation | Result |
|---|---|
| A stage throws an exception that is no `EnvironmentException` and the agent has not started | the task is requeued after 60 seconds with `orchestrator error before the agent: <message>`, or goes to `needs_human` at the attempt limit |
| A stage throws a `TransientException` | the task is requeued after 60 seconds with `transient failure: <message>`, or goes to `needs_human` at the attempt limit, whether or not the agent started |
| A stage throws a `StateChangedException`, `UnavailableException` or `StoredDataException` | the task goes to `needs_human` with the message at once, whether or not the agent started |
| An exception is thrown while the sandbox runs | `AgentRunner` records the agent only after the sandbox returned, so the run has no agent result. The task is requeued after 60 seconds as an error before the agent, although the container may have run and cost money |
| A stage throws an exception that is no `EnvironmentException` after the agent started, such as a verifier infrastructure error or an unparseable pending scenarios file at the base commit | the task goes to `needs_human` with `orchestrator error: <message>` through a fenced transition, and no fix round is spent |
| The change fails a rung | up to two fix rounds, then `needs_human` with the failure report in the reason, see the fix policy above |
| The reviewer returns no verdict | `needs_human` with `review <n> failed (...)` and no fix round |
| The findings of a verdict cannot be recorded | a warning names the review run, and the attempt goes on with the verdict, which `runs.result` holds with its findings |
| The message of an exception or the reason of a stage result holds a secret value | `TaskPipeline` replaces every secret that the redactor of the attempt loaded with `***` before it writes the reason or logs it. A reason of the reviewing or fixing stages can hold text that the agent influenced, such as the first reason of the reviewer. `ReviewingStage` redacts the whole verdict first, because `FixPolicy` cuts a reason to 200 characters and a cut can leave a prefix of a secret that no later redaction finds |
| The secrets cannot be loaded when the attempt starts | the redactor of the attempt replaces the message of an exception and the reason of a stage result by `reason redacted because the secrets could not be loaded`, in the reason and in the log, so no unredacted text reaches the database. The first run of the attempt, when the attempt starts one, then fails in its preparation, because `RunPreparation` reads the same file, and the task is requeued after 60 seconds with `orchestrator error before the agent: reason redacted because the secrets could not be loaded`, or goes to `needs_human` at the attempt limit. Secrets that cannot be loaded later in the attempt do not change the redactor, which keeps the secrets it loaded at the start. `ReviewingStage` and `VerifyingStage` load the secrets again when they redact, and when that fails `ReviewingStage` replaces every reason, finding text and finding path of the verdict the same way, and `VerifyingStage` replaces every summary, detail and fired entry of the report. The reason `attempt cancelled` of a stop is a constant and is written as it is |
| `RunFinalizer` cannot save the run record | the report holds `SaveResult.NotSaved` and the task goes to `needs_human` with its reason `could not save the run record: <message>`. The git directory is released, and no action is written |
| The preparation of the implement run throws, for example `InvalidInputException` for a missing harness file, or its prompt is over the byte limit | the task is requeued after 60 seconds with the redacted message, and no sandbox starts and no run directory exists |
| The review diff has to be cut at `ReviewDiff.MaxBytes` | `ReviewingStage` starts no review run and counts no review. The task goes to `needs_human` with `the review diff is over 60000 bytes, CADE did not ask the reviewer`, with no action and no decision |
| The preparation of a fix run or a review run throws `InvalidInputException`, or its prompt is over the byte limit | `FixingStage` and `ReviewingStage` end the attempt in `needs_human` with `orchestrator error before fix round <n>: <message>` or `orchestrator error before review <n>: <message>`, because the agent has started |
| The sandbox image is not built | `ResolveImageAsync` throws `UnavailableException` in the preparation of the run, and the pipeline handler ends the attempt in `needs_human` with its message at once, for an implement, a fix and a review run |
| The agent writes a question that holds a secret | a value of `ISecretStore.Read` or a whole token of a known shape is stored and posted as `***`, and an issue task waits in `awaiting_answer` with the redacted question in its comment. A bare `sk-ant-` shorter than the token pattern is stored as it is, and the issue task waits with `QuestionComment.Withheld`, which says the question could not be shown because it contains `Anthropic key prefix`. A file task goes to `needs_human` with the first line of the redacted question |
| The agent writes a question that holds the CADE marker | the question is stored as it is. An issue task waits in `awaiting_answer` with `QuestionComment.Withheld`, which says the question could not be shown because it contains a CADE marker, and a file task goes to `needs_human` with the first line |
| A continuation finds its pull request merged or closed before the start | `needs_human` with `pull request #<n> was merged before CADE continued it` or `... was closed before CADE continued it`, and no run, workspace or sandbox. After `/retry` a closed pull request starts afresh from the base branch |
| The branch of a continued pull request is gone or no longer holds the last pushed commit | `needs_human` with the refusal of the workspace and no retry delay. The run record is a `branch_moved` and no git directory is left |
| The head of a continuation does not hold the last pushed commit | `needs_human` naming both commits, and no check or review runs |
| The pull request is merged or closed while a continuation runs | `needs_human` at the gate with `pull request #<n> was merged while CADE worked on it`, and nothing is pushed. An external review round that changed nothing does not reach the gate. It returns to `delivered` without the label and the comment |
| The external review of one pull request cannot be read, for example GitHub answers 403 or the policy file is invalid | the merge observer logs a warning with the redacted message, writes no row and reads the window again on the next pass |
| A continuation with the source `ExternalReview` has no request | `RunningStage` throws `InvalidOperationException` before the run, and the task is requeued like any error before the agent. The claim gives that source only with the request of a started round, so this is a bug and not a state of the data |
| The owner's `/fix` waits when a review window ended | the merge observer leaves the window unread, writes no row and logs one line, and the poller applies the `/fix` |
| A command of the owner is not posted yet when a review window ends | the window is not listed until the action is no longer `pending` |
| The remote branch of a continuation gained a commit during the run | the fast-forward push is refused, the action fails at once and the task goes to `needs_human` with the failure report, see [Outbox](outbox.md#retries-and-failure) |
| A stage result for `queued` or `delivering` carries actions | `InvalidOperationException`, handled like any other stage error. Nothing is written for the result |
| The policy file or the verification file is invalid at the gate | `needs_human` with `orchestrator error before the policy gate: <message>`, and no action. An issue task reaches the gate without the checks of `cade enqueue`, so a broken file shows here |
| The planner proposes a split that holds a secret | every secret value is stored, recorded in the decision and posted as `***`. A title whose redacted form breaks a title rule turns the split into a refused one |
| `ProposeSplitAsync` gets a plan run without a recorded split | `InvalidOperationException` `Plan run <id> has no recorded split.`, handled like any other stage error after the agent started. Nothing is written for the result |
| The comment with the split proposal fails for good | The epic goes from `awaiting_decision` to `needs_human` and gets a failure report. A failed label of the proposal changes no state, see [Outbox](outbox.md#retries-and-failure) |
| The change touches `.github/workflows/` | An issue task waits in `awaiting_decision` with the labels and the patch comment, and a file task goes to `needs_human`. Nothing is pushed in either case |
| The gate comment or a gate label action fails for good, for example a comment that holds a secret | The action is `failed` and the task goes to `needs_human`, because a gate action is a delivery action. The pull request stays open, see [Outbox](outbox.md#retries-and-failure) |
| The task has a leased state with no registered stage | `InvalidOperationException`, handled like any other stage error |
| The lease is lost during a stage or a write | `RunAsync` returns `null` and writes nothing |

## Tests

`PipelineFixture` in `tests/Cade.Tests/Support/Pipeline` builds the pipeline on a `RunScenario` and a fresh test database, see
[Testing](testing.md). Each test enqueues its own task and claims it as `w1`.

| Test | What it proves |
|---|---|
| `Report_maps_to_the_next_state` | the nine rows of the outcome table other than `BranchMoved`, each with its next state, reason and delay |
| `Failed_agent_without_a_result_names_its_exit_code` | `agent failed (exit <code>)` when the agent sent no result line |
| `Unsaved_record_needs_a_human_with_the_last_error` | a committed run whose record was not saved goes to `needs_human` with the reason of `NotSaved`, the last error of the record |
| `Fake_success_reaches_delivering_with_push_and_pull_request_actions` | the task is `delivering` with no lease, `seq` 1 pushes the commit that is at the agent branch of the git directory, `seq` 2 opens a pull request whose body holds the task, the run id, the runtime, the ladder rows and the policy gate note, `seq` 3 to 5 are the gate actions, the implement and review rows exist, the workspace folder is gone and the git directory stays |
| `Issue_task_delivers_a_body_that_closes_its_issue` | the body of an issue task starts with `Closes #12`, names the issue, holds no text of the issue and lists the changed file between the fence lines |
| `Passing_ladder_and_approving_review_reach_delivering` | the implement row holds `verification` passed, the review row holds the verdict with its `recordedAt`, and the body holds the rows of the ladder, the review and `Fix rounds` 0 |
| `Failed_check_goes_through_a_fix_round_and_delivers` | a failing check starts one fix run whose prompt holds the check output, the push carries the fix commit whose parent is the implement commit, the implement git directory is gone and the body names the fix run |
| `Third_failure_ends_in_needs_human_with_a_failure_report` | a check that always fails gives two fix rounds, three verifier runs (three distinct `-verify-<n>` run ids), the reason `verification failed after 2 fix rounds: Checks: failed: ok (exit 1)`, no outbox row and no git directory |
| `Reviewer_request_for_changes_starts_a_fix_round` | a first verdict `request_changes` starts a fix run whose prompt holds the reason, and the second verdict delivers |
| `Over_the_size_limit_twice_ends_with_a_split_suggestion` | a project with one production file allowed gets one fix round and then `needs_human` with the split suggestion, and the file task writes no action |
| `Binary_pending_file_fails_the_gate_and_gets_fix_rounds` | an agent that makes the pending file binary fails the specification gate, gets two fix rounds and ends in `needs_human` with the gate failure as reason, not an orchestrator error |
| `Integrity_rules_are_recorded_but_do_not_block` | a deleted test file still delivers, the body and the stored report name both fired rules |
| `Routine_delivery_labels_the_pull_request_and_records_the_proposal` | five actions in `seq` order with the gate labels, the removal of the other label and the comment, their keys, one `decisions` row whose `proposed_at` is the `recordedAt` of the review run, and the `Policy gate` note |
| `Fired_rule_labels_the_pull_request_as_needing_a_decision` | a deleted test file gives the category `deleted-files-or-public-api`, `agent:needs-decision`, the removal of `agent:routine`, three rules in the fenced list and no path outside the fence |
| `Workflow_change_is_held_and_never_pushed` | an issue task whose agent adds a workflow file is `awaiting_decision`, with `add_labels` and then `post_comment` on the issue, no `push_branch` or `open_pull_request` row, no decision and no git directory |
| `Held_workflow_patch_is_redacted_before_it_is_posted` | a `ghp_` token in the held patch is `***` in the comment and in the stored payload |
| `Workflow_change_of_a_file_task_needs_a_human` | the reason is `the change touches workflow files, CADE never pushes them` and no action is written |
| `Renamed_workflow_is_held_in_the_pipeline` | a test file renamed into `.github/workflows/` is held and its old path stays inside the fence |
| `Fix_round_adding_a_workflow_is_held` | a fix round that adds the workflow file after a failed check is held, and nothing is pushed |
| `Reviewing_step_keeps_the_review_run` | after a request for changes and a second review, the proposal names the second review run |
| `Cut_review_diff_skips_the_reviewer_and_needs_a_human` | a large migration plus a lock change exceeds the byte limit and gives `needs_human` with the reason above, no review run, no `decisions` row and no action |
| `Reviewer_gets_the_package_lock_summary_read_at_base_and_head` | a lock file that exists at the base and changes at the head reaches the review prompt as the `Package lock` block with an added, a removed and a changed package, and not as a patch or on the `Left out` line |
| `Package_lock_without_a_base_file_is_all_added` | a lock file that the agent adds reads as null at the base and every package is added |
| `Broken_package_lock_gives_a_note_and_the_review_still_runs` | a lock file that is not JSON gives the `could not be read` line and the task still reaches `delivering` |
| `Hold_comment_that_would_be_refused_shows_no_patch` | a workflow patch that holds the CADE marker still gives `awaiting_decision`, and the comment says the patch could not be shown |
| `Hold_comment_shows_no_patch_when_the_secrets_cannot_be_loaded` | a secret store that cannot be read at the gate still gives `awaiting_decision` and the withheld comment |
| `Unreadable_secrets_withhold_the_hold_comment` | a secrets file that is emptied when the gate starts gives `awaiting_decision` and the withheld comment through `SecretsFileStore.TryRead` |
| `Invalid_policy_at_the_gate_needs_a_human` | an invalid `policy.json` gives `orchestrator error before the policy gate` and no action |
| `Fix_run_that_cannot_save_its_record_leaves_no_git_directory` | a fix run that commits but whose record save fails gives `could not save the run record: disk full` and no git directory is left |
| `Reason_from_a_follow_up_step_is_redacted_before_it_is_stored` | a stage result whose reason holds the GitHub token is stored with `***` |
| `Reviewer_reason_with_a_token_at_the_cut_is_redacted_before_it_is_cut_and_stored` | a reviewer reason with the GitHub token across character 200 leaves no prefix of 8 characters in the task reason, the stored verdicts or the fix prompts |
| `Step_reason_is_withheld_when_the_secrets_cannot_be_loaded` | a secret store that cannot be read gives the reason `reason redacted because the secrets could not be loaded` |
| `Stop_keeps_its_reason_when_the_secrets_cannot_be_loaded` | a stop with a secret store that cannot be read still stores `attempt cancelled` |
| `Unreadable_secrets_redact_the_reason` | an empty secrets file fails the preparation of the implement run and requeues the task with `orchestrator error before the agent: reason redacted because the secrets could not be loaded`, and no sandbox starts |
| `Check_output_with_secrets_is_redacted_before_it_is_stored_and_used` | a check output with the GitHub token and a `ghp_` token is stored in `runs.result` and reaches every fix prompt with `***` |
| `Verification_report_is_replaced_when_the_secrets_cannot_be_loaded_for_it` | a secret store that cannot be read after the first verifier container starts leaves the stored summary and details as `reason redacted because the secrets could not be loaded` |
| `Stop_thrown_by_a_step_spends_no_attempt` | a stage that cancels the token and throws `OperationCanceledException` queues the task with `max_attempt` 4 through the handler of the pipeline |
| `Missing_verdict_ends_in_needs_human_without_a_fix_round` | a review run with no verdict gives `review 1 failed` and no fix run row |
| `Verifier_infrastructure_error_ends_in_needs_human` | a runtime that throws when a check starts gives `orchestrator error` and no outbox row |
| `Question_from_an_issue_task_waits_for_the_answer` | an issue task whose agent left a question is `awaiting_answer` with the reason `agent asked a question`, two outbox rows (the fenced question comment, then the label) with their keys, the question and `askedAt` in `runs.result`, no `push_branch` row and no git directory |
| `Question_with_changes_still_waits_and_drops_the_commit` | a run that committed and asked is `awaiting_answer`, writes no push, starts no verifier or review run, leaves no git directory and no branch on the remote |
| `Question_from_a_file_task_needs_a_human` | the reason is `agent asked a question: ` and the first line, no action is written and the question is in `runs.result` |
| `Question_from_a_file_task_with_a_secret_needs_a_human` | a file task whose question holds the Claude token gives `needs_human` with the reason `agent asked a question: Is *** the right token?`, that redacted question in `runs.result`, no action written, and the token in no column of the task or the run |
| `Long_first_line_of_a_question_is_cut_in_the_reason_of_a_file_task` | the first line of the reason is cut at 200 characters |
| `Question_with_a_secret_is_posted_redacted` | a question holding the Claude token gives `awaiting_answer` with the reason `agent asked a question`, `Is *** the right token?` in `runs.result`, the comment of that question and then the label, and the token in no column of the task or the run |
| `Question_with_the_marker_is_posted_withheld` | a question holding `<!-- cade` gives `awaiting_answer` with the reason `agent asked a question`, a comment that says the question could not be shown because it contains a CADE marker and that `CommentChecks.Check` accepts, then the label, and a stored question |
| `Question_with_a_foreign_token_is_stored_and_posted_redacted` | a `ghp_` token that is not one of CADE's values is `***` in the stored question and in the comment body, and the token is in no run row or action payload |
| `Failed_run_with_a_question_keeps_its_failure` | a failed agent that left a question gives the reason `agent failed ...`, no action and no stored question |
| `Fix_command_continues_the_open_pull_request` | the run ids end in `-fix-1`, the workspace starts at the pushed commit, the push row is fast-forward only, the prompt holds the quoted request and the question paragraph, the outbox dispatcher then pushes the commit on top of the pushed one, updates pull request 7 without creating another, and the task is `delivered` with the new `pushed_sha`. No second `decisions` row exists and the proposal sentence is missing from the gate comment |
| `Continuation_ladder_compares_against_the_merge_base` | the owner's commit is in the change list of the body and the review prompt, a later commit on the base branch is in neither, and the push starts at the owner's commit |
| `Continuation_size_limit_ignores_the_owners_commits` | two owner commits beyond a limit of one file still pass, because only the agent's file counts |
| `Continuation_size_limit_still_counts_the_agents_own_change` | an agent that adds two files under a limit of one gets the split suggestion |
| `Ladder_fix_round_of_a_continuation_is_fix_2` | the fix runs are `-fix-1` and `-fix-2`, and the body names the second |
| `Continuation_allows_two_ladder_fix_rounds` | a check that always fails gives the runs `-fix-1`, `-fix-2` and `-fix-3` and then `needs_human` |
| `Pull_request_merged_during_the_fix_needs_a_human` and `Pull_request_closed_during_the_fix_needs_a_human` | a state that changed after the claim gives `needs_human` with the reason of the gate, no action and no new decision |
| `Merged_pull_request_before_the_start_needs_a_human_without_an_agent` | no sandbox starts and no run row exists |
| `Closed_pull_request_before_the_start_needs_a_human` | a close after a `/fix`, a retry from before the close and an answer without a retry give `needs_human` with no run |
| `Operator_retry_after_a_closed_pull_request_starts_from_the_base_branch` and `Answer_after_a_fresh_start_continues_the_fresh_attempt` | `cade retry` after a close starts afresh, and an answer after a retry keeps the fresh start |
| `Owner_workflow_commit_does_not_hold_a_continuation` and `Continuation_that_adds_a_workflow_is_held` | an owner's workflow commit on the branch gives the category `workflows-or-ci` and a delivery, and a workflow change by the agent is held |
| `Retry_after_a_closed_pull_request_starts_from_the_base_branch` | the run is an implement run from the base branch, the push is not fast-forward only, a new pull request is created and a second `decisions` row follows the closed one |
| `Missing_branch_of_an_open_pull_request_needs_a_human_without_a_retry` and `Rewritten_branch_of_an_open_pull_request_needs_a_human_naming_the_commit` | the two refusals of the workspace end in `needs_human` with their text, no sandbox starts and no git directory is left |
| `Moved_branch_records_branch_moved` | a branch rewritten off the base ends the task in `needs_human` with the refusal naming the last pushed commit, and the run row is `branch_moved` |
| `Other_workspace_failure_of_a_continuation_still_retries` | a failure that is no refusal still requeues the task |
| `Continuation_that_lost_the_last_pushed_commit_needs_a_human_naming_both_commits` | a git adapter that denies the ancestry ends the attempt in `needs_human` with both commits and no action |
| `Question_in_a_continuation_takes_the_same_path_as_in_a_first_run` and `Continuation_without_changes_needs_a_human` | a question of a continuation is stored and ends a file task in `needs_human`, and a continuation without changes gives `agent made no changes` |
| `Actions_on_a_requeue_are_refused` and `Actions_on_a_delivery_result_are_refused` | a verifying stage that builds a `Transition` to `queued` or `delivering` with actions while it runs ends the task in `needs_human` with `orchestrator error: ...` and no outbox row |
| `Agent_without_changes_ends_in_needs_human` | `agent made no changes`, no action, and no folder, git directory or archive |
| `Failed_agent_ends_in_needs_human_with_an_archived_workspace` | the reason starts with `agent failed`, the workspace is archived, the git directory is gone and the run row is `agent_failed` |
| `Hanging_agent_times_out_into_needs_human` | `agent timed out` and an archived workspace |
| `Commit_with_a_secret_ends_in_needs_human_without_actions` | the reason names `CLAUDE_CODE_OAUTH_TOKEN`, the token is in no column of the task or the run, and no action is written |
| `Lost_lease_ends_the_attempt_without_writing_the_task` | after another worker took the lease, `RunAsync` returns `null`, the row keeps the other holder and its state, and no action exists |
| `Cancelled_attempt_returns_the_task_to_queued` | a cancel during the agent requeues the task at once on attempt 1 with `max_attempt` 4 and archives the workspace |
| `Stop_on_the_last_attempt_requeues_instead_of_parking` | with `max_attempt` 1 a stop queues the task with `max_attempt` 2 and the reason `attempt cancelled` |
| `Stop_reported_by_a_later_step_spends_no_attempt` | a verifying stage that cancels the token and returns `StageResult.Cancelled` queues the task with `max_attempt` 4 |
| `Cancelled_result_without_a_stop_still_counts` | the same result without a cancelled token queues the task through `RequeueAsync` with `max_attempt` 3 |
| `Transition_takes_its_path` | a `Transition` to `needs_human` with one action stores the state, the reason and the action |
| `Requeue_takes_its_path` | a `Requeue` with a delay of 60 seconds that spends the attempt queues the task with its reason, `available_at` more than 55 seconds ahead and `max_attempt` 3 |
| `Deliver_takes_its_path` | the `Deliver` of the gated stage leaves the task in `delivering` without a lease, with the push and the pull request as the first actions and the git directory kept |
| `Cancelled_takes_its_path` | with `max_attempt` 1 a first stage that cancels the token and returns `StageResult.Cancelled` queues the task at once with `max_attempt` 2 and the reason `attempt cancelled` |
| `Stop_does_not_spend_the_attempt` | with `max_attempt` 1 a first stage that throws `OperationCanceledException` under a stop queues the task on attempt 1 with `max_attempt` 2 and the reason `attempt cancelled` |
| `Error_before_the_agent_requeues_with_a_delay` | a failed workspace creation requeues the task with `available_at` more than 55 seconds ahead and a run row `orchestrator_error` |
| `Error_before_the_agent_at_the_limit_goes_to_needs_human` | with `max_attempt` 1 the reason ends with `, no attempts left` |
| `Missing_project_harness_requeues_before_any_sandbox` | an unknown project requeues the task, no sandbox starts and no run directory exists |
| `Preparation_error_is_redacted_before_it_is_stored` | a preparation error whose message holds the GitHub token requeues the task with `***` in the reason |
| `Implement_with_an_oversized_prompt_requeues_with_a_delay` | an implement prompt over 120 000 bytes requeues the task with `orchestrator error before the agent: The rendered implement prompt has <n> bytes, over the limit of 120000.`, `available_at` more than 55 seconds ahead, no sandbox and no run directory |
| `Review_with_an_oversized_prompt_needs_a_human` | a review prompt over 120 000 bytes gives `needs_human` with `orchestrator error before review 1: The rendered review prompt has <n> bytes, over the limit of 120000.`, no review run row and no action |
| `Fix_with_an_oversized_prompt_needs_a_human` | a failing check and a fix prompt over 120 000 bytes give `needs_human` with `orchestrator error before fix round 1: The rendered fix prompt has <n> bytes, over the limit of 120000.`, no fix run row and no action |
| `Stop_after_the_run_settled_still_writes_the_outcome` | a stop that arrives after the run finished with a failed agent still ends the task in `needs_human` with the agent failure, not in `queued` |
| `Record_save_failure_after_the_agent_ends_in_needs_human` | a failing record store gives `could not save the run record: disk full`, the pipeline releases the git directory and no action exists |
| `Step_error_after_the_agent_goes_to_needs_human_without_the_token_and_releases_the_git_directory` | the GitHub token in the message of a failing stage is `***` in the reason, and the git directory is released |
| `Step_error_before_the_agent_requeues` | a failing first stage requeues the task with the message |
| `Transient_failure_after_the_agent_requeues` | a `TransientException` from the verifying stage requeues the task with `transient failure: <message>`, `available_at` more than 55 seconds ahead and `max_attempt` 3 |
| `Unavailable_before_the_agent_needs_a_human` | an `UnavailableException` from the first stage gives `needs_human` with the message while attempts are left |
| `Environment_failure_takes_its_category_path` | a failing first stage requeues a `TransientException` and gives `needs_human` with the message for a `StateChangedException`, an `UnavailableException` and a `StoredDataException` |
| `Fake_agent_in_docker_reaches_delivering` | the same success path against the containers, with five actions, a verifier run and a review run, the implement row holding `verification` passed, and no container or network of the run left. It needs the fake Claude image and the proxy container |
| `Steps_of_the_run_kind_run_in_order` and `Missing_step_list_throws` | `RunPipeline` runs the steps of the definition that serves the request and throws `No run kind definition is registered for FixRequest.` when there is none |
| `Fix_and_review_lists_are_registered` | `AddCadeApplication` registers six definitions, the fix definition with the same six steps as the implement definition and the review definition with `AnswerStep` only |
| `Only_implement_and_fix_lists_keep_a_document` | the registered definitions of `RunKind.Implement` and `RunKind.Fix` hold one `KeepDocumentStep`, right behind `RunAgentStep` and before `CommitChangesStep`, and no other definition holds one |
| `Read_only_kind_list_has_no_commit_scan_or_push_step` | the registered definitions of `RunKind.Plan`, `RunKind.Sweep` and `RunKind.Triage` hold no `CommitChangesStep`, `ScanCommitStep` or `FinishCommittedStep`, and their shapes ask for no sidecars |
| `Body_names_the_runtime` and `Body_lists_step_notes_after_the_record` | the runtime row and the note rows of the pull request body |
| `Note_with_a_pipe_cannot_break_the_table` | a `\|` and a line break in a trusted note give one row of the table |
| `Plain_step_note_renders_quoted` | a note built with the constructor shows its result as a code span, see [Run records](run-records.md#tests) for the other cases of `PullRequestBodyTests` |
| `FixPolicyTests` | the seven rows of the verification policy, the approval, the request for changes with and without rounds left, the one line reason, the oversize stop as `StopOversize`, and a result that starts a fix or stops |
| `FixBriefsTests` | the failed rungs in order, the reasons of the reviewer, the quoted owner request with an empty one, the cut at the limit and the two largest prompts below the argument limit |
| `LadderNotesTests` | the notes in order, the count of findings and the names of the fix runs |
| `AttemptTests` | each of the ten `Required*` accessors of `Attempt` throws `InvalidOperationException` naming its missing fact, `RequiredCommit` for a latest run without a commit |
