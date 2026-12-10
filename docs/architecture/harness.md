# Harness

## Purpose

The `harness/` folder holds everything that shapes a sandbox run and is not orchestrator code. It is part of
the APSS repository.

## How it works

| Path | Content |
|---|---|
| `harness/image/Dockerfile` | The sandbox image. See [Sandbox image](sandbox-image.md). |
| `harness/managed/managed-settings.json` | Permission rules and hooks baked into the image. See [Managed settings](managed-settings.md). |
| `harness/managed/hooks/block-push.sh` | The hook that blocks `git push`. |
| `harness/projects/<project>/CLAUDE.md` | The rules for one target project. At this commit there is `claushh`. |
| `harness/prompts/task.md` | The prompt template shared by all projects. |

The image is built with `harness/` as its build context, which is why the Dockerfile copies `managed/...`
without a `harness/` prefix.

### Project instructions for Claushh

`harness/projects/claushh/CLAUDE.md` tells the agent where the API, tests and frontend are, how to build them,
not to run `dotnet test` because the API tests need Docker and the sandbox has none, to leave every change
uncommitted and to change only what the task asks for.

### How `run-once` uses the harness

`RunOnce` reads two files from the folder named by `HarnessPath` before it creates a run directory.
`harness/projects/<project>/CLAUDE.md` is chosen by the repository name in lower case, so `Zambrzyckii/Claushh` uses
`harness/projects/claushh/CLAUDE.md`. `harness/prompts/task.md` is the template. Both must exist, and a missing file
throws `InvalidOperationException` before any container starts. The project file is inlined into the prompt as
`{{project_instructions}}`, see [Agent run](agent-run.md).

`HarnessPath` is also the host folder that `AgentRunner` mounts at `/harness` in the sandbox, read-only
(`DockerSandboxRuntime` adds the bind `<HarnessPath>:/harness:ro`). The agent can read the harness and cannot change
it. `HarnessSnapshot.Take` records the commit and tree hash of the folder in the run record, see
[Run records](run-records.md).

## Decisions

- [ADR 0013. One repository, harness in `harness/` versioned by tree hash](../decisions/0013-one-repository-with-harness-folder.md)
- [ADR 0016. Project instructions inlined into the prompt](../decisions/0016-project-instructions-inlined-in-prompt.md)
