# Glossary

| Term | Meaning |
|---|---|
| Advisory lock | A Postgres lock that a connection takes by a number and holds until it releases it or closes. `MirrorLockedWorkspaceStore` holds one per repository around the mirror fetch |
| Agent CLI | The command-line agent that works inside the sandbox. Claude Code today |
| Agent ref | The branch `agent/<task-id>`. It is the only kind of ref the orchestrator pushes |
| Archived workspace | The folder of a run that did not deliver, written to a tar file under `kept/` and then deleted. Replaces "retained workspace" and "kept workspace" |
| Attempt | One claim of a task by a worker. The number only grows, and idempotency keys contain it |
| CADE | Controlled Agent Development Engine. The self-hosted harness in this repository that runs Claude Code in Docker sandboxes and turns tasks into pull requests |
| Check | One command of a project's `verifiers.json` or `architecture` list, with a name and a timeout. `cade-check <name>` runs it |
| Continuation | An attempt that continues the open pull request of a task after the owner's `/fix`. It starts at the tip of the agent branch with the owner's commits, runs a fix run with sequence 1 whose id ends in `-fix-1`, compares against the merge base, pushes fast-forward only and writes no second decision |
| Controller | The main Claude session that executes a plan and hands tasks to implementer and reviewer subagents |
| Definition of Ready | The rules a task spec must meet, the same for a task file and an issue task. `TaskSpec.Problems` lists every broken rule and `TaskSpec.Parse` throws the first |
| Dependency | A task that must be merged before another task may be claimed. The task file lists it in `## Depends on` |
| Fencing token | The attempt number of a task. Every write by a worker must match it, so a worker whose lease was taken over cannot write |
| Finding | One observation in a verdict, a text of at most 2000 characters and an optional file path. A verdict holds at most 50 |
| Fix round | One fix run that follows a failed rung of the ladder. It continues from the head commit of the attempt and adds one commit on top. Its run id ends in `-fix-<n>`, and on a continuation the first round is `-fix-2`, because `-fix-1` is the continuation itself |
| Golden set | Past tasks with known success criteria, replayed to test harness changes |
| Handoff | A file in which a run records its state for the next run or the reviewer |
| Harness | Everything around the model that shapes its work. Prompts, skills, hooks, tools, verifiers, sandbox |
| Idempotency key | The text `task/<task id>/attempt/<n>/<action type>`, plus `/<purpose>` when given, that makes an outbox action unique, so it is never written twice |
| Issue task | A task whose id is `<project>-issue-<number>`, read by `IssueTaskIds`. Its spec may refer to other issues of the same project as `#<number>` |
| Lease | The time until which one worker holds a task. `RenewAsync` extends it, and `ReapAsync` takes back a task whose lease ran out |
| Merge recommendation | The reviewer's advice in a verdict, `merge_as_is` or `needs_owner` |
| Mirror | The orchestrator's local bare copy of a target repository, fetched from GitHub. Workspaces are cloned from it |
| Never-alone category | One of eight fixed categories of change that always need the owner's decision, such as workflow files, dependencies or a spec task. `NeverAloneCategory.All` lists them in the order that decides which one wins. The project policy adds paths to six of them |
| Orchestrator git directory | The bare repository `<DataRoot>/gitdirs/<runId>.git` that the orchestrator creates for a run outside the workspace. The commit, the secret scan and the push use it, and nothing opens the agent's `.git` |
| Outcome | How a run ended. Every run that got past preparation has exactly one |
| Policy gate | The deterministic rules that `PolicyGate.Evaluate` applies to the change set of an attempt before delivery. They give a category, label the pull request routine or needing a decision, and hold a change to workflow files |
| Preparation | The checks and reads a run needs before it exists. A failed preparation leaves nothing behind |
| Proposal | The merge recommendation of the reviewer, stored as a `decisions` row in the transaction that delivers the pull request. It is written before the owner's decision and compared with it later |
| Provenance | The versions of everything that took part in a run. Part of the run record |
| Reaper | The queue operation that takes back every task whose lease has expired |
| Repository host | The service that holds the target repository and its pull requests. GitHub today |
| Routine category | A category of the project policy for a change that is safe to treat as routine, such as documentation only. It applies only when no never-alone rule fired and every condition of the category holds |
| Run | One end-to-end execution of a task, from the task file to a commit in the orchestrator git directory or to a recorded outcome. The push and the pull request that follow a commit are outbox actions of the task |
| Review run | A Claude Code session with no workspace that gets the task, the diff and the handoff in its prompt and returns a verdict. It ends with the outcome `Reviewed`, and its run id ends in `-review-<n>` |
| Run id | The identifier of a run, written `<task-id>-<UTC yyyyMMddHHmmss>`. A verifier run adds `-verify-<n>`, a review run `-review-<n>` and a fix run `-fix-<n>` |
| Run record | The stored result of a run, with its outcome and the data needed to reproduce it |
| Run step | One ordered part of a run after preparation, such as running the agent or making the commit. A step lets the run continue or ends it with an outcome |
| Sandbox | A disposable container (or pod) in which one agent run works |
| Secret key | The name under which a secret is stored and reported. Never the secret's value |
| Session | One agent CLI session inside a run, as the agent reports it. A run has at most one session in stage 0 |
| Shadow mode | The state of the trust ladder at the level `Ask`. CADE records its proposal and acts on none of it, so the owner still merges every pull request himself |
| Stage 0 | The walking skeleton. One task file goes through a sandbox to a pull request, with no queue and no policy gate |
| Task file | A Markdown file that describes one task and is the input of stage 0. Its heading becomes the commit title |
| Task kind | What a task is for, one of `spec`, `feature`, `fix` and `chore`. The task file names it in `## Kind` |
| Verdict | The structured answer of a review run. A decision (`approve` or `request_changes`), reasons, a merge recommendation and findings. It comes from `structured_output` of the result line, and one that breaks the schema counts as none |
| Verifier run | One pass of a project's checks against one commit. It has its own checkout, run network and sidecars, and one container per check. It has an id and an output folder and no `runs` row |
| Workspace | The per-run clone of the target repository at the base commit, on the agent ref. The sandbox works in it |
