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

## Decisions

- [ADR 0013. One repository, harness in `harness/` versioned by tree hash](../decisions/0013-one-repository-with-harness-folder.md)
- [ADR 0016. Project instructions inlined into the prompt](../decisions/0016-project-instructions-inlined-in-prompt.md)
