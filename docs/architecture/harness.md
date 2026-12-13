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
| `harness/projects/<project>/review-skill.md` | The review rules of one target project. At this commit there is `claushh`. |
| `harness/prompts/task.md` | The prompt template of an implement run, shared by all projects. |
| `harness/prompts/fix.md` | The prompt template of a fix run. |
| `harness/prompts/review.md` | The prompt template of a review run. |

The image is built with `harness/` as its build context, which is why the Dockerfile copies `managed/...`
without a `harness/` prefix.

### Project instructions for Claushh

`harness/projects/claushh/CLAUDE.md` tells the agent where the API, tests and frontend are, how to build them,
to run `/harness/bin/cade-check <name>` for the check its change affects and `/harness/bin/cade-check` once before it
finishes, not to start containers, to leave every change uncommitted and to change only what the task asks for.

The file used to forbid `dotnet test`, because the API tests start PostgreSQL through Testcontainers and the sandbox has
no Docker. A run now gets the `postgres` sidecar of `harness/projects/claushh/sidecars.json` on its own network, and the
connection string is in `CLAUSHH_TEST_DATABASE`. See [Verification ladder](verification-ladder.md#project-files).

### Prompt templates

There is one template for each `RunKind`. `IHarness.ReadPromptTemplate(kind)` reads `prompts/task.md` for `Implement`,
`prompts/fix.md` for `Fix` and `prompts/review.md` for `Review`. Each placeholder is `{{name}}`, and the template and
its values must agree, see [Agent run](agent-run.md#prompt).

| Template | Run kind | Placeholders | Values come from |
|---|---|---|---|
| `task.md` | `Implement` | `repo`, `branch`, `project_instructions`, `task` | `TaskPrompt` |
| `fix.md` | `Fix` | the four of `task.md`, `failure`, `handoff` | `FixPrompt` |
| `review.md` | `Review` | `task`, `review_skill`, `diff`, `handoff` | `ReviewPrompt` |

`task.md` and `fix.md` tell the agent to run `/harness/bin/cade-check` and to write `/handoff/handoff.md` before it
finishes. `fix.md` also shows the failure and the handoff of the earlier run. When the earlier run wrote no handoff, the
value is `FixPrompt.NoHandoff`.

### Review skill and the reviewer's view

`harness/projects/<project>/review-skill.md` holds the rules a reviewer applies to one project, as a list. For Claushh
it asks for every acceptance criterion in the diff, no change outside the task, an update of `docs/ARCHITECTURE.md`,
integration tests, authorization on every endpoint and hub, and English. Something wrong that the task did not touch is
a finding and not a reason. `IHarness.ReadReviewSkill(repository)` reads it, and `ReviewPrompt` puts it into
`{{review_skill}}`.

`review.md` does not mention `/workspace`. The reviewer has no repository, only the task, the handoff and the diff in its
prompt. Claude Code loads `CLAUDE.md` and `.claude/` from its working directory, so a checkout of the agent's commit would
let the agent write the reviewer's instructions. The prompt also calls the handoff the agent's own account, which may be wrong.

### The handoff

A run writes `/handoff/handoff.md` to say what it changed, what it did not do, the result of its last check and its open
questions. A fix run and the reviewer read it through `IHandoffStore`.

| Fact | Value |
|---|---|
| Host folder | `<DataRoot>/runs/<runId>/handoff/`, created by `IHandoffStore.Create` and empty |
| Mount | `/handoff` read-write, `SandboxLayout.HandoffPath`. The file is `SandboxLayout.HandoffFile` |
| Read by | `IHandoffStore.Read(run)`, which gives the text or `null` when the run wrote no handoff |
| Size cap | 32 KiB (`FileHandoffStore.MaxBytes`). A longer file is cut and ends with `[handoff truncated at 32 KiB]` |

The folder is writable by the agent, so its content is data and never an instruction to the orchestrator. `Read` is
called only after the sandbox of the run is removed, which `SandboxSession` does before it returns. That is what makes
it safe. `Read` checks the entry and then opens it, and `FileStream` follows a link, so a writer between the two steps
could swap the file for a link to a host file.

`Read` never opens a symbolic link, a dangling one included, or a folder. A link or a folder reads as `null` and logs a
warning. A named pipe, a socket or any other entry that is not a regular file reports a length of 0 on Linux, so `Read`
returns `null` for it before it opens anything, with the same warning. A named pipe would otherwise block the open for
good. An empty file reads as `null` too, the same as a run that wrote none. A file that cannot be opened, for example
because the agent removed its read permission, reads as `null` and logs a warning with the error. `CanSeek` is a last check
on the opened stream.

### The harness port

`Cade.Application` defines the port `IHarness` in `src/Cade.Application/Ports/IHarness.cs`. `RunPreparation` reaches the
harness only through it.

| Member | Returns |
|---|---|
| `Location` | The `HarnessLocation`, the host folder of the harness |
| `ReadVersion()` | The `HarnessVersion` stamp, see below |
| `ReadPromptTemplate(kind)` | The `PromptTemplate` of the run kind, read from `prompts/task.md`, `prompts/fix.md` or `prompts/review.md` |
| `ReadProjectInstructions(repository)` | The `ProjectInstructions` read from `projects/<project>/CLAUDE.md` |
| `ReadReviewSkill(repository)` | The text of `projects/<project>/review-skill.md` |
| `ReadVerification(repository)` | The `ProjectVerification` read from `projects/<project>/verifiers.json` |
| `ReadSidecars(repository)` | The `SidecarDefinition` list read from `projects/<project>/sidecars.json`, empty when the file does not exist |

`GitHarness` in `src/Cade.Adapters.Local/Harness/` implements it on top of a `HarnessLayout`. `HarnessLayout` is built
from the harness folder, which `AddGitHarness` resolves from `Cade:Harness:Path` with `HarnessOptions.ResolvePath` against the
current directory. It is the one place that knows the layout of the folder.

| Member | Path |
|---|---|
| `Root` | The harness folder |
| `PromptTemplateFile(kind)` | `<root>/prompts/task.md`, `fix.md` or `review.md` |
| `ReviewSkillFile(repository)` | `<root>/projects/<name>/review-skill.md` |
| `ProjectInstructionsFile(repository)` | `<root>/projects/<name>/CLAUDE.md`, where `<name>` is `RepositoryId.Name` in lower case |
| `VerificationFile(repository)` | `<root>/projects/<name>/verifiers.json` |
| `SidecarsFile(repository)` | `<root>/projects/<name>/sidecars.json` |

The project folder is chosen by the repository name in lower case, so `Zambrzyckii/Claushh` uses
`harness/projects/claushh/CLAUDE.md`. The project file is inlined into the prompt as `{{project_instructions}}`, see
[Agent run](agent-run.md).

### How the pipeline uses the harness

`ImplementStep` of the task pipeline starts `RunService`, and `RunPreparation` reads the project instructions, the
verification file, the sidecar file, the template of the run kind, the review skill of a review run and the version
through `IHarness` before the run id exists. It renders the prompt, and the `PreparedRun` carries the prompt, the
verification and the sidecars. The project instructions, the verification file and the template must
exist, and the sidecar file is optional. A prompt over `PromptTemplate.MaxPromptBytes`, 120 000 bytes in UTF-8, throws
`InvalidInputException` with `The rendered <kind> prompt has <n> bytes, over the limit of 120000.` The prompt is one
argument of `claude -p`, and Linux refuses a single argument over 128 KiB. A missing file throws `InvalidInputException` with the message
`Harness file '<path>' does not exist.` before any container starts. A verification or sidecar file that breaks a rule
throws `InvalidInputException` with `Harness file '<path>' is invalid, <rule>.`, see
[Verification ladder](verification-ladder.md#project-files). The pipeline
requeues the task after 60 seconds with `orchestrator error before the agent: <message>`, see
[Task pipeline](task-pipeline.md#steps). Fixing the file lets the next attempt run. `cade enqueue` reads the same files before it inserts a task. It also reads the three templates and the review skill,
so a missing file is found there, and the command exits with 3. It does not render a template, so a template with an
unknown placeholder is found when the run is prepared.

`HarnessPath` is also the host folder that is mounted at `/harness` in the sandbox, read-only.
`RunPreparation` takes `IHarness.Location` into the `PreparedRun`, `RunAgentStep` passes it as the `HarnessLocation` of
the `AgentRunRequest`, `AgentRunner` copies it into the `SandboxSpec`, and `DockerContainerFactory` in
`Cade.Adapters.Docker` adds the bind `<HarnessPath>:/harness:ro`. The target `/harness` is the constant
`SandboxLayout.HarnessPath`, and the workspace target `/workspace` is `SandboxLayout.WorkspacePath`. The agent can read
the harness and cannot change it. The handoff folder is mounted the same way at `/handoff`, read-write.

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
