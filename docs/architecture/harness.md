# Harness

The `harness/` folder holds everything that shapes a sandbox run and is not orchestrator code. It is part of
the APSS repository, and its version in a run record is the tree hash of the folder.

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

### Prompt template

`harness/prompts/task.md` has four placeholders that the orchestrator replaces before a run.

| Placeholder | Replaced with |
|---|---|
| `{{repo}}` | The repository the task runs against. |
| `{{branch}}` | The branch checked out in `/workspace`. |
| `{{project_instructions}}` | The text of `harness/projects/<project>/CLAUDE.md`. |
| `{{task}}` | The text of the task file. |

The project instructions are inlined into the prompt and are not placed in the workspace, so the repository
under change cannot edit them. The cost is that the prompt grows with the instructions. The rendering is done
by the orchestrator, which does not exist yet at this commit.

```mermaid
flowchart LR
    T["harness/prompts/task.md"] --> R["orchestrator renders prompt"]
    P["harness/projects/claushh/CLAUDE.md"] --> R
    K["task file"] --> R
    R --> C["claude -p in the sandbox"]
```

### Mount

The folder is meant to be mounted read-only at `/harness` inside a sandbox, next to the writable
`/workspace`. The mount is part of the sandbox runtime, which does not exist yet at this commit.

### Project instructions for Claushh

`harness/projects/claushh/CLAUDE.md` tells the agent where the API, tests and frontend are, how to build them,
not to run `dotnet test` because the API tests need Docker and the sandbox has none, to leave every change
uncommitted and to change only what the task asks for.

## Decisions

- [ADR 0013. One repository, harness in `harness/` versioned by tree hash](../decisions/0013-one-repository-with-harness-folder.md)
- [ADR 0016. Project instructions inlined into the prompt](../decisions/0016-project-instructions-inlined-in-prompt.md)
