# Harness

## Purpose

The `harness/` folder holds everything that shapes a sandbox run and is not orchestrator code. It is part of
the CADE repository.

## How it works

| Path | Content |
|---|---|
| `harness/image/Dockerfile` | The sandbox image. See [Sandbox image](sandbox-image.md). |
| `harness/managed/managed-settings.json` | Permission rules and hooks baked into the image. See [Managed settings](managed-settings.md). |
| `harness/managed/hooks/block-push.sh` | The hook that blocks `git push`. |
| `harness/managed/hooks/read-command.js` | The Node program that reads the command out of the hook input for `block-push.sh`. |
| `harness/projects/<project>/CLAUDE.md` | The rules for one target project. At this commit there is `claushh`. |
| `harness/projects/<project>/verifiers.json` | The checks, the test file patterns, the size limit and the integrity markers of the project. See [Verification ladder](verification-ladder.md#project-files). |
| `harness/projects/<project>/sidecars.json` | The services that the checks of the project need, optional. See [Verification ladder](verification-ladder.md#project-files). |
| `harness/prompts/task.md` | The prompt template shared by all projects. |

The image is built with `harness/` as its build context, which is why the Dockerfile copies `managed/...`
without a `harness/` prefix.

### Project instructions for Claushh

`harness/projects/claushh/CLAUDE.md` tells the agent where the API, tests and frontend are, how to build them,
not to run `dotnet test` because the API tests need Docker and the sandbox has none, to leave every change
uncommitted and to change only what the task asks for.

### The harness port

`Cade.Application` defines the port `IHarness` in `src/Cade.Application/Ports/IHarness.cs`. `RunPreparation` reaches the
harness only through it.

| Member | Returns |
|---|---|
| `Location` | The `HarnessLocation`, the host folder of the harness |
| `ReadVersion()` | The `HarnessVersion` stamp, see below |
| `ReadPromptTemplate()` | The `PromptTemplate` read from `prompts/task.md` |
| `ReadProjectInstructions(repository)` | The `ProjectInstructions` read from `projects/<project>/CLAUDE.md` |
| `ReadVerification(repository)` | The `ProjectVerification` read from `projects/<project>/verifiers.json` |
| `ReadSidecars(repository)` | The `SidecarDefinition` list read from `projects/<project>/sidecars.json`, empty when the file does not exist |

`GitHarness` in `src/Cade.Adapters.Local/Harness/` implements it on top of a `HarnessLayout`. `HarnessLayout` is built
from the harness folder, which `AddGitHarness` resolves from `Cade:Harness:Path` with `HarnessOptions.ResolvePath` against the
current directory. It is the one place that knows the layout of the folder.

| Member | Path |
|---|---|
| `Root` | The harness folder |
| `PromptTemplateFile` | `<root>/prompts/task.md` |
| `ProjectInstructionsFile(repository)` | `<root>/projects/<name>/CLAUDE.md`, where `<name>` is `RepositoryId.Name` in lower case |
| `VerificationFile(repository)` | `<root>/projects/<name>/verifiers.json` |
| `SidecarsFile(repository)` | `<root>/projects/<name>/sidecars.json` |

The project folder is chosen by the repository name in lower case, so `Zambrzyckii/Claushh` uses
`harness/projects/claushh/CLAUDE.md`. The project file is inlined into the prompt as `{{project_instructions}}`, see
[Agent run](agent-run.md).

### How the pipeline uses the harness

`ImplementStep` of the task pipeline starts `RunService`, and `RunPreparation` reads the project instructions, the
verification file, the sidecar file, the template and the version through `IHarness` before the run id exists, and the
`PreparedRun` carries the verification and the sidecars. The project instructions, the verification file and the template must
exist, and the sidecar file is optional. A missing file throws `InvalidInputException` with the message
`Harness file '<path>' does not exist.` before any container starts. A verification or sidecar file that breaks a rule
throws `InvalidInputException` with `Harness file '<path>' is invalid, <rule>.`, see
[Verification ladder](verification-ladder.md#project-files). The pipeline
requeues the task after 60 seconds with `orchestrator error before the agent: <message>`, see
[Task pipeline](task-pipeline.md#steps). Fixing the file lets the next attempt run. `cade enqueue` reads the same files in the same order before it inserts a task, so a missing or
invalid file is usually found there, and the command exits with 3.

`HarnessPath` is also the host folder that is mounted at `/harness` in the sandbox, read-only.
`RunPreparation` takes `IHarness.Location` into the `PreparedRun`, `RunAgentStep` passes it as the `HarnessLocation` of
the `AgentRunRequest`, `AgentRunner` copies it into the `SandboxSpec`, and `DockerContainerFactory` in
`Cade.Adapters.Docker` adds the bind `<HarnessPath>:/harness:ro`. The target `/harness` is the constant
`SandboxLayout.HarnessPath`, and the workspace target `/workspace` is `SandboxLayout.WorkspacePath`. The agent can read
the harness and cannot change it.

### Version stamp

`GitHarness.ReadVersion()` returns a `HarnessVersion` with two `TreeVersion` values, one for the whole CADE repository
and one for the harness folder. A `TreeVersion` has a `Sha` and a `WorkingTreeState`, `Clean` or `Dirty`. The run
record stores the four values, see [Run records](run-records.md).

The stamp is read once, before the run starts, and the sandbox mounts the live folder. A file changed on disk after
the stamp is read is in the run and not in the stamp. The `Dirty` state shows only the changes that existed when the
stamp was read.

| Error | Message |
|---|---|
| The folder is not inside a git repository | `'<path>' is not inside a git repository.` |
| The repository has no commit | `The repository has no commits.` |
| The folder is not committed at `HEAD` | `'<relative path>' is not committed at HEAD.` |

All three are `InvalidInputException`, because each one describes a harness that cannot be stamped.

### The commit author

`ICommitAuthorSource` is the port for the identity of the commit. `GitConfigCommitAuthor` implements it with the same
`HarnessLayout`. See [Git delivery](git-delivery.md#commit).
