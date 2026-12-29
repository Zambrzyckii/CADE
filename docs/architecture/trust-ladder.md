# Trust ladder

## Purpose

The policy gate sits between the review and the delivery of a task. It puts the change of the attempt in a category with
rules that need no model, labels the pull request as routine or as needing the owner's decision, and holds every change
to GitHub Actions workflows. It also records the reviewer's merge proposal before the owner's decision. CADE acts on
none of it yet, because every category stays at the autonomy level `Ask`. The owner merges, on GitHub or with the button
of the panel, and the worker merges on that click alone. No agent, stage or night run can ask for a merge while every
category is at `Ask`. The recorded proposals are the data that would show whether a higher level could work.

The gate is `PolicyGate.Evaluate` in `src/Cade.Application/Policy/PolicyGate.cs` and the stage that calls it is
`GatedStage` in `src/Cade.Application/Tasks/Stages/GatedStage.cs`. The stage handles the state `gated`, see
[Task pipeline](task-pipeline.md#the-gated-stage). The rules of one project are in
`harness/projects/<project>/policy.json`, see [Harness](harness.md#project-policy).

## How it works

```mermaid
flowchart TD
    A[GatedStage, state gated] --> B[ReadPolicy and ReadVerification]
    B -->|InvalidInputException| N[needs_human]
    B --> C[PolicyGate.Evaluate]
    C --> D{change under .github/workflows/}
    D -->|issue task| E[awaiting_decision, labels and patch comment]
    D -->|file task| N
    D -->|no| F[level from IAutonomyPolicy, MergeProposal, note]
    F --> G[DeliverAsync, state delivering]
    G --> H[decisions row]
    G --> I[push, pull request, labels, gate comment]
```

`PolicyGate.Evaluate(task, labels, changes, ownChanges, report, policy, sizeIgnored)` is a pure function. It reads the task, the
labels that the issue carried when CADE took it in, the `ChangeSet`, the `ChangeSet` of the agent's own changes, the `VerificationReport` and the `ProjectPolicy`,
and it returns a `GateResult` with three parts.

| Part | Meaning |
|---|---|
| `Category` | The one category of the pull request |
| `Fired` | Every rule that fired, as a list of `FiredRule` with a category and a detail |
| `HeldWorkflows` | The changes of `ownChanges` whose path or old path starts with `PolicyGate.WorkflowPrefix`, `.github/workflows/`, or equals `.github/workflows` or `.github`, in any letter case |

`IsRoutine` is true when nothing fired, and `HoldsWorkflows` is true when `HeldWorkflows` is not empty. The gate reads the whole
`ChangeSet` for the never-alone rules. `sizeIgnored`, which is `SizeLimit.Ignored` of the project, is used only when a
routine category counts lines, so a migration or a lock file that the size rung ignores still fires a never-alone rule.

### Categories

The category is the first of these that applies.

1. The first never-alone category that fired, in the order of `NeverAloneCategory.All`.
2. The first routine category of `policy.json`, in file order, whose conditions all hold.
3. `defaultCategory` of `policy.json`.

A routine category holds when every condition that it sets holds. `policy.json` refuses a routine category with no
condition, so one category cannot match every change.

| Condition | Holds when |
|---|---|
| `onlyPaths` | every change is covered by a pattern. A renamed file counts only when both its paths match |
| `kinds` | the kind of the task is one of the listed kinds |
| `labels` | the issue carried one of the listed labels. A file task has no labels, so it never holds |
| `maxLines` | the added and removed lines of the non-binary files that `sizeIgnored` does not cover are at most this number. Production and test lines are counted together |

### Never-alone rules

Four categories fire from code, and six take paths from `policy.json`. A category can fire from both, and then `Fired`
holds the built-in rule first. The detail of a rule lists at most `PolicyGate.MaxPathsShown` (5) paths and then
`and <n> more`. A `|` or a line break in a path becomes `?`.

| Category | Fires when | Detail |
|---|---|---|
| `workflows-or-ci` | a path or old path starts with `.github/workflows/` or equals `.github/workflows` or `.github` (built in), or matches the paths of the category | `workflow files changed: <paths>` or `paths match <patterns>: <paths>` |
| `dependencies` | a path or old path matches the paths of the category | `paths match <patterns>: <paths>` |
| `migrations` | the same | `paths match <patterns>: <paths>` |
| `auth-or-secrets` | the same | `paths match <patterns>: <paths>` |
| `deleted-files-or-public-api` | a change is deleted (built in), or a path matches the paths of the category | `files deleted: <paths>` or `paths match <patterns>: <paths>` |
| `weakened-tests` | the `Integrity` rung has `Fired` entries (built in) | each entry of the rung, one rule for each |
| `specification` | the task is of the kind `spec` (built in) | `the task is a spec` |
| `harness` | a path or old path matches the paths of the category | `paths match <patterns>: <paths>` |

The built-in rules hold whatever `policy.json` says, so a project cannot widen CADE's own autonomy by leaving a
category out. The rung is found by `IntegrityRung.RungName`, see [Verification ladder](verification-ladder.md#integrity-rules).
A renamed file matches when either of its paths does, and the detail names the path that matched.

### Labels

`DeliveryActions.For` writes three actions after the pull request, each with the purpose `gate`.

| Action | Labels |
|---|---|
| `add_labels` | `agent:routine` when nothing fired, else `agent:needs-decision`, and `agent:awaiting-owner` |
| `remove_labels` | the other one of `agent:routine` and `agent:needs-decision`, so a pull request that was labelled before never carries both |
| `post_comment` | the gate comment, see below |

All three target the pull request through its head branch. The labels are in `AgentLabels.Writable`. CADE never adds
`agent` to a pull request or removes it, and no label action can carry `agent`. On an issue that exists, CADE writes
`agent` only when the owner gave that issue to CADE in the panel, with the action `start_issue`. A finished pull request
loses `agent:awaiting-owner`. The merge observer passes a `remove_labels` action with the purpose `finished` to
`RecordPullRequestStateAsync` when it records a merge or a close, see
[Task queue](task-queue.md#dependencies-and-merges). The two gate labels are not repaired afterwards, because only the
gate result of the attempt knows which one applies, see [Intake](intake.md#label-repair).

### Gate comment

`GateComment.For(gate, proposal)` in `src/Cade.Application/Intake/PostedComments/GateComment.cs` builds the comment of the pull
request.

1. `CADE put this pull request in the category <category>.`
2. `No rule of the policy gate fired.` when nothing fired. Otherwise `These rules need the owner's decision.`, a blank
   line and one line `<category>, <detail>` for each fired rule inside `CommentText.Fenced`.
3. With a proposal, `The reviewer proposes to merge it as is.` or
   `The reviewer proposes that the owner reviews it before merging.`
4. `CADE does not merge by itself at level Ask. Merge or close the pull request, on GitHub or in the panel, or reply /fix and the change you want.`

The paths, the policy patterns and the integrity entries come from the agent or from the project, so they stand only
inside the fence, where GitHub renders no mention, link, image or issue reference. The category names are CADE's own and
may stand outside it. The verification text in the integrity entries was redacted when the report was made, see
[Verification ladder](verification-ladder.md#how-the-stages-drive-the-ladder), and the comment does not redact it again.

The comment is at most `CommentText.MaxBytes`, through `CommentBudget.Fit`, see [Intake](intake.md#comment-budget). The
fired rules are cut by lines to the room that is left. When a long run of backticks makes the fence longer and the comment
still does not fit, the room is halved again until it does, and below 64 bytes the fence is left empty. The first and the
last line are never cut.

### Workflow changes

A change that adds, renames into or renames out of `.github/workflows/` is never pushed. The same holds for a change whose path
or old path is exactly `.github/workflows` or `.github`, such as a symlink that replaces the folder. The check ignores letter case,
reads the old path of a rename, and runs over the change set of the last verification, so a workflow file that a fix round
adds is held too. A held change writes no `push_branch` and no `open_pull_request` action.

| Task | Result |
|---|---|
| issue task | `awaiting_decision` with the reason `workflow change held`. The stage writes `add_labels` of `agent:needs-decision` and `agent:awaiting-owner` on the issue, then `post_comment`, both with the purpose `workflow-hold`. The labels come first, so a refused comment cannot skip them |
| file task | `needs_human` with the reason `the change touches workflow files, CADE never pushes them`, because a file task has no issue to comment on |

The task waits in `awaiting_decision` and not in `needs_human`, because a `/retry` on `needs_human` would write the same
workflow change again. The owner closes the issue to drop the task, or makes the change himself. Only the closing of the
issue moves the task, see [Task states](task-states.md).

`WorkflowHoldComment.For(held)` builds the comment. The text `CADE held this change back, because it changes GitHub Actions
workflows, which CADE never pushes.` is followed by a `<details>` block with the fixed summary `Patch of the workflow files`.
It holds the patches of every held change in one block inside `CommentText.Fenced` with the info string `diff`. The last
line is `Close this issue to drop the task. To make the change, commit it yourself.` No path stands outside the fence,
because the patch holds the paths. The patch is cut to the room that is left, with the same halving as the gate comment.

The patch is text that the agent wrote and it reaches an issue comment, so `GatedStage` redacts the patch of each held
change with the secrets of `ISecretStore` and the token patterns before it builds the comment. `WorkflowHoldComment.For`
itself does not redact. The stage loads the secrets once with `ISecretStore.TryRead`, redacts the patches with them and
checks the comment through `CommentDraft.Prepare` with `CommentChecks.Check`, as `PostCommentHandler` will. A refusal
gives `WorkflowHoldComment.Withheld(<reason of the refusal>)`
instead, and secrets that cannot be loaded give `WorkflowHoldComment.Withheld("the secrets could not be loaded")`. A withheld
comment holds no patch, and no label of a secret check contains a needle of `SecretScanPolicy`, so the handler accepts it.

### Shadow decisions

At the level `Ask` CADE only records what it would have proposed. `GatedStage` sets `Attempt.Proposal` to a
`MergeProposal` with the category, the `MergeRecommendation` of the reviewer's verdict and the id of the review run.
`ReviewingStage` keeps that run id on the attempt, so after a fix round the proposal names the last review.

`ITaskQueue.DeliverAsync` writes the proposal in the transaction that moves the task from `gated` to `delivering` and
writes the delivery actions, see [Task queue](task-queue.md#delivering). The `decisions` row has the action `merge`, the
category, the proposal `merge_as_is` or `needs_owner`, and the review run. The enum is stored through
`MergeRecommendationNames`, never through `ToString()`.

| Column | Value |
|---|---|
| `proposed_at` | `result->>'recordedAt'` of the review run, the time the verdict was stored. It is not the time of the delivery, so the proposal predates everything the owner does afterwards |
| `decision`, `decided_at` | empty until the pull request is merged or closed. The merge observer then sets them, see [Task queue](task-queue.md#dependencies-and-merges) |

The proposal is written with the delivery or not at all. A lost lease writes no row and no action. A review run without
`recordedAt` throws and rolls the delivery back. A task has one open `merge` row, meaning one whose `decision` is null. An
attempt that makes a proposal rewrites that row in the same transaction with the new category, proposal, review run,
`proposed_at` and `reviewed_sha`. That is an attempt after a delivery that failed before the pull request existed, so the
decision is never compared with the code of a failed attempt, and an external review round. The database column rules are in
[Database](database.md#decisions).

An external review round proposes again. The owner did not ask for it and has not decided yet, so the new proposal is as
independent of him as the first one, and its `reviewed_sha` is the commit he finds on the pull request. The commit of the
round therefore counts neither for nor against CADE. A merge at that commit is `merged_as_is` when the owner applied no
`/fix` on the task. See [Task pipeline](task-pipeline.md#the-external-review-round).

A continuation after `/fix` writes no decision and sets no proposal, because a proposal made after the owner's request would
not be independent of it. The first proposal stays, and the owner's decision is recorded on it. The decision is `merged_as_is`
only when the merged head equals `reviewed_sha`, the commit the review of that proposal saw, and the owner applied no `/fix`
on the task. Every other merge is `merged_after_changes`. That covers a commit of the owner on the branch and every merge
after an applied `/fix`, also when its run made no new commit or when it was on an earlier pull request of the same task. See
[Task queue](task-queue.md#dependencies-and-merges).
A closed pull request is `closed` after a `/fix` as well. The gate still runs on a continuation, so a workflow change added by the agent is held. Only the agent's own changes are held, because CADE pushes nothing else, and a workflow file that the owner committed to the branch does not hold the pull request. It still counts for the category, so the pull request gets `workflows-or-ci`. `PolicyGate.Evaluate` takes the agent's own changes as its `ownChanges` argument for this. The gate labels and the gate comment
are written again for the new attempt, without the proposal sentence. After an external review round the gate comment has it.

On a continuation the integrity rules and the size limit judge only what the agent changed in this attempt, from the branch
tip it started at, so the owner's own commits cannot fire `weakened-tests` or fail the size limit. The gate reads the change
set from the merge base, so a built-in rule such as deleted files also sees the owner's commits, see
[Task pipeline](task-pipeline.md#continuing-a-pull-request).

The split of an epic is a second kind of decision. `RunningStage` returns `StageResult.Propose` with a `SplitDecision`,
the redacted split and the id of the plan run, and `ITaskQueue.ProposeSplitAsync` writes it in the transaction that moves
the task from `running` to `awaiting_decision`, see [Task queue](task-queue.md#split-proposals). The `decisions` row has
the action `approve_split`, the category `split` (`SplitDecision.Category`), the proposal `split`, the plan run as
`proposal_run_id`, `result->>'recordedAt'` of the plan run as `proposed_at`, and the split as `payload`. The words of
its `decision` are `approved` and `rejected`, `DecisionNames.Approved` and `DecisionNames.Rejected`. The row
stays open while the task waits for the owner. `ApplyCommandAsync` of the issue ledger sets `approved` for his
`/approve` and `rejected` for his `/reject`, see [Intake](intake.md#owner-commands). The claim counts the rejected rows, and two
rejections since the last `/retry` stop the epic in `needs_human`, see
[Task pipeline](task-pipeline.md#epics-and-the-split). A split row is never compared with a pull request, and the merge
observer decides only `merge` rows.

The filing of a finding is a third kind of decision. `IFindingStore.ApplyTriageAsync` writes it for each `file` verdict of
a triage, in the transaction that stores the verdict and writes the action that opens the issue, see
[Intake](intake.md#the-filed-finding). The `decisions` row belongs to the finding and not to a task. It has the action
`file_finding`, the category `finding` (`TriagedFinding.Filed.Category`), the proposal `file`, the triage run as
`proposal_run_id`, `result->>'recordedAt'` of the triage run as `proposed_at`, and the issue as the triage wrote it as
`payload`. The words of its `decision` are `accepted` and `rejected`, `DecisionNames.Accepted` and
`DecisionNames.Rejected`. The row stays open until the owner answers on the filed issue. `FindingVerdicts` of the issue
poller then sets `accepted` when the issue carries `agent` and `rejected` when it is closed or gone, through
`AcceptFindingAsync` and `RejectFindingAsync` of the issue ledger, see
[Intake](intake.md#filed-issues-and-the-owners-verdict). A finding whose issue was never created keeps an open row.

### Self-start gate

The self-start gate decides whether CADE may sweep a repository and file its findings as issues without being asked. It
governs nothing else, so it changes no task, no pull request and no autonomy level. `SelfStartCheck.CheckAsync` in
`src/Cade.Application/Night/SelfStartCheck.cs` checks it for one repository. `NightLoop` calls it before the
first run of a night and stores the result in `jobs.gate`, also when the gate is open. A closed gate ends the night, see
[Worker](worker.md#night-loop).

The gate is `selfStart` of the project's `policy.json`, see [Harness](harness.md#project-policy). `ProjectPolicy.SelfStart`
holds it as one of the two cases of `SelfStartGate`.

| Case | The gate is open when |
|---|---|
| `Open` | always. The check reads no decision |
| `Thresholds` | the repository has at least `MinimumPullRequests` decided merge decisions, and at least `MinimumMergedAsIsPercent` percent of the last `MinimumPullRequests` of them are `merged_as_is` |

`RecentMergeDecisionsAsync` of the delivery ledger counts the decisions. It takes the `decisions` rows with the action
`merge` and a `decision`, newest first by `decided_at` and then by `id`. The letter case of the repository name does not
matter. A `closed` and a `merged_after_changes` decision count toward the number of pull requests and against the share. A
pull request that is still open has no decision and does not count. The share is rounded down to a whole percent, which
never changes the result, because the threshold is a whole number.

The result is a `SelfStartResult`. It holds whether the gate is open, the number of decisions read, how many of them are
`merged_as_is`, the share in percent and the rule as text. The rule is `open` or
`<n> pull requests, <p> percent merged as is`. The case `Open` gives 0 for both numbers, and the share is null when
no decision was read.

### Autonomy levels

`AutonomyLevel` has `Ask`, `ActAndReport` and `Act`, and `AutonomyAction` has `Merge`, `ApproveSplit` and `FileFinding`.
No code asks for `ApproveSplit` or `FileFinding` at this commit. `IAutonomyPolicy.LevelFor` returns
the level of an action in a category. `HarnessAutonomyPolicy` always returns `Ask`, see
[Harness](harness.md#autonomy-levels). `GatedStage` asks for the level of `Merge` in the category and writes it into
the `Policy gate` note of the pull request body, which reads `<category>, no rule fired, level Ask` or
`<category>, <n> rules fired, level Ask`. At `Ask` a category changes no action, so a never-alone category and a routine one
end the same way, with a labelled pull request that the owner merges. Never-alone categories are recorded like any other
and count toward no promotion.

Three contracts changed with the gate. Earlier versions wrote the note `Policy gate` with `not run in this version`, so
that text and its position among the notes are a contract change. A delivery used to write two actions, and it now writes
five, so a pull request gets its labels and the gate comment. A finished pull request now loses `agent:awaiting-owner`
through the action of the merge observer.

## Configuration

The policy gate has no setting of its own. The categories, the paths and the routine conditions come from
`harness/projects/<project>/policy.json`, and the ignored paths for `maxLines` come from `sizeLimit.ignored` of
`harness/projects/<project>/verifiers.json`. The names `.github/workflows/`, `PolicyGate.MaxPathsShown`, the category names
and the labels are constants in code, so no file can turn them off. The self-start gate is `selfStart` of the same
`policy.json`, and its default is `SelfStartGate.Default` in code.

## Failure modes

| Situation | Result |
|---|---|
| `policy.json` or `verifiers.json` is missing or breaks a rule when the gate runs | `needs_human` with `orchestrator error before the policy gate: <message>`, and no action |
| A change touches `.github/workflows/` | the change is held, see [Workflow changes](#workflow-changes) |
| The patch of a held change holds a secret | the comment holds `***` in its place |
| A gate action fails for good, for example a comment that holds a secret or the CADE marker | the task goes to `needs_human`, as any failed delivery action does, see [Outbox](outbox.md#retries-and-failure). The push and the pull request already happened, so the pull request stays open with the task in `needs_human` |
| The review run has no `recordedAt` | `DeliverAsync` throws `InvalidOperationException` and the task stays `gated`, so the pipeline ends the attempt in `needs_human` with the message |
| The lease is lost during the delivery | no decision and no action is written, and the pipeline returns `null` |
| The task has an open merge decision and its pull request is open | the delivery writes no second decision |
| The task has an open merge decision and no open pull request | the delivery rewrites that row with its own proposal, and still leaves one row |
| The comment about a held patch would be refused, for example because the patch holds the CADE marker | the task still waits in `awaiting_decision`, and the comment says `The patch could not be shown, <reason>.` in place of the patch, with the opening and the closing line |

## Tests

| Class | What it covers |
|---|---|
| `PolicyGateTests` | the default category, every condition of a routine category, `maxLines` with ignored and binary files, a never-alone rule that wins over a routine one and that still sees an ignored path, the order of the categories, a held workflow file in any letter case and renamed into or out of the folder, a symlink at `.github/workflows` or at `.github`, the folder path in any letter case and a rename out of `.github`, other `.github` files that fire without a hold, a deleted file, fired integrity entries, a spec task and the cut path list |
| `GateCommentTests` | the paths only inside the fence, a fence longer than a backtick run, the routine comment, the named proposal, the byte limit, the patch only inside the fence of the hold comment and its cut, and for both comments a part that makes the comment exactly `CommentText.MaxBytes` kept whole while one byte more is cut to fit |
| `HarnessAutonomyPolicyTests` | `Ask` for each never-alone category, `docs` and `code` |
| `DeliveryDecisionTests` | the decision with the delivery or not at all, the proposal time, the rewrite of the open proposal with and without an open pull request, a delivery without a proposal, the rollback without a verdict and the merge decision by the reviewed commit and the `/fix` command |
| `TaskPipelineTests` | the labels, the comment and the decision of a routine delivery and of a fired rule, a held workflow change of an issue task and of a file task, a renamed workflow, a workflow added by a fix round, the redacted patch, a hold comment that is refused or that needs unreadable secrets, the review run of the proposal and an invalid policy |
| `MergeStateTests` and `MergeObserverTests` | the `remove_labels` action of a finished pull request, written once and for a merge and a close only, and the decision of a merge after a `/fix` command |
| `PolicyFilesTests` | the routine category without a condition is refused |
| `EnumNamesTests` | the round trip and the spelling of `MergeRecommendationNames`, and that the verdict schema offers exactly the names of `ReviewApprovalNames` and `MergeRecommendationNames` |

The pipeline tests, the decision tests and the merge tests carry `[Trait("Category", "Postgres")]` and need
`cade-postgres`, see [Testing](testing.md).
