# Glossary

| Term | Meaning |
|---|---|
| Harness | Everything around the model that shapes its work. Prompts, skills, hooks, tools, verifiers, sandbox |
| Sandbox | A disposable container (or pod) in which one agent run works |
| Handoff | A file in which a run records its state for the next run or the reviewer |
| Policy gate | Deterministic rules applied to a run's diff before delivery |
| Golden set | Past tasks with known success criteria, replayed to test harness changes |
| CADE | Controlled Agent Development Engine. The self-hosted harness in this repository that runs Claude Code in Docker sandboxes and turns tasks into pull requests |
| Run | One end-to-end execution of a task, from the task file to the delivered pull request or to a recorded outcome |
| Run id | The identifier of a run, written `<task-id>-<UTC yyyyMMddHHmmss>` |
| Run record | The stored result of a run, with its outcome and the data needed to reproduce it |
| Mirror | The orchestrator's local bare copy of a target repository, fetched from GitHub. Workspaces are cloned from it |
| Workspace | The per-run clone of the target repository at the base commit, on the agent ref. The sandbox works in it |
| Agent ref | The branch `agent/<task-id>`. It is the only kind of ref the orchestrator pushes |
| Task file | A Markdown file that describes one task and is the input of stage 0. Its heading becomes the commit title |
| Controller | The main Claude session that executes a plan and hands tasks to implementer and reviewer subagents |
| Stage 0 | The walking skeleton. One task file goes through a sandbox to a pull request, with no queue and no policy gate |
