# Glossary

| Term | Meaning |
|---|---|
| Advisory lock | A Postgres lock that a connection takes by a number and holds until it releases it or closes. `MirrorLockedWorkspaceStore` holds one per repository around the mirror fetch |
| Agent CLI | The command-line agent that works inside the sandbox. Claude Code today |
| Agent ref | The branch `agent/<task-id>`. It is the only kind of ref the orchestrator pushes |
| Archived workspace | The folder of a run that did not deliver, written to a tar file under `kept/` and then deleted. Replaces "retained workspace" and "kept workspace". `IWorkspaceStore.Archive` writes it and returns an `ArchiveResult`, `Archived` or `NotArchived` |
| Attempt | One claim of a task by a worker. The number only grows, and idempotency keys contain it |
| Autonomy level | One step of the trust ladder, `Ask`, `ActAndReport` or `Act`. `IAutonomyPolicy.LevelFor` returns it for an action and a category |
| CADE | Controlled Agent Development Engine. The self-hosted harness in this repository that runs Claude Code in Docker sandboxes and turns tasks into pull requests |
| Check | One command of a project's `verifiers.json` or `architecture` list, with a name and a timeout. `cade-check <name>` runs it |
| Checks | The list of a project's checks in `verifiers.json`, `VerificationRules.Checks` in code, and the rung of the verification ladder that judges their results |
| Comment id | The number GitHub gives an issue comment, `CommentId` in code and the key of `owner_commands` in SQL |
| Continuation | An attempt that continues the open pull request of a task after the owner's `/fix`. It starts at the tip of the agent branch with the owner's commits, runs a fix run with sequence 1 whose id ends in `-fix-1`, compares against the merge base, pushes fast-forward only and writes no second decision |
| Controller | The main Claude session that executes a plan and hands tasks to implementer and reviewer subagents |
| Decision | The owner's merge decision, stored in `decisions`. The reviewer gives a verdict, not a decision |
| Definition of Ready | The rules a task spec must meet, the same for a task file and an issue task. `TaskSpec.Problems` lists every broken rule and `TaskSpec.Parse` throws the first |
| Delivery | The push, pull request, label and gate comment actions after the policy gate, in the task states `delivering` and `delivered` |
| Dependency | A task that must be merged before another task may be claimed. The task file lists it in `## Depends on` |
| Evidence | What a run leaves for later stages, the verification report, the verdict and the question, stored in `runs.result` and read through `IRunEvidenceStore` |
| Fencing token | The attempt number of a task. Every write by a worker must match it, so a worker whose lease was taken over cannot write |
| Finding | One observation in a verdict, a text of at most 2000 characters and an optional file path. A verdict holds at most 50 |
| Fix round | One fix run that follows a failed rung of the ladder. It continues from the head commit of the attempt and adds one commit on top. Its run id ends in `-fix-<n>`, and on a continuation the first round is `-fix-2`, because `-fix-1` is the continuation itself |
| Golden set | Past tasks with known success criteria, replayed to test harness changes |
| Handoff | A file in which a run records its state for the next run or the reviewer |
| Harness | Everything around the model that shapes its work. Prompts, skills, hooks, tools, verifiers, sandbox |
| Held, refused, ignored | The three words for what CADE does not do. Held means CADE paused the task and waits for the owner. Refused means CADE will not perform an action, such as an outbox action, a comment that holds a secret or a push. Ignored means CADE read an input and set it aside |
| Idempotency key | The text `task/<task key>/attempt/<n>/<action type>[/<purpose>]`, where the purpose is there only when given, that makes an outbox action unique, so it is never written twice. An action of an issue uses `issue/<issue key>/<action type>/<purpose>` |
| Intake | The loop that turns labelled issues into tasks, repairs labels and applies owner comments. `IssuePoller` runs it and `IssuePollerService` hosts it |
| Issue key | The number in the `id` column of an `issues` row, `IssueKey` in code. Outbox actions of an issue carry it |
| Issue number | The number of an issue in its repository, `IssueNumber` in code and `issues.number` in SQL. GitHub numbers issues and pull requests in one series, so `IssueNumber.Of` turns a pull request number into the issue number of the same pull request |
| Issue target | An issue or a pull request, as GitHub's issues API sees both |
| Issue task | A task whose id is `<project>-issue-<number>`, read by `IssueTaskIds`. Its spec may refer to other issues of the same project as `#<number>` |
| Lease | The time until which one worker holds a task. `RenewAsync` extends it, and `ReapAsync` takes back a task whose lease ran out |
| Lease holder | The slot that holds a lease, written `<machine>:<pid>:<slot>`, `Lease.Holder` in code and `lease_owner` in SQL |
| Marker | The `<!-- cade key=... -->` tag CADE leaves in its own comments to find them again |
| Merge recommendation | The reviewer's advice in a verdict, `merge_as_is` or `needs_owner` |
| Mirror | The orchestrator's local bare copy of a target repository, fetched from GitHub. Workspaces are cloned from it |
| Never-alone category | One of eight fixed categories of change that always need the owner's decision, such as workflow files, dependencies or a spec task. `NeverAloneCategory.All` lists them in the order that decides which one wins. The project policy adds paths to six of them |
| Orchestrator | The CADE host process, as opposed to the agent. Code comments, state reasons and the outcome `orchestrator_error` use the word |
| Orchestrator git directory | The bare repository `<DataRoot>/gitdirs/<runId>.git` that the orchestrator creates for a run outside the workspace. The commit, the secret scan and the push use it, and nothing opens the agent's `.git` |
| Outbox action | One side effect on the repository host, written in a transaction that locks its task or issue row and performed by the outbox dispatcher |
| Outcome | How a run ended. Every run that got past preparation has exactly one |
| Owner | The human who owns the target repository, who decides, answers and writes `/fix`. Never the lease holder |
| Owner command | An answer, a `/retry` or a `/fix` comment of the owner, recorded once per comment in `owner_commands` |
| Policy gate | The deterministic rules that `PolicyGate.Evaluate` applies to the change set of an attempt before delivery. They give a category, label the pull request routine or needing a decision, and hold a change to workflow files |
| Preparation | The checks and reads a run needs before it exists. A failed preparation leaves nothing behind |
| Proposal | The merge recommendation of the reviewer, stored as a `decisions` row in the transaction that delivers the pull request. It is written before the owner's decision and compared with it later |
| Provenance | The versions of everything that took part in a run. Part of the run record |
| Pull request number | The number of a pull request in its repository, `PullRequestNumber` in code and `pull_request_number` in SQL |
| Purpose | The suffix of an idempotency key that tells two actions of one type apart |
| Reaper | The queue operation that takes back every task whose lease has expired |
| Repository host | The service that holds the target repository and its pull requests. GitHub today |
| Review run | A Claude Code session with no workspace that gets the task, the diff and the handoff in its prompt and returns a verdict. It ends with the outcome `Reviewed`, and its run id ends in `-review-<n>` |
| Routine category | A category of the project policy for a change that is safe to treat as routine, such as documentation only. It applies only when no never-alone rule fired and every condition of the category holds |
| Run | One end-to-end execution of a task, from the task file to a commit in the orchestrator git directory or to a recorded outcome. The push and the pull request that follow a commit are outbox actions of the task |
| Run id | The identifier of a run, written `<task-id>-<UTC yyyyMMddHHmmss>`. A verifier run adds `-verify-<n>`, a review run `-review-<n>` and a fix run `-fix-<n>` |
| Run record | The stored result of a run, with its outcome and the data needed to reproduce it |
| Run step | One ordered part of a run after preparation, such as running the agent or making the commit. A step lets the run continue or ends it with an outcome |
| Rung | One evaluation of the verification ladder, with a status, a summary and the names it fired. Each rung declares its `RungName` |
| Sandbox | A disposable container (or pod) in which one agent run works |
| Sandbox spec | What the runtime builds a container from, `SandboxSpec` and `SidecarSpec` |
| Secret key | The name under which a secret is stored and reported. Never the secret's value |
| Secret needle | A text the secret scan and the comment checks search for, a secret's value or the Anthropic key prefix, reported by its label |
| Session | One agent CLI session inside a run, as the agent reports it. A run has at most one session |
| Shadow mode | The state of the trust ladder at the level `Ask`. CADE records its proposal and acts on none of it, so the owner still merges every pull request himself |
| Sidecar definition | A helper container as `sidecars.json` declares it, before `RunEnvironment` turns it into a sidecar spec |
| Slot | One of the `Concurrency` loops of a worker, each of which claims and runs one attempt at a time |
| Specification | A project's scenario and driver files, guarded by the specification gate. Not the task spec |
| Stage 0 | The walking skeleton. One task file goes through a sandbox to a pull request, with no queue and no policy gate |
| State reason | The lowercase text stored in `status_reason` that says why a task is where it is, `StateReason` in code |
| Task file | A Markdown file that describes one task and is the input of stage 0. Its heading becomes the commit title |
| Task key | The number in the `id` column of a `tasks` row, `TaskKey` in code, as opposed to the task id, which is the slug. Leases, idempotency keys and logs carry it |
| Task kind | What a task is for, one of `spec`, `feature`, `fix` and `chore`. The task file names it in `## Kind` |
| Task spec | The parsed task text with id, kind, title, body, dependencies and parent, `TaskSpec` in code and `tasks.spec` in SQL |
| Task stage | One part of the task pipeline, one per leased state (`RunningStage`, `VerifyingStage`, `ReviewingStage`, `FixingStage`, `GatedStage`). Not a run step |
| Task state | One of the twelve states of `TaskState`. A stage handles each of the leased states `running`, `verifying`, `reviewing`, `fixing` and `gated` |
| Trust ladder | The autonomy levels per action and category. At the level `Ask` it is in shadow mode |
| Trusted text | Text CADE wrote itself. Agent and reviewer text is untrusted and is fenced before it reaches a pull request |
| Verdict | The structured answer of a review run. An approval (`approve` or `request_changes`), reasons, a merge recommendation and findings. It comes from `structured_output` of the result line, and one that breaks the schema counts as none |
| Verification ladder | The rungs that evaluate one attempt, `Checks`, `Integrity`, `Size limit`, `Specification gate` and `Architecture` in that order. "Ladder" alone could mean the trust ladder |
| Verifier run | One pass of a project's checks against one commit. It has its own checkout, run network and sidecars, and one container per check. It has an id and an output folder and no `runs` row |
| Workspace | The per-run clone of the target repository at the base commit, on the agent ref. The sandbox works in it |
