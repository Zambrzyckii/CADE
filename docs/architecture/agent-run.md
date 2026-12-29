# Agent run

## Purpose

This page describes how the worker runs one Claude Code session in the sandbox and turns its output into events. The
agent runs as `claude -p --output-format stream-json`. `PromptTemplate` is in `src/Cade.Application/Prompts/` and builds the
prompt. The run itself is split into three parts in `src/Cade.Application/`. `SandboxSession` runs one container
([Sandbox runtime](sandbox-runtime.md)), `AgentEventAccumulator` folds the events of the output into one summary and
`AgentRunner` composes them with the agent CLI and the run output.

The command line and the parser belong to one agent CLI, so they sit behind the port `IAgentCli`
(`src/Cade.Application/Ports/Runs/IAgentCli.cs`). The Claude Code adapter in `src/Cade.Adapters.ClaudeCode/` implements
it with `ClaudeCodeCli`, and `StreamJsonParser` in its folder `StreamJson/` gives each line a meaning. The events are
records in `src/Cade.Domain/Agents/`.

## How it works

### Event stream

Claude Code prints one JSON object per line. `IAgentCli.ParseLine(string line, AnswerKind? answer)` reads one such line
and returns a list of `AgentEvent` values. `answer` is the structured answer the run asked for, or `null`, see
[Structured answers](#structured-answers). `ClaudeCodeCli.ParseLine` passes the line and the answer kind to
`StreamJsonParser.Parse`, which is `internal` to the adapter. The list is empty for every line the parser does not
model. The parser keeps no state between lines, so the caller feeds it one line at a time.

| Event | Built from | Fields |
|---|---|---|
| `SessionStarted` | `type` `system` with `subtype` `init` | `session_id`, `model`, `claude_code_version` (optional, kept as `CliVersion`) |
| `AgentSaid` | each `text` item with a text that is not empty, in `message.content` of a `type` `assistant` line | `text` |
| `ToolCalled` | each `tool_use` item in `message.content` of a `type` `assistant` line | `name` (kept as `ToolName`), `id` (optional, kept as `CallId`) and one optional `Detail` out of `input` |
| `ToolReturned` | each `tool_result` item in `message.content` of a `type` `user` line | `tool_use_id` (kept as `CallId`) and `is_error` (kept as `IsError`) |
| `SessionFinished` | `type` `result` | `session_id`, `subtype`, `is_error`, `num_turns`, and optional `total_cost_usd`, `duration_ms`, `stop_reason` |
| `AnswerReturned` | `structured_output` of the `type` `result` line, when the run asked for an answer and the output is a valid answer of that kind | the `IStructuredAnswer`, a `ReviewVerdict` for `AnswerKind.Verdict`, a `SplitAnswer` for `AnswerKind.Split` and an `UncheckedTriage` for `AnswerKind.Triage`, see [Structured answers](#structured-answers) |

One line can carry several content items, so it yields one event for each item the parser reads, in the order of the
items. An item of another type, such as `thinking`, is skipped, and so is a `user` line whose `content` is a string.

The `Detail` of a `ToolCalled` is the first of these members of `input` that holds a string, in this order. They are
`command`, `file_path`, `notebook_path`, `path`, `pattern`, `url`, `query` and `description`. A call with none of them,
or with an `input` that is no object, has a `null` detail. The parser neither cuts nor redacts an `AgentSaid` text or a
detail, so both can hold a secret. `ToolReturned.IsError` is `false` when `is_error` is missing or is no boolean.

`subtype` of a result is kept as the string Claude Code sends. The documented values are `success`,
`error_max_turns`, `error_during_execution` and `error_max_budget_usd`. The parser does not map them, so a new value
from a later Claude Code version still arrives as a `SessionFinished`.

A line yields an event only when its required fields are present with the right JSON type.

| Event | Required fields |
|---|---|
| `SessionStarted` | `session_id` and `model`, both strings |
| `AgentSaid` | `text`, a string that is not empty |
| `ToolCalled` | `name`, a string |
| `ToolReturned` | `tool_use_id`, a string |
| `SessionFinished` | `session_id` and `subtype` strings, `is_error` boolean, `num_turns` integer |

An optional field that is missing, has another type or holds a number outside its range becomes `null`.
`total_cost_usd` is read as `decimal` from the JSON text, so the value does not depend on the machine's culture.

#### What is ignored

The record of a run needs three facts, which are that the session started, which tools were called and how the run
ended and what it cost. The parser also returns what the agent wrote, one detail of each tool call and the end of each
tool. Everything else is ignored, which keeps the parser small and means a new event type or a new field in a later
Claude Code version does not break it.

- Lines of any other `type`, such as `stream_event`, and `system` lines of any other `subtype`.
- Thinking blocks, and every member of a tool input but the eight above.
- The content of a tool result. Only the call it belongs to and whether it failed are read.
- Lines that are not JSON, are cut off, or whose root is not an object. Claude Code can write such noise, and
  `Parse` never throws on it.
- A string value that the parser cannot read, such as the escape `\ud800`, a lone surrogate. The parser reads it as
  missing, so the line still yields every event whose own values it can read.
- A property name that holds such an escape inside a value the parser skips, such as the content of a tool result or an
  object nested in a tool input. On the event, on `message`, on a content item or directly in a tool input the same name
  makes the whole line yield no event. `Parse` throws in neither case.

#### The result is found by type

`SessionFinished` comes from the line whose `type` is `result`, wherever that line is in the stream. The parser never
looks at the position of a line, so a caller finds the result by searching the parsed events for `SessionFinished` and
not by taking the last one. `AgentEventAccumulator` keeps the last `SessionFinished` it sees and does not assume that it is the last line.

`Parse` reads every line through `System.Text.Json` into a DTO of `type` and `subtype`, reads a line of a kind it
models a second time into the DTO of that event kind, and catches `JsonException` only. Each DTO maps only the fields
the parser reads, and the options skip every other field, because Claude Code adds fields between versions. A field of
another JSON kind than its DTO member expects, a number outside the member's range and a string that holds a lone
surrogate read as absent. A required field read as absent drops its event, an optional one stays `null`, and no such
line throws. The serializer decodes every property name of an object it reads into a DTO, so a name with an escaped
lone surrogate on the event, on `message`, on a content item or in a tool input throws `JsonException` and the line
gives no event. Names inside a value the parser skips are not decoded.

### Structured answers

A run kind whose agent must return one structured answer names it in its shape, as `RunKindShape.Answer`, a value of
`AnswerKind` in `src/Cade.Application/Agents/AnswerKind.cs`. `AnswerKind` has three values. `ReviewKind` asks for
`Verdict`, `PlanKind` for `Split` and `TriageKind` for `Triage`. `RunKindDefinition.ProfileFrom` copies the answer kind
into `AgentProfile.Answer`, `AgentProfile.ToInvocation` copies it into `AgentInvocation.Answer`, and `AgentRunner` passes it to `IAgentCli.ParseLine`
with every stdout line. Every answer implements the marker interface `IStructuredAnswer` in
`src/Cade.Domain/Agents/IStructuredAnswer.cs`, which `ReviewVerdict`, `SplitAnswer` and `UncheckedTriage` do.

`StructuredAnswers` in `src/Cade.Adapters.ClaudeCode/Answers/` is the one place that maps an `AnswerKind` to its schema
and to its reader, with one switch for each direction. The schema, the reader and the DTOs of a kind sit in a
sub-folder of their own, which is `Verdict/`, `Split/` or `Triage/`. `ClaudeCodeCli.BuildCommand` adds `--json-schema` and
`StructuredAnswers.SchemaFor(answer)` right after `--max-budget-usd` when `AgentInvocation.Answer` is set. Without an
answer the command line is the one in [Runner](#runner). `StreamJsonParser.ParseResult` returns `AnswerReturned` after
`SessionFinished` when the run asked for an answer, the result line has `structured_output` and
`StructuredAnswers.Read(answer, output)` accepts it. A run that asked for no answer gets no `AnswerReturned`, whatever
the result line holds. An `AnswerKind` without its line in a switch of `StructuredAnswers` throws
`ArgumentOutOfRangeException`.

| `AnswerKind` | Schema | Reader | Answer |
|---|---|---|---|
| `Verdict` | `ReviewVerdictSchema.Json` | `VerdictReader.Read` | `ReviewVerdict` |
| `Split` | `SplitSchema.Json` | `SplitReader.Read` | `SplitAnswer`, see [Plan runs](#plan-runs) |
| `Triage` | `TriageSchema.Json` | `TriageReader.Read` | `UncheckedTriage`, see [Triage runs](#triage-runs) |

`AgentEventAccumulator` keeps the last `AnswerReturned`. `AgentTelemetry.Answer` is `null` when none came, and
`AgentTelemetry.Verdict` is the answer as a `ReviewVerdict`, or `null` when there is no answer or it is of another kind.

#### Verdict

A review run asks for a verdict. Its schema is closed. Both objects have `additionalProperties` `false`, and
`decision`, `reasons`, `recommendation` and `findings` are required. `ReviewVerdictSchema` is the one statement of this
shape, and the DTOs of `VerdictReader` mirror it.

| Field | Values |
|---|---|
| `decision` | `approve` or `request_changes`, mapped to `ReviewApproval` |
| `reasons` | a list of strings |
| `recommendation` | `merge_as_is` or `needs_owner`, mapped to `MergeRecommendation` |
| `findings` | a list of objects with a `text` and an optional `path`, each a `ReviewFinding` |

The recording `tests/Cade.Tests/Adapters/ClaudeCode/Recordings/review-verdict.jsonl` shows where Claude Code 2.1.340 puts
the verdict in `stream-json`. The model calls a tool named `StructuredOutput`, and the object it sends comes back as
`structured_output` on the one line whose `type` is `result`. The parser looks the result up by its type, as for
`SessionFinished`, and reads the verdict from that line only. A `StructuredOutput` tool call on an assistant line stays
a `ToolCalled` and carries no verdict.

For `Verdict` the parser returns `AnswerReturned` with the verdict when `structured_output` is an object that
`VerdictReader.Read` accepts. `VerdictReader` returns `null` for no usable output, and the parser returns only
`SessionFinished`, in these cases.

- A property is missing, extra or given twice, on the verdict or on a finding. The options of `VerdictReader` refuse
  unmapped members and duplicate properties, so no key rides along unread.
- A value has the wrong JSON type, `null` included, or `decision` or `recommendation` holds a string that
  `ReviewApprovalNames` or `MergeRecommendationNames` does not know.
- `ReviewVerdict.TryCreate` refuses the values and returns the problem instead of throwing, which happens for a
  `request_changes` without a reason, a reason or a finding text that is empty or longer than
  `ReviewVerdict.MaxTextLength` (2000), an empty path, or more than `ReviewVerdict.MaxItems` (50) reasons or findings.

A verdict that breaks the schema counts as none. The text of a reason or a finding is written by the agent and stays
data.

### Prompt

The prompt comes from the template of the request, `harness/prompts/task.md` for an implement run. See
[Harness](harness.md#prompt-templates) for the other six. `IHarness.ReadPromptTemplate(kind)` takes the `PromptKind`
that the `RunKindDefinition` of the request gives and returns the template as a
`PromptTemplate`, and `PromptTemplate.Render(IPromptValues)` replaces each placeholder of the form `{{name}}`, where
`name` matches `[a-z_]+`, with the value of the same name. `TaskPrompt`, `FixPrompt`, `ContinuePrompt`, `ReviewPrompt`,
`PlanPrompt`, `SweepPrompt` and `TriagePrompt` implement `IPromptValues`. A `TaskPrompt` holds the `RepositoryId`, the
`AgentBranch`, the `ProjectInstructions`, the `VerificationRules` and the `TaskSpec`, and its `Values` property maps the five placeholder
names to text. The names are the constants `TaskPrompt.RepositoryPlaceholder`, `BranchPlaceholder`,
`InstructionsPlaceholder` and `TaskPlaceholder`, and `SizeLimitText.Placeholder`.

| Placeholder | Value |
|---|---|
| `{{repo}}` | `RepositoryId.ToString()`, which is `<owner>/<name>` as given in `--repo` |
| `{{branch}}` | `AgentBranch.Value`, which `Run` builds with `AgentBranch.For(task.Id)` as `agent/<task id>` |
| `{{project_instructions}}` | `ProjectInstructions.Text`, the whole text of `harness/projects/<project>/CLAUDE.md`, where `<project>` is the project that `harness/projects.json` gives for the repository |
| `{{size_limit}}` | `SizeLimitText.For(VerificationRules)`, the size limit of the project with the paths that count as test files and the paths that do not count, see [Harness](harness.md#the-size-limit-in-the-prompts) |
| `{{task}}` | `TaskSpec.Body`, which is the whole task file including its title line |

`PromptTemplate` does not read files. `RunPreparation` reads the template, the project instructions and the verification
rules through `IHarness` and passes the last two to `RunKindDefinition.PromptValuesFor`, so the limit in the prompt and the
`VerificationRules` of the `PreparedRun` come from one read. It renders the prompt of the request and checks its size, and the
`PreparedRun` carries the text. `AgentRunner` builds the request from the `RunContext` and passes `PreparedRun.Prompt` on unchanged, whatever the run kind. A broken
template throws, and a prompt over
`PromptTemplate.MaxPromptBytes` comes back as `RunPreparationResult.OversizedPrompt` instead of a `PreparedRun`, so both stop
before the run exists. The rules of a project reach the agent as part of the
prompt and not as a file in the workspace, because they live in the harness folder, outside the workspace.

A `FixPrompt` adds `{{failure}}` and `{{handoff}}` to the five values of its `TaskPrompt`. A `ReviewPrompt` has
`{{task}}`, `{{review_skill}}`, `{{size_limit}}`, `{{diff}}` and `{{handoff}}`. Both use `EarlierHandoff.None` when there
is no handoff.
`RunRequest` is abstract with seven cases. `ImplementRequest` carries the task and no input of its own, and
`FixRequest.Fix`, `ContinueRequest.Continue`, `ReviewRequest.Review` and `PlanRequest.Plan` carry the input of their run
as a positional member. These five requests of a task also carry the `Lease` of the attempt. `SweepRequest` carries its
`JobKey` and its `Night` the same way, and `TriageRequest` adds its input as `TriageRequest.Triage`. So no request
misses its input or carries the input of another kind. Each case also answers the questions that `RunService`,
`RunEventPublisher` and `CreateWorkspaceStep` ask of every request. `Attempt` is the number of the attempt, from the
lease, and `null` for a `SweepRequest` and a `TriageRequest`, whose run a job owns. `Sequence` is the number that
`RunId.For` puts in the run id, 1 by default and the `Round` of a `FixRequest`, `ContinueRequest` or `ReviewRequest`.
`Origin` is the `WorkspaceOrigin` of the run, `FromBase` for an `ImplementRequest`, a `PlanRequest`, a `SweepRequest`
and a `TriageRequest`, `FromWorkspace` for a `FixRequest`, `FromBranch` for a `ContinueRequest` and `null` for a
`ReviewRequest`, whose kind has no workspace.

`FixKind` and `ReviewKind` pass the handoff text through `SecretSet.Redact` before it fills `{{handoff}}`, in both prompts. The
handoff is written by the agent in a sandbox that holds the Claude token, and the prompt reaches the container as an
argument of `claude -p`, which the host can read. `FixKind` passes the failure of a fix prompt through `SecretSet.Redact` too.
The failure is either the output of checks that ran in verifier containers, which `VerifyingStage` redacts, or the
verdict, which `ReviewingStage` redacts, so this second replacement is a guard in depth. `SecretSet.Redact` replaces the loaded secret values and then the token patterns of `SecretPatterns`, see
[Run records](run-records.md#redaction). The diff is not redacted there. It covers the change from the base commit to the head commit, and `ScanCommitStep`
scanned each commit of it for the secrets before the ladder ran.

`Render` makes one pass over the template with a generated regular expression. Text inside a value is never scanned
again, so a task that contains Angular's `{{title}}` reaches the agent unchanged. `Render` throws
`InvalidInputException` in two cases, a placeholder in the template without a value and a value whose placeholder is
not in the template. Both mean that the template and the caller disagree, and a prompt with a hole in it must not
start a run.

### Runner

`AgentRunner.RunAsync(AgentRunRequest, CancellationToken)` runs one session and returns an `AgentTelemetry`. The
constructor takes an `IAgentCli`, an `IRunOutputStore`, a `SandboxSession`, a `RunEnvironment` and the
`SandboxOptions` as `IOptions`. The model, the limits and the timeout of a run come with the request, as an
`AgentProfile`, so one runner serves the agent and the reviewer. The runner does not know Docker or files. It reaches the agent CLI, the run output and
the sandbox only through these types. The run steps call the overload `RunAsync(RunContext, HandoffLocation?, CancellationToken)`,
which builds the request from the run context, see [Configuration](#configuration). The `RunKindShape` on the run context
decides whether that request has a workspace and sidecars, so the runner never tests the run kind, see
[Adding a run kind](#adding-a-run-kind).

| Part | Owns |
|---|---|
| `AgentRunner` | Opens the run environment, builds the `SandboxSpec`, opens the run output, sends every output line to the output and every stdout line to the parser, and hands every parsed event to the run event publisher |
| `RunEnvironment` | Creates the run network, `cade-run-<RunId>`, starts the sidecars of the project on it and returns an `ActiveRunEnvironment` that removes the sidecars and then the network on dispose |
| `SandboxSession` | Starts the container, streams its output, waits for the exit, applies the timeout and always removes the container |
| `AgentEventAccumulator` | Folds the parsed events into the fields of `AgentTelemetry` |
| `IAgentCli` | The command line and the parser of one agent CLI |
| `IRunOutputStore` | Where the lines of a run are kept |

The runner also hands events on. It writes each line to the run output first, parses a stdout line once, feeds the
result to `AgentEventAccumulator` and then hands each event to `AgentRunRequest.Events`, the `RunEventPublisher` of the
run, see [Run events](run-events.md).

`SandboxSession` is not tied to the agent. It takes a `SandboxSpec`, a callback for each `OutputLine`, a timeout and a
`SecretSet`, and any other container run can use it unchanged. The runner passes the `SecretSet` of the request, which
the session uses only to redact a log message.

The runner builds an `AgentInvocation` with `AgentProfile.ToInvocation`, from the prompt of the request and from the
`Model`, `Effort`, `MaxTurns`, `MaxBudgetUsd` and `Answer` of `AgentRunRequest.Profile`. It passes the `SecretSet` of the request to `IAgentCli.BuildCommand`, so the runner names no secret
key. The result is a `SandboxCommand` with the arguments and the environment of the agent. `ClaudeCodeCli` returns this
command, where `MaxBudgetUsd` and `MaxTurns` are formatted with `CultureInfo.InvariantCulture`.

```text
claude -p <prompt> --output-format stream-json --verbose --model <Model> --effort <Effort> --max-turns <MaxTurns> --max-budget-usd <MaxBudgetUsd> --permission-mode bypassPermissions
```

`ClaudeCodeCli` puts two more variables into the environment of the command, next to the token. Claude Code stops a Bash
command after 120 seconds by default, and one check of a project can take longer, for example `dotnet test` of Claushh.

| Variable | Value |
|---|---|
| `BASH_DEFAULT_TIMEOUT_MS` | `ClaudeCodeCli.BashDefaultTimeoutMs`, 600000, the limit of a Bash command that sets none |
| `BASH_MAX_TIMEOUT_MS` | `ClaudeCodeCli.BashMaxTimeoutMs`, 1800000, the highest limit the agent can ask for |

Both are constants of the class and not configuration. The reader of the project files rejects a sidecar variable with one
of these names, so a sidecar cannot replace them.

| Setting | Value |
|---|---|
| Container name | `cade-run-<RunId>` |
| Label | `cade.run-id=<RunId>` |
| Environment | `CLAUDE_CODE_OAUTH_TOKEN`, `BASH_DEFAULT_TIMEOUT_MS` and `BASH_MAX_TIMEOUT_MS` from the `SandboxCommand`, the connection variable of every sidecar from `ActiveRunEnvironment.Variables`, `CADE_PROJECT` with `AgentRunRequest.Project` and `CADE_RUN_KIND` (`SandboxLayout.RunKindVariable`) with the `RunKindNames` name of `AgentRunRequest.Kind`, such as `implement`, `fix` or `review`. Every agent sandbox carries `CADE_PROJECT` and `CADE_RUN_KIND`. The Docker adapter adds the six proxy variables, see [Sandbox runtime](sandbox-runtime.md) |
| Workspace | `AgentRunRequest.Workspace`, mounted at `/workspace`. Without one, nothing is mounted at `/workspace` and the folder stays the empty directory of the image, see [Review runs](#review-runs) |
| Handoff | `AgentRunRequest.Handoff`, mounted at `/handoff` read-write. `RunAgentStep` creates the folder with `IHandoffStore.Create`, see [Harness](harness.md#the-handoff). The agent writes `handoff.md` there, and an implement run may also write `question.md`, which `RunningStage` reads after the run, see [Task pipeline](task-pipeline.md#questions). An implement or a fix run may also write `document.md` with a folder `pictures`, which `KeepDocumentStep` reads after the agent, see [Run records](run-records.md#the-document-of-an-agent). A sweep run writes `findings.jsonl` there, see [Sweep runs](#sweep-runs) |
| Harness | `AgentRunRequest.Harness`, mounted at `/harness` read-only |
| Memory, CPU | `MemoryBytes` and `Cpus` of `SandboxOptions`, passed as `ResourceLimits` |
| Network | `ActiveRunEnvironment.Network`, the run network of the run, with `SandboxRole.Agent` |

The sandbox image adds `DISABLE_UPDATES` and `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC` to the environment
([Sandbox image](sandbox-image.md)).

```mermaid
sequenceDiagram
    participant C as Caller
    participant A as AgentRunner
    participant O as IRunOutput
    participant X as SandboxSession
    participant S as ISandboxRuntime
    participant P as IAgentCli
    C->>A: RunAsync(request)
    A->>S: CreateNetworkAsync(network)
    A->>S: StartSidecarAsync(spec), once per sidecar
    A->>P: BuildCommand(invocation, secrets)
    P-->>A: SandboxCommand
    A->>O: OpenAsync(run)
    A->>X: RunAsync(spec, callback, timeout, secrets)
    X->>S: StartAsync(spec)
    loop each output line
        S-->>X: OutputLine
        X->>A: callback(line)
        A->>O: WriteAsync(line)
        opt stdout
            A->>P: ParseLine(line)
            P-->>A: events
        end
    end
    X->>S: WaitAsync(name)
    S-->>X: exit code
    X->>S: RemoveAsync(name)
    X-->>A: SandboxExit
    A->>O: DisposeAsync
    A->>S: RemoveAsync(sidecar), once per sidecar
    A->>S: RemoveNetworkAsync(network)
    A-->>C: AgentTelemetry
```

The output gets every line, stdout and stderr, before the parser sees it. Only stdout lines are parsed. The run
network and its sidecars are created before the output is opened. Each sidecar gets its own random password, and the
connection string that holds it reaches the sandbox only through the environment, see
[Sandbox runtime](sandbox-runtime.md#sidecars). `AgentRunner` throws `InvalidOperationException` when the agent command
already sets a name that the run adds. The output is opened before the container starts and is disposed after
the session returns, so every line reaches it first. The sidecars are removed after the session removed the container, and the network is removed last, because Docker deletes a network only when no container is attached. The removal uses
`CancellationToken.None`, so it also runs after a timeout, a cancel and an exception.
`FileRunOutputStore` in `src/Cade.Adapters.Local/Runs/` implements `IRunOutputStore`. `OpenAsync` creates the run
directory `<runs root>/<RunId>` and opens `transcript.jsonl` for the stdout lines, noise that is not JSON included, and
`stderr.log` for the stderr lines. Both writers flush after each line, so the files are complete up to the last line
even when the worker stops. An existing file at either path is overwritten.

`AgentEventAccumulator.AddRange` keeps the first `SessionStarted`, the last `SessionFinished`, the last
`AnswerReturned` and the number of `ToolCalled` events. It ignores `AgentSaid` and `ToolReturned`. It finds the result by event type and never assumes that it is the last line of the stream.
`ToTelemetry(exitCode, termination)` returns the `AgentTelemetry`.

| Field of `AgentTelemetry` | Meaning |
|---|---|
| `Session` | The first `SessionStarted`, or `null` when none was seen |
| `Finished` | The last `SessionFinished`, or `null` when none was seen |
| `ToolCalls` | The number of `ToolCalled` events |
| `ExitCode` | The exit code of the container, or `null` after a timeout |
| `Termination` | `Exited`, or `TimedOut` when the run was stopped at the timeout |
| `Answer` | The `IStructuredAnswer` of the last `AnswerReturned`, or `null` when none was seen |
| `Verdict` | `Answer` as a `ReviewVerdict`, or `null` when there is no answer or it is of another kind |
| `FinishedCleanly` | `true` when `Termination` is `Exited`, `ExitCode` is 0 and `Finished` is not `null` and not an error |

#### Timeout and cleanup

`SandboxSession.RunAsync` starts the container, reads the output and waits for the exit under one token. It is linked
to the caller's token and is cancelled after the timeout, which `AgentProfile.Timeout` gives the runner. A
cancellation counts as a timeout only when the timeout source is cancelled and the caller's token is not. The result
then has `Termination` `TimedOut` and `ExitCode` `null`, and the runner keeps the session and tool count seen so far.
When the caller's token is cancelled, the `OperationCanceledException` reaches the caller.

`SandboxSession` calls `RemoveAsync` once after every run, a successful one included, and gets
`CancellationToken.None`. Docker.DotNet throws at once for a token that is already cancelled, and the container of
a timed-out or cancelled run would stay behind.

Every call of the runtime addresses the container by its `SandboxName`, `cade-run-<RunId>`. When `StartAsync` throws,
the session cannot tell whether the container exists. The cancellation may have hit `CreateContainerAsync` after the
daemon created it and before the call returned. The session then removes the container by its name, and
`DockerSandboxRuntime.RemoveAsync` ignores a container that does not exist. A removal failure is swallowed only while
another exception that is not the timeout is already leaving `RunAsync`, so the exception of the failed start, read or
callback is the one the caller sees. The swallowed failure is not lost. The session logs a warning that names the
sandbox and holds the message with every secret replaced by `***`. After a timeout the run returns a `TimedOut` result and nothing else would report
the failure, so a removal failure is thrown then. A container whose creation was still in flight at the daemon when the
removal arrived is not covered, and the name `cade-run-<RunId>` then shows it in `docker ps -a`.

The slots of the worker give the run the token of their lease keeper, which follows the `ApplicationStopping` token of the
host, and `ConsoleLifetime` cancels that token on Ctrl+C, SIGTERM and SIGQUIT. The handlers of `ConsoleLifetime` keep
the process alive, so the removal above runs, the container is
removed, `RunService` ends the run with `Cancelled` and `RunFinalizer` writes the record. The host stops its
handlers when it is disposed, so a late signal never breaks the process.

### Fix runs

A fix run continues an attempt from its head commit. `FixRequest.Fix` is a `FixInput` with the `Workspace` of the head run, the
head `CommitId`, the failure text and the handoff text of the earlier run. The caller has already read the handoff,
so the prompt takes that text and the fix run never reads the handoff store. `FixingStage` and `ReviewingStage` are the callers, see [Task pipeline](task-pipeline.md#verifying-reviewing-and-fixing).

| Step | What it does for a fix run |
|---|---|
| `RunPreparation` | Renders `fix.md` with a `FixPrompt`, which adds `{{failure}}` and `{{handoff}}` to the task values |
| `CreateWorkspaceStep` | Passes `FixRequest.Origin`, which is `WorkspaceOrigin.FromWorkspace(fix.Source, fix.Commit)`, in the `WorkspaceRequest`. The store clones the new workspace from the orchestrator git directory of the head run, at its agent branch, and checks that it is at the head commit |
| `RunAgentStep` | Runs the agent with the agent profile, a new handoff folder and the sidecars of the project, as for an implement run |
| `KeepDocumentStep` | Keeps a copy of the [document of the agent](run-records.md#the-document-of-an-agent), as for an implement run. A run whose agent failed or ran out of time never reaches this step, so it keeps no document |
| `CommitChangesStep` | Commits what the agent changed. The parent of the new commit is the head commit, because the workspace starts there |
| `ScanCommitStep` | Scans the commit for secrets, as for an implement run |
| `FinishCommittedStep` | Ends the run with `Committed` |

A fix run can also continue an open pull request.
`ContinueRequest.Continue` is a `ContinueInput` with the commit CADE pushed last and
the brief, which is `FixBriefs.ForOwnerRequest` of the owner's `/fix` text, or the brief that an external review round
recorded. `FixKind` serves both the `FixRequest` and the
`ContinueRequest`, so a continuation records `RunKind.Fix` and runs the steps of a fix run.
`RunningStage` sends this request with round 1, so the run id ends in `-fix-1`. A ladder fix round of
the same attempt then has round 2 or 3, see [Task pipeline](task-pipeline.md#continuing-a-pull-request).

| Step | What it does for a continuation |
|---|---|
| `RunPreparation` | Renders `continue.md`, read with `IHarness.ReadPromptTemplate(PromptKind.Continue)`, with a `ContinuePrompt` whose request value is the brief, redacted with the secrets, and whose question value is `QuestionOffer.Paragraph`. The paragraph is the one that `task.md` holds, so the agent may ask the owner a question in `/handoff/question.md` |
| `CreateWorkspaceStep` | Passes `ContinueRequest.Origin`, which is `WorkspaceOrigin.FromBranch(continue.LastPushed)`, in the `WorkspaceRequest`. The store clones the branch of the pull request from the mirror, see [Git delivery](git-delivery.md#continued-pull-requests). It ends the run with `BranchMoved` on a `StateChangedException` of that origin, with the message of the exception as the error of the run |
| the other steps | As for any fix run. The parent of the new commit is the branch tip |

A ladder fix round does not offer the question paragraph, because `FixingStage` has no path from `fixing` to `awaiting_answer`.

`FixKind` runs the step list of `ImplementKind`, see [Task pipeline](task-pipeline.md#run-step-lists).
The fix run owns a git directory of its own, which fetches the base
and the head. It never releases or discards the workspace it continues from, so the git directory of the head run
stays on disk. A fix run that changes nothing ends with `NoChanges`.

A run id carries the kind and a sequence, so the runs of one attempt differ even when the clock stands still. An implement
run keeps `<task>-<yyyyMMddHHmmss>`. A fix run is `<task>-<yyyyMMddHHmmss>-fix-<n>` and a review run `<task>-<yyyyMMddHHmmss>-review-<n>`, where the time is the start of that run and `n` is
`RunRequest.Sequence`, the `Round` of the `FixRequest`, `ContinueRequest` or `ReviewRequest`, which counts the runs of
that kind in the attempt from 1. On a continuation the first fix run is the
continuation itself, so a run id that ends in `-fix-1` can be a continuation and the ladder fix rounds of that attempt start at `-fix-2`. `RunId.For(task, startedAt, role, sequence)`
builds them from the `RunRole` of the run kind, and the verifier runs have `-verify-<n>` from `RunRole.Verifier`.
`RunRole.Sweep` and `RunRole.Triage` give `-sweep-<n>` and `-triage-<n>`, for the runs of `SweepKind` and `TriageKind`.

### Review runs

A review run is a Claude Code session without a workspace that returns a verdict. `ReviewRequest.Review` is a `ReviewInput` with
the commit, the diff and the handoff text. `RunPreparation` renders `review.md` with a `ReviewPrompt`, so the diff and
the handoff are inline in the prompt.

The run has no workspace because Claude Code loads `CLAUDE.md` and the `.claude/` folder from its working directory. A
checkout of the agent's commit would let the agent write the instructions of its own reviewer. The shape of `ReviewKind`
says so, with `Workspace` and `Sidecars` both `false`, `Answer` `AnswerKind.Verdict` and `Skill` `SkillNeed.Required`.
Without a workspace, `/workspace`
is the empty folder of the image, and `DockerContainerFactory` adds no bind for it. The run also gets no handoff folder
and no sidecar. It still has the run network, the proxy and the read-only harness mount.

`AnswerStep` is the only step of `ReviewKind`, which builds it with the outcome `Reviewed` and the error
`ReviewKind.NoVerdict`. It runs the reviewer through `AgentRunner`, which records the agent, and then ends the run.

| Result of the session | Outcome |
|---|---|
| Stopped at the timeout | `TimedOut` |
| Not finished cleanly | `AgentFailed` |
| Finished cleanly without a verdict, or with one that breaks the schema | `AgentFailed`, with the error `the reviewer returned no verdict` |
| Finished cleanly with a verdict | `Reviewed`, a success that keeps no workspace and no git directory |

The verdict is in `AgentTelemetry.Verdict`. When the session reported no model, `ProvenanceFactory` stores the model of
the profile that the run started with, so a review run that fails before the init line records the model that CADE asked
for and not one that the agent reported.

### Plan runs

A plan run is a Claude Code session that reads a checkout of the base branch of an epic and returns the split of the
epic into child issues. `PlanKind` in `src/Cade.Application/Runs/Kinds/Plan/` serves a `PlanRequest`, whose `Plan` is a
`PlanInput`. Its `Feedback` holds the problems of the split that the previous attempt refused, or `null`.
`RunningStage` starts a plan run for an epic task, redacts its answer and stores it with
`IRunEvidenceStore.SaveSplitAsync`, see [Task pipeline](task-pipeline.md#epics-and-the-split).

| Step | What it does for a plan run |
|---|---|
| `RunPreparation` | Renders `plan.md` with a `PlanPrompt`. Its values are `{{repo}}`, `{{project_instructions}}`, `{{plan_skill}}` with the text that `IHarness.ReadSkill(repository, RunKind.Plan)` reads from `plan-skill.md`, `{{size_limit}}`, `{{task}}` with the epic, and `{{feedback}}` with the feedback redacted with the secrets, or `PlanPrompt.NoFeedback` when there is none |
| `CreateWorkspaceStep` | Passes `PlanRequest.Origin`, which is `WorkspaceOrigin.FromBase`, so the workspace is a clone of the base branch as for an implement run |
| `AnswerStep` | Runs the planner through `AgentRunner` with the `Cade:Plan` profile and no handoff folder, and then ends the run |

The shape of `PlanKind` has `Workspace` `true`, `Sidecars` `false`, `Answer` `AnswerKind.Split` and `Skill`
`SkillNeed.Required`. The planner reads the code the epic touches. It may write in its workspace, but the kind has no
step that commits, scans or pushes, so nothing it writes leaves the sandbox. It runs no checks, so no sidecar starts.
`PlanRequest` keeps the `Sequence` 1, so the run id ends in `-plan-1`.

| Result of the session | Outcome |
|---|---|
| Stopped at the timeout | `TimedOut` |
| Not finished cleanly | `AgentFailed` |
| Finished cleanly without a split, or with output that breaks the schema | `AgentFailed`, with the error `the planner returned no split`, which is `PlanKind.NoSplit` |
| Finished cleanly with a split, accepted or refused | `Planned`, a success that keeps no workspace and no git directory |

The answer is in `AgentTelemetry.Answer` as a `SplitAnswer` in `src/Cade.Domain/Planning/`. It is `Accepted` with a
`SplitProposal` or `Refused` with the problem lines. A refused split still ends the run with `Planned`, because the
planner answered and its problems are the feedback of the next attempt.

#### Split

The planner answers with `SplitSchema.Json`. The schema is closed. The root and each child have `additionalProperties`
`false`, and `SplitReader` reads it with the options of `VerdictReader`. It refuses unmapped members, duplicate
properties and a `null` anywhere.

| Field | Values |
|---|---|
| `children` | the list of children, required |
| `title` | a string, required, read with `TaskTitle.TryParse` |
| `goal` | a string, required |
| `acceptance_criteria` | a string with one line per criterion, required |
| `kind` | `spec`, `feature`, `fix` or `chore`, required, read with `TaskKindNames.TryParse` |
| `area` | a string, optional |
| `out_of_scope` | a string, optional |
| `depends_on` | a list of integers, required, the 1-based positions of the children that must be merged first |

`SplitReader.Read` returns `null` for output that breaks the schema, and the parser then returns only `SessionFinished`.
That happens for output that is no object, a property that is missing, extra or given twice, a value of the wrong JSON
type, `null` included, a `null` child, a kind that `TaskKindNames` does not know and a string that holds an escaped lone
surrogate. For that string `GetString` throws `InvalidOperationException`, which the serializer rethrows as the
`JsonException` that the reader catches. Every other output is an answer. A
title that `TaskTitle` refuses gives `Refused` with one line `child <i>: <rule>` for each such title, and no other rule
is checked, because no child can be built without its title. Otherwise the children go to `SplitProposal.TryCreate`,
which gives `Accepted` or `Refused` with every problem it finds.

| Rule of `SplitProposal.TryCreate` | Problem line |
|---|---|
| The split has `SplitProposal.MinChildren` (2) to `MaxChildren` (12) children | `the split must have 2 to 12 children` |
| No child is an epic. The word `epic` is outside the enum of the schema, but the reader reads it, so this rule names the child | `child <i>: a child cannot be an epic` |
| Every position in `depends_on` is another child of the split, listed once | `child <i>: a child cannot depend on itself`, `child <i>: depends on <n>, which is not a child of the split` or `child <i>: depends on <n> twice` |
| A feature depends on a spec child of the split | `child <i>: a feature needs a spec child among its dependencies` |
| A child reads as a task spec | each problem of `TaskSpec.Problems` for the id `split-child-<i>` and the markdown `# <title>`, a blank line and `IssueBody.Render(null, null, [])`, prefixed `child <i>: ` |
| The dependencies form no cycle. It is checked only when every position is another child | `the dependencies form a cycle` |

`IssueBody` holds the fields of the issue form without Parent and Depends on, and every issue CADE creates is rendered
from one. `Render(marker, parent, dependsOn)` writes the marker first when one is given, then `### Goal`,
`### Acceptance criteria`, `### Kind`, `### Area` and `### Out of scope`, each with a blank line and its text trimmed, then
`### Parent` with `#<number>` and `### Depends on` with one line `- #<number>` per issue. A blank line separates the
blocks, and a section without text is left out. This is the rendering of the issue form, so `TaskSpec` reads it as it
reads an issue the owner filled in, and the marker sits before the first heading, where `TaskSpec` reads no section. A
heading inside the text of a field opens a section of its own. When it names a section that `TaskSpec` knows, that
section appears twice and the child is refused.

`SplitProposal.CreationOrder()` gives the positions in an order where every child comes after its dependencies, the
lower position first among the children that are ready.

### Sweep runs

A sweep run is a Claude Code session that reads a checkout of the base branch and writes down what is wrong in it.
`SweepKind` in `src/Cade.Application/Runs/Kinds/Sweep/` serves a `SweepRequest`, which holds the `JobKey` of the job that
owns the run and the `Night` as a `DateOnly`. `SweepRuns` in `src/Cade.Application/Night/Sweep/SweepRuns.cs` starts it for the
night loop, see [Worker](worker.md#night-loop).

| Step | What it does for a sweep run |
|---|---|
| `RunPreparation` | Renders `sweep.md` with a `SweepPrompt`. Its values are `{{repo}}`, `{{project_instructions}}`, `{{sweep_skill}}` with the text that `IHarness.ReadSkill(repository, RunKind.Sweep)` reads from `sweep-skill.md`, `{{night}}` as `yyyy-MM-dd` and `{{weekday}}` as the English name of the day. It has no task value, because CADE wrote the spec of the job and it holds no work for the agent |
| `CreateWorkspaceStep` | Passes `SweepRequest.Origin`, which is `WorkspaceOrigin.FromBase`, so the workspace is a clone of the base branch with its history |
| `RunAgentStep` | Runs the agent with the `Cade:Sweep` profile and a new handoff folder. It ends the run with `TimedOut` or `AgentFailed` when the agent did not finish cleanly |
| `FinishSweptStep` | Ends the run with `Swept`, a success that keeps no workspace and no git directory |

The shape of `SweepKind` has `Workspace` `true`, `Sidecars` `false`, `Answer` `null` and `Skill` `SkillNeed.Optional`. Like
a plan run, the sweep may write in its workspace, but the kind has no step that commits, scans or pushes, so nothing it
writes there leaves the sandbox. The skill is optional because the harness preflight reads a required one before each
intake pass, and a project without `sweep-skill.md` must still take issues. A sweep cannot run without it. `ReadSkill`
throws `InvalidInputException` for a missing file, so `NightLoop` asks `IHarness.FindSkill` before it starts a sweep.

The agent gives no structured answer. It writes one finding per line to `/handoff/findings.jsonl` as soon as it has one, so
a run that its budget or its timeout cuts can still leave findings. `SweepRuns` reads them with
`IHandoffStore.ReadFindings` after the run, whatever its outcome, see [Harness](harness.md#the-findings-file). The sandbox holds the Claude token and the agent wrote
the lines, so `SweepFindings.For(lines, run, job, repository, redact)` in `src/Cade.Application/Night/Sweep/SweepFindings.cs`
passes the text, the path and the evidence of each line through `redact` when it turns the lines into
`NewFinding.FromSweep` values. `IFindingStore.RecordAsync` stores those, see [Database](database.md#findings).

### Triage runs

A triage run is a Claude Code session that judges stored findings of one repository. It returns one verdict for each
finding, which is to file it as an issue, to reject it or to call it a duplicate. `TriageKind` in
`src/Cade.Application/Runs/Kinds/Triage/` serves a `TriageRequest`, which holds the `JobKey`, the `Night` and a
`TriageInput`. `TriageRuns` in `src/Cade.Application/Night/Triage/TriageRuns.cs` starts it for the night loop when the repository
has an untriaged finding, see [Worker](worker.md#night-loop).

| Step | What it does for a triage run |
|---|---|
| `RunPreparation` | Renders `triage.md` with a `TriagePrompt`. Its values are `{{repo}}`, `{{project_instructions}}`, `{{size_limit}}`, `{{night}}` as `yyyy-MM-dd`, `{{findings}}`, `{{context}}` and `{{open_issues}}` |
| `CreateWorkspaceStep` | Passes `TriageRequest.Origin`, which is `WorkspaceOrigin.FromBase`, so the agent can read the code that a finding names |
| `AnswerStep` | Runs the agent with the `Cade:Triage` profile. It ends the run with `Triaged` when an answer came back, and with `AgentFailed` and `TriageKind.NoTriage` when a clean session gave none |

The shape of `TriageKind` has `Workspace` `true`, `Sidecars` `false`, `Answer` `AnswerKind.Triage` and `Skill`
`SkillNeed.None`. Like a plan run, it has no step that commits, scans or pushes, so nothing it writes in its workspace
leaves the sandbox.

#### What a triage reads

`TriageInput.For` in `src/Cade.Application/Night/Triage/TriageInput.cs` builds the input from four things, the untriaged
findings, the count of all untriaged findings of the repository, the findings that were judged lately and the open issues.
It is the only way to build one, so every part is within its limits.

| Part | Order | Most entries | Most bytes | Text of an entry |
|---|---|---|---|---|
| `ToJudge` | oldest first | `MaxToJudge` (50) | `MaxToJudgeBytes` (56000) | the id, source, path and category, then the text and the evidence |
| `Context` | last judged first | `MaxContext` (200) | `MaxContextBytes` (32000) | the id, source, path, category and verdict, then the text and the reason of the verdict |
| `Issues` | oldest first, without pull requests | `MaxIssues` (300) | `MaxIssuesBytes` (16000) | the number and the first 120 characters of the title |

The first entry that does not fit ends its part, so an old finding is never passed over for a younger one that is
shorter. The bytes are those of the text the prompt gets, because `TriageEntries` renders the entry for the measuring and
for `TriagePrompt`. The limits of a stored finding keep one entry far below the budget of `ToJudge`, so a triage always
judges at least one finding. `TriageInput.Waiting` is the number of untriaged findings that this triage leaves out. The
three budgets leave 16000 of the 120000 bytes of `PromptTemplate.MaxPromptBytes` for the template, the project
instructions and the size limit. `For` throws `ArgumentException` when there is no finding to judge.

`TriageRuns.HasWaitingAsync` says whether any finding of the repository waits, and `TriageRuns.RunAsync` builds the input
right before the run. `IFindingStore.UntriagedAsync`, `UntriagedCountAsync` and `TriagedSinceAsync` read the findings, see
[Database](database.md#findings). The context goes back `TriageInput.ContextDays` (30) days, which is the number that
`triage.md` names.
`IRepositoryHost.ListOpenIssuesAsync(repository, secrets, ct)` gives the open issues with any label from any account.

Agents and GitHub users wrote the texts of the entries. A text, an evidence and a reason stand inside a code fence that
is longer than any run of backticks in them, and a path and a title are put on one line, so none of them can look like an
entry of its own.

#### The answer of a triage

`TriageSchema.Json` is closed like the schema of the split.

| Field | Values |
|---|---|
| `verdicts` | the list of verdicts, required |
| `finding_id` | an integer, required |
| `verdict` | `file`, `reject` or `duplicate`, required, read with `FindingVerdictNames.TryParse` |
| `reason` | a string, required |
| `issue` | an object, optional, with the required `title`, `goal`, `acceptance_criteria` and `kind` and the optional `area` and `out_of_scope`, with the same values as a child of the split |
| `duplicate_of_finding_id` | an integer, optional |
| `duplicate_of_issue` | an integer, optional |

`TriageReader.Read` returns `null` for output that breaks the schema, and the parser then returns only
`SessionFinished`. It takes a `null` for one of the last three fields as a missing one, and refuses every other `null`.
`Read` also returns `null` for a string that holds an escaped lone surrogate, as in the reader of a split. Otherwise it
returns an `UncheckedTriage`. The adapter does not know which findings the run was given, so it checks no rule beyond
the shape. The word `epic` is outside the enum of the schema, but the reader reads it, so the rule of
`TriageAnswer.Create` that refuses an epic names the finding.

`TriageAnswers.For(returned, input, redact)` in `src/Cade.Application/Night/Triage/TriageAnswers.cs` checks the answer. It passes
every text of the answer through `redact` first and then calls `TriageAnswer.Create` in
`src/Cade.Domain/Findings/Triage/TriageAnswer.cs` with the ids of `ToJudge` and `Context`. The result is
`TriageAnswer.Accepted` with one `FindingVerdictItem` for each finding, or `TriageAnswer.Refused` with every problem as a
line `finding <id>: <rule>`. One problem refuses the whole answer. Only `Create` can build an `Accepted`, and an
`UncheckedTriage` is another type, so code that takes an `Accepted` never gets an answer that nothing checked.

| Rule of `TriageAnswer.Create` | Problem |
|---|---|
| Every finding to judge has exactly one verdict | `it has no verdict` or `it has more than one verdict` |
| No other finding has a verdict | `it is not one of the findings to judge` |
| The reason is not blank and has at most `ReviewVerdict.MaxTextLength` (2000) characters | `the reason must have 1 to 2000 characters` |
| A `file` has an issue and names no duplicate | `a finding to file needs an issue` or `only a duplicate names another finding or an issue` |
| The issue is no epic, `TaskTitle` accepts its title and the issue reads as a task spec | `the issue cannot be an epic`, the rule of `TaskTitle` or each problem of `TaskSpec.Problems` for the text that `IssueBody.Render(null, null, [])` gives |
| The issue has no parent and no dependency when `TaskSpec` reads that text | `the issue cannot have a parent` or `the issue cannot have a dependency` |
| A `reject` has no issue and names no duplicate | `a rejected finding has no issue and names no duplicate` |
| A `duplicate` has no issue and names exactly one finding or one issue | `only a finding to file has an issue` or `a duplicate names either one finding or one issue` |
| The issue of a duplicate has a number above 0 | `the issue of a duplicate must have a number above 0` |
| The finding of a duplicate is in `ToJudge` or `Context`, is not the finding itself and is not called a duplicate in the same answer | `a duplicate cannot name itself`, `it is called a duplicate of finding <n>, which CADE did not show` or `it is called a duplicate of finding <n>, which this answer calls a duplicate too` |

The answer has no field for a parent or a dependency, but a heading `### Parent` or `### Depends on` inside the text of a
field opens that section. The intake would then give the task a parent or a dependency once the owner starts the issue, so
`Create` reads the issue with the parser of the intake and refuses what it finds.

`For` then checks each issue of an `Accepted` a second time, as it will be filed, with the body that `FindingIssues.BodyFor`
builds, see [Intake](intake.md#the-filed-finding). A finding is judged once, so a problem that only the outbox found would
leave it without an issue. These rules refuse the whole answer too, in the same form.

| Rule of `TriageAnswers.For` | Problem |
|---|---|
| The filed issue reads as a task spec without a parent and a dependency | the problems of `TriageAnswer.SpecProblems`, which `Create` uses too |
| The title and the filed body together stay within `CommentText.MaxBytes` | `the issue cannot be filed, it has <n> bytes` |
| The title and the filed body hold no CADE marker | `the issue cannot be filed, it contains a CADE marker` |

The last two come from the check that `CreateIssueHandler` runs. That check also refuses the prefix of an Anthropic key,
which the filed issue never holds, because `BodyFor` masks it. A part of a key that is split in an unusual way can still get
through both, see [Intake](intake.md#the-filed-finding). A goal or acceptance criteria of which the mask leaves no word give the
problem of a missing section.

The last rule of `Create` keeps a problem from being lost when two findings are called duplicates of each other. An
issue whose title is refused is not read as a task spec, because no `IssueBody` can be built without a title. The rules
do not ask GitHub whether the issue of a duplicate exists.

`TriageRuns` passes the answer through `TriageAnswers.For` and stores the `TriageAnswer`, accepted or refused, in
`runs.result` with `IRunEvidenceStore.SaveTriageAsync`, see [Database](database.md#runs). Then `FindingFiling` turns an
accepted answer into verdicts and proposed issues, see [Intake](intake.md#the-filed-finding). A refused one changes no
finding and makes the job `failed` with its first problem.

### Runs of a job

A run belongs either to a task or to a job, a row of the table `jobs`. `RunRequest.Job` is the `JobKey` of that job, and it
is null for every request of a task. `RunService` passes it to `Run.Start`, and `Run.Identity` carries it as
`RunIdentity.Job` to the record stores. `SweepRequest` and `TriageRequest` are the requests that name a job. `SweepRuns`
sends the first and `TriageRuns` the second, each at most once for a job, see [Worker](worker.md#night-loop).

The kind decides the owner. A sweep or a triage needs a job and every other kind refuses one, which `IsOwnedByJob` of
`RunKinds` in `src/Cade.Domain/Runs/RunKinds.cs` says. `Run.Start` throws `ArgumentOutOfRangeException` for a run that
breaks the rule. `RunService` calls it before the first step, so such a run starts no agent and leaves no record.

The run pipeline names a run, its agent branch and its log scope after a `TaskSpec`, and a job has no task. CADE therefore
writes the spec itself. `JobSpecs.For(project, kind, night)` in `src/Cade.Application/Night/JobRuns/JobSpecs.cs` builds it for
the kinds that a job owns, and any other kind throws `ArgumentOutOfRangeException`. The text goes through
`TaskSpec.Parse`, so it obeys the rules of every other spec.

| Part of the spec | Value |
|---|---|
| `Id` | `<project>-<kind>-<yyyyMMdd>` with the date of the night, for example `cade-sweep-20261222` |
| `Title` | `Night <kind> of <yyyy-MM-dd>` |
| Goal | `Read the repository for CADE's night of <yyyy-MM-dd>. This spec names a job of CADE and not a task of the owner.` |
| Acceptance criteria | `- The run finished and CADE read its output` |
| `Kind` | `chore` |

The spec has no parent and no dependencies, and it is never stored in `tasks`. The run id follows from its id as for any
other run, so a sweep is `cade-sweep-20261222-<yyyyMMddHHmmss>-sweep-1`.

The row of such a run in `runs` holds `job_id` and leaves `task_id` and `attempt` null, see
[Run records](run-records.md#runs-table). `record.json` holds the id of the spec as `taskId` and the key of the job as
`jobId`.

### Outcomes of follow-up runs

`FollowUpTransitions.TryFail(report, label, out failure)` turns the report of a fix or review run into the next state of the task. The
label is `fix round <n>` or `review <n>`. It returns false for `Committed` and `Reviewed`, and true with the `StageResult` of every
other row in `failure`. No row retries, because the
attempt's agent has already started. A cancel is the only row that queues the task again. `BranchMoved` throws
`InvalidOperationException`, because a fix run starts from an earlier workspace and a review run creates none, so no
follow-up run can end with it. `Planned`, `Swept` and `Triaged` belong to other run kinds and throw
`ArgumentOutOfRangeException`. The last two are the successes of a sweep and a triage, `swept` and `triaged` in
`runs.outcome`. `FinishSweptStep` gives `Swept`, and the `AnswerStep` of `TriageKind` gives `Triaged`.

| Report | Next state | Reason |
|---|---|---|
| The run record was not saved | `needs_human` | `could not save the run record: <message>` |
| `NoChanges` | `needs_human` | `<label> made no changes` |
| `AgentFailed` | `needs_human` | `<label> failed (<first error, else result subtype, else exit <code>>)` |
| `TimedOut` | `needs_human` | `<label> timed out` |
| `SecretDetected` | `needs_human` | the first error of the run |
| `OrchestratorError` | `needs_human` | `orchestrator error in <label>: <first error>` |
| `Cancelled` | `queued` | `attempt cancelled` |

### Adding a run kind

`ImplementKind`, `FixKind`, `ReviewKind`, `PlanKind`, `SweepKind` and `TriageKind` are six instances of one template. A
`RunKindDefinition` names its `RunKind`, its `RunKindShape` and its steps. Its `Role` follows from the kind through
`AgentRoles.Of`, and the request case it serves gives its `Sequence` and its `Origin`. `RunService`, `NightRuns`,
`RunPipeline`, `RunPreparation`, `AgentRunner`, `CreateWorkspaceStep` and `HarnessPreflight` read these members and switch
on no request type and no run kind.

| Member of `RunKindShape` | Meaning | `ImplementKind`, `FixKind` | `ReviewKind` | `PlanKind` | `SweepKind` | `TriageKind` |
|---|---|---|---|---|---|---|
| `Workspace` | The sandbox mounts the workspace of the run | `true` | `false` | `true` | `true` | `true` |
| `Sidecars` | The sidecars of the project start on the run network | `true` | `false` | `false` | `false` | `false` |
| `Answer` | The `AnswerKind` the agent must return, or `null`, see [Structured answers](#structured-answers) | `null` | `Verdict` | `Split` | `null` | `Triage` |
| `Skill` | A `SkillNeed`. `Required` makes `harness/projects/<project>/<kind>-skill.md` a file every project must have, `Optional` validates it when it exists, and `None` reads none | `None` | `Required` | `Required` | `Optional` | `None` |

A kind whose agent answers once can end with `AnswerStep`. The kind builds it with its own outcome and its own error for
a clean session without an answer, as `ReviewKind` does with `Reviewed` and `ReviewKind.NoVerdict`, `PlanKind` with
`Planned` and `PlanKind.NoSplit` and `TriageKind` with `Triaged` and `TriageKind.NoTriage`. A kind whose agent works
without an answer runs `RunAgentStep`, which lets a clean session continue, and needs a last step that finishes the run, as `FinishCommittedStep` does with `Committed` and
`FinishSweptStep` with `Swept`.

A new kind touches the places in this checklist. A new kind gets a folder of its own. `ImplementKind`, `FixKind`
and `ReviewKind` keep their definitions, requests and inputs in `Implement/`, `Fix/` and `Review/` under
`src/Cade.Application/Runs/Kinds/`, `PlanKind` has `src/Cade.Application/Runs/Kinds/Plan/` with `PlanRequest`, `PlanInput` and
`PlanPrompt`, `SweepKind` has `src/Cade.Application/Runs/Kinds/Sweep/` with `SweepRequest` and `SweepPrompt`, and `TriageKind`
has `src/Cade.Application/Runs/Kinds/Triage/` with `TriageRequest` and `TriagePrompt`.

| Element | Where |
|---|---|
| `RunKind` value, `RunKindNames`, `RunRole` value and `RunId` suffix, `Run.RoleOf` line, `RunKinds.IsOwnedByJob` when a job owns the kind, `RunOutcome` word for a finished run, `RunOutcomeNames`, `RunOutcomes.IsSuccess` | `src/Cade.Domain/Runs/` with the round trips in `tests/Cade.Tests/Domain/EnumNamesTests.cs`, plus one `runs_kind_check` and one `runs_outcome_check` line in a migration in `src/Cade.Adapters.Postgres/Migrations/` |
| Folder `src/Cade.Application/Runs/Kinds/<Kind>/` with the definition, its request, its input and its prompt values. The definition names its shape and its steps, and the request gives its `Origin`, its `Sequence` when it counts rounds and its `Job` when a job owns the kind. The request of a task takes the `Lease` and overrides `Attempt` | `src/Cade.Application/Runs/Kinds/` |
| `AddRunKind<TKind>()` line in `AddRunFlow` | `src/Cade.Application/ApplicationServiceCollectionExtensions.cs`, and the count of definitions in `RunPipelineTests.Fix_and_review_lists_are_registered` |
| `AgentProfileOptions.<Kind>SectionName` and the entry in `SectionNames`, the section in `appsettings.json`, the row in `docs/operations/configuration.md` | `src/Cade.Application/Agents/AgentProfileOptions.cs`, `src/Cade.Worker/appsettings.json`, `docs/operations/configuration.md` |
| The arm of `AgentRoles.Of` that gives the kind its role | `src/Cade.Application/Agents/AgentRoles.cs`, with `AgentRolesTests` in `tests/Cade.Tests/Application/Agents/` |
| For a new role, the member of `AgentRole`, its word in `AgentRoleNames`, its arm in `AgentRoles.SectionOf`, and a migration that widens the `check` of `role_settings` and of `role_defaults` | `src/Cade.Application/Agents/` and `src/Cade.Adapters.Postgres/Migrations/`, with the round trips in `tests/Cade.Tests/Domain/EnumNamesTests.cs` |
| `PromptKind` value and its line in `HarnessLayout.PromptTemplateFile`, the template `harness/prompts/<kind>.md`, a case in `HarnessTemplatesTests` | `src/Cade.Application/Prompts/PromptKind.cs`, `src/Cade.Adapters.Local/Harness/HarnessLayout.cs`, `harness/prompts/`, `tests/Cade.Tests/Shared/HarnessTemplatesTests.cs` |
| `harness/projects/<project>/<kind>-skill.md` for every project when the shape says `Required`, and for each project that wants the kind when it says `Optional` | `harness/projects/`. `HarnessPreflight` reads it before each intake pass, before the night of each repository and in `cade enqueue` |
| `AnswerKind` value and its lines in `StructuredAnswers`, the schema and the reader, and a Domain type of the answer that implements `IStructuredAnswer` as `ReviewVerdict` does, when the kind answers | `src/Cade.Application/Agents/AnswerKind.cs`, `src/Cade.Adapters.ClaudeCode/Answers/`, `IStructuredAnswer` in `src/Cade.Domain/Agents/` |
| The stage or loop that starts the kind, and the transitions it needs | `src/Cade.Application/Tasks/Stages/`, `TaskTransitions` in `src/Cade.Domain/Tasks/Lifecycle/` |
| Decision action, `DecisionNames`, the `decisions` checks and the reader of the owner's verdict, when the kind proposes | `AutonomyAction` in `src/Cade.Application/Policy/`, `DecisionNames` and `PostgresDeliveryLedger` in `src/Cade.Adapters.Postgres/Delivery/`, `MergeObserver` in `src/Cade.Application/Delivery/` or `FindingVerdicts` in `src/Cade.Application/Intake/FiledIssues/`, a migration |
| Outbox action types and handlers the kind needs | `OutboxActionType` and `OutboxActionTypeNames` in `src/Cade.Application/Outbox/`, an `IOutboxHandler` in one of its sub-folders, `OutboxPayloadCodec` in `src/Cade.Adapters.Postgres/Outbox/Payloads/` |
| A case in `fake-claude.sh` that `CADE_RUN_KIND` picks, with an answer file that the `Dockerfile` copies when the answer is fixed | `tests/Cade.Tests/FakeClaude/` |
| A section in `docs/architecture/agent-run.md`, the glossary rows | `docs/architecture/agent-run.md`, `docs/glossary.md` |

## Configuration

`AgentProfileOptions` in `src/Cade.Application/Agents/` holds the default values of one agent role. It is bound once as
named options for each section in `AgentProfileOptions.SectionNames`, under `Cade:Agent` for the agent, under
`Cade:Review` for the reviewer, under `Cade:Plan` for the planner, under `Cade:Sweep` for the sweep and under
`Cade:Triage` for the triage, and the options name of each profile is its section, held by
`AgentProfileOptions.AgentSectionName`, `ReviewSectionName`, `PlanSectionName`, `SweepSectionName` and
`TriageSectionName`. Only `RoleProfiles` in `src/Cade.Application/Agents/RoleSettings/` reads these options. Its
`CurrentAsync` gives the five values of a role as a `RoleValues`, which are those of the newest stored row of the role
when that row passes the rule, and else those of its section, see [Role settings](role-settings.md). A run takes its
values once, before the span of the run starts and before `RunPreparation`, so it keeps them to its end. `RunService`
asks with the `Role` of the `RunKindDefinition` that serves the request. For a run of a night `NightRuns` asks and hands
the values to `RunService`, which then reads nothing again. `ProfileFrom` of the definition turns the values into the
`AgentProfile` that `RunContext.Profile` carries to the steps. When the read fails, no run starts and the values of the
file are not used instead, see [Failure modes](#failure-modes). `ProfileFrom` takes the answer kind of the profile from
the shape of the definition. `ImplementKind` and `FixKind` turn the values of the writer into an `AgentProfile` that
asks for no answer.

| Field | Meaning |
|---|---|
| `Model` | Value of `--model` |
| `Effort` | Value of `--effort`, which is `high` for every profile in `appsettings.json` |
| `MaxTurns` | Value of `--max-turns` |
| `MaxBudgetUsd` | Value of `--max-budget-usd` |
| `TimeoutSeconds` | Seconds after which the run is stopped. The default in `appsettings.json` is 2400, so that one full `cade-check` and the work of the agent fit in one session |

The effort says how much the model reasons before it answers. Without `--effort` Claude Code runs both models with its own
default, `medium`. It only warns about a level it does not know and goes on with that default, so
`AgentProfileOptionsValidator` refuses such a level before the worker starts. A higher effort uses more tokens, so a run
comes closer to its `MaxBudgetUsd`. The run record does not hold the level.

The `Cade:Review` profile holds the same five settings for the reviewer. `ReviewKind` turns the values of the reviewer
into an `AgentProfile` whose `Answer` is `AnswerKind.Verdict`, which adds `--json-schema` to the command.

| Field | Default in `appsettings.json` |
|---|---|
| `Model` | `claude-sonnet-5-6`, the same model as the agent |
| `Effort` | `high` |
| `MaxTurns` | 15 |
| `MaxBudgetUsd` | 1 |
| `TimeoutSeconds` | 600 |

The reviewer reads one diff and has no files to explore, so it gets 15 turns and a budget of 1 USD, and its timeout is 600 seconds against 2400 for the agent.

The `Cade:Plan` profile holds the same five settings for the planner. `PlanKind` turns the values of the planner into an
`AgentProfile` whose `Answer` is `AnswerKind.Split`, which adds `--json-schema` with `SplitSchema.Json` to the command.

| Field | Default in `appsettings.json` |
|---|---|
| `Model` | `claude-opus-5-6` |
| `Effort` | `high` |
| `MaxTurns` | 40 |
| `MaxBudgetUsd` | 3 |
| `TimeoutSeconds` | 1800 |

A split reads the repository and answers once, so the planner gets more turns than the reviewer's 15 and the agent's 30,
which leaves room for a large repository.

The `Cade:Sweep` profile holds the same five settings for the sweep. `SweepKind` turns the values of the sweep into an
`AgentProfile` that asks for no answer.

| Field | Default in `appsettings.json` |
|---|---|
| `Model` | `claude-sonnet-5-6`, the same model as the agent |
| `Effort` | `high` |
| `MaxTurns` | 40 |
| `MaxBudgetUsd` | 4 |
| `TimeoutSeconds` | 1800 |

The `Cade:Triage` profile holds the same five settings for the triage. `TriageKind` turns the values of the triage into an
`AgentProfile` whose `Answer` is `AnswerKind.Triage`, which adds `--json-schema` with `TriageSchema.Json` to the command.

| Field | Default in `appsettings.json` |
|---|---|
| `Model` | `claude-sonnet-5-6`, the same model as the agent |
| `Effort` | `high` |
| `MaxTurns` | 25 |
| `MaxBudgetUsd` | 2 |
| `TimeoutSeconds` | 1200 |

`SandboxOptions` holds the container settings.

| Field | Meaning |
|---|---|
| `Image` | Sandbox image reference |
| `MemoryBytes` | Memory limit in bytes, passed as `ResourceLimits.MemoryBytes` |
| `Cpus` | CPU limit, passed as `ResourceLimits.Cpus` |

The runner starts the image of `AgentRunRequest.Image` and does not read `SandboxOptions.Image`. The proxy URL belongs to
`DockerSandboxOptions`, and the network comes from the run environment, see [Sandbox runtime](sandbox-runtime.md).

`AgentRunRequest` holds what differs per run, which is `Run` (a `RunId` value), `Kind` (the `RunKind`, whose name
becomes `CADE_RUN_KIND`), `Prompt`, `Workspace` (a
`WorkspaceLocation`, or `null` for a run without a workspace), `Harness` (a `HarnessLocation`), `Secrets` (a
`SecretSet`), `Image` (an `ImageReference`), `Profile` (an `AgentProfile`), `Project` (a `ProjectName`, whose value becomes
`CADE_PROJECT`), `Sidecars` (the `SidecarDefinition` list of the project), `Handoff` (a `HandoffLocation`, or `null`)
and `Events` (the `RunEventPublisher` of the run, see [Run events](run-events.md)).
`AgentRunner.RunAsync(RunContext, HandoffLocation?, CancellationToken)` builds the request from the run context. It takes
the kind from `Run.Kind`, the project from the `PreparedRun`, from its `VerificationRules`, and the profile from
`RunContext.Profile`. That profile
is built from the values of the writer for an implement or fix run, of the reviewer for a review run, of the planner for a
plan run, of the sweep role for a sweep run and of the triage role for a triage run. `RunContext.Shape` is the `RunKindShape` of the definition that serves the request, which
`RunService` puts on the context. When `Shape.Workspace` is `true` the run takes the workspace from
`RunContext.Workspace`, which throws when no earlier step attached one, and otherwise it gets none. When
`Shape.Sidecars` is `true` it takes the sidecars from `PreparedRun.Sidecars`, and otherwise it gets none. The implement
and fix shapes have both, the review shape has neither, see [Review runs](#review-runs), and the plan, sweep and triage shapes
have a workspace and no sidecars, see [Plan runs](#plan-runs), [Sweep runs](#sweep-runs) and [Triage runs](#triage-runs).
The overload records the `AgentTelemetry` on the run and returns `TimedOut`, `AgentFailed`, or `null` when the agent finished cleanly.
`RunAgentStep` creates the handoff folder and passes it, and `AnswerStep` passes no handoff.

`RunAgentStep` calls the `AgentRunner` that `AddCadeApplication` registers. `AddCadeApplication` binds
`AgentProfileOptions` to each section of `AgentProfileOptions.SectionNames`, which are `Cade:Agent`, `Cade:Review`,
`Cade:Plan`, `Cade:Sweep` and `Cade:Triage`, and `SandboxOptions` to `Cade:Sandbox`, each through `AddValidatedOptions`, and
validates all six sections when the host starts. The runs root of the output store is
`StorageLayout.Runs`, the harness is the
`Harness` of the `PreparedRun` and the secrets are the set that `ISecretStore.Read` returned.

## Failure modes

| Situation | What happens |
|---|---|
| The agent runs past the timeout | The container is removed, and the telemetry has `Termination` `TimedOut` and `ExitCode` `null`. |
| The caller cancels | The container is removed, by name, and `OperationCanceledException` is thrown. |
| The agent exits with a non-zero code | Not an error. `ExitCode` holds the code and `Finished` holds the result line when the agent printed one. |
| The agent prints no result line | `Finished` is `null` and `FinishedCleanly` is `false`. |
| The values of the role cannot be read for a run | `RunService` or `NightRuns` throws before the run starts, so there is no run id, no run directory and no record. The values of the file are not used instead, see [Role settings](role-settings.md#failure-modes). |
| The removal of the container fails | The exception is thrown after a timeout and after a normal exit. It is swallowed while another exception is leaving, and that one reaches the caller. The swallowed one is logged as a warning with the sandbox name and the redacted message. |
| The image is missing | `StartAsync` throws, as described in [Sandbox runtime](sandbox-runtime.md), and the exception reaches the caller. |
| The run network cannot be created, for example because the proxy container does not exist | `RunAsync` throws before anything starts. The exception reaches the caller, and the run network is not left behind. |
| A sidecar is not ready, or its image is missing | `RunAsync` throws before the sandbox starts. The sidecars that were started and the run network are removed first, see [Sandbox runtime](sandbox-runtime.md#sidecars). |
| A review run returns no verdict | The run ends with `AgentFailed` and the error `the reviewer returned no verdict`, which is `ReviewKind.NoVerdict`. `FollowUpTransitions.TryFail` maps that to `needs_human`, because a fix run would have nothing to fix. |
| A plan run returns no split | The run ends with `AgentFailed` and the error `the planner returned no split`, which is `PlanKind.NoSplit`. Output that follows the schema and breaks a rule of the split is no such case. It ends the run with `Planned` and a `SplitAnswer.Refused` |
| A triage run returns no answer | The run ends with `AgentFailed` and the error `the triage returned no answer`, which is `TriageKind.NoTriage`. Output that follows the schema and breaks a rule of `TriageAnswer.Create` is no such case. The run ends with `Triaged`, because the rules are checked after it. |
| The removal of the run network fails | It is logged as a warning that names the network and is not thrown. The next startup sweep removes the network. |

## Tests

`tests/Cade.Tests/Adapters/ClaudeCode/ClaudeCodeCliTests.cs` needs no Docker and carries no trait, so it belongs to
the "everything else" category of [Testing](testing.md). Each parser case calls `ParseLine` of a
`ClaudeCodeCli`, with `AnswerKind.Verdict` for the cases about a verdict and `null` for the others.

| Test | What it proves |
|---|---|
| `Init_line_becomes_SessionStarted` | an init line gives a `SessionStarted` with session id, model and version |
| `Assistant_tool_uses_become_ToolCalled_in_order` | a text item gives an `AgentSaid` and each `tool_use` item after it a `ToolCalled`, in order |
| `Result_line_becomes_SessionFinished` | a full result line gives a `SessionFinished` with cost, duration and stop reason |
| `Result_without_optional_fields_has_nulls` | a result without cost, duration and stop reason gives `null` for each |
| `Noise_and_unknown_lines_yield_nothing` | an empty line, text, a cut-off line, an unknown type, a non-object root, a result without required fields, two lines with an escaped lone surrogate in a value and three lines with one in a property name give an empty list |
| `Builds_the_exact_command_line` | the arguments are `claude` and the flags above in order, and the environment holds exactly `CLAUDE_CODE_OAUTH_TOKEN` with the secret value, `BASH_DEFAULT_TIMEOUT_MS` and `BASH_MAX_TIMEOUT_MS` |
| `Command_raises_the_bash_time_limits` | the environment holds `BASH_DEFAULT_TIMEOUT_MS` as `600000` and `BASH_MAX_TIMEOUT_MS` as `1800000` next to the token |
| `Budget_is_written_with_the_invariant_culture` | under the culture `pl-PL`, a budget of `2.5` is written as `2.5` |
| `Verdict_request_adds_the_json_schema` | with the `Answer` `AnswerKind.Verdict` the arguments hold `--json-schema` and `ReviewVerdictSchema.Json` right after the budget, and without an answer no `--json-schema` |
| `Schema_is_closed_and_requires_every_field` | the schema has `additionalProperties` `false` on the verdict and on a finding, and requires the four verdict fields and the finding `text` |
| `Result_with_a_valid_verdict_yields_it` | a result with a valid `structured_output` gives `SessionFinished` and then an `AnswerReturned` whose answer is a `ReviewVerdict` with the mapped values |
| `Result_without_structured_output_has_no_verdict` | a result without `structured_output` gives only `SessionFinished` |
| `Malformed_verdict_is_ignored` | seventeen shapes of `structured_output` give only `SessionFinished`. They cover an unknown decision, an extra property, a missing property, a string where a list belongs, a request for changes without a reason, values of the wrong JSON type and a lone surrogate in a value or a property name |
| `Verdict_that_breaks_a_domain_rule_reads_as_no_verdict` | a `request_changes` without a reason, which `ReviewVerdict.TryCreate` refuses, gives only `SessionFinished` and no exception |
| `Structured_output_tool_call_is_only_a_tool_call` | an assistant line with a `StructuredOutput` tool call gives one `ToolCalled` and no verdict |
| `Verdict_with_an_extra_key_is_refused` | four shapes of `structured_output` give only `SessionFinished`. They are an unknown key on the verdict, an unknown key on a finding and a key given twice on each |
| `Event_with_an_unpaired_surrogate_in_a_property_name_yields_nothing` | a result line whose property name holds the escape `\ud800` gives an empty list, because the serializer decodes every property name of the event before it matches one |
| `Parses_init_with_unknown_fields_and_a_version_of_another_kind` | an init line with fields the parser does not map and a number as `claude_code_version` gives a `SessionStarted` whose version is `null` |
| `Parses_assistant_tool_uses_around_items_it_cannot_read` | a content item that is no object and a `tool_use` item whose `name` is a number are skipped, and the other `tool_use` items still give `ToolCalled` in order |
| `Parses_result_with_unknown_fields_and_optional_fields_of_another_kind` | a result with a field the parser does not map, a string as `total_cost_usd`, a `duration_ms` beyond `long` and a number as `stop_reason` gives a `SessionFinished` with `null` for those three |
| `Parser_returns_text_tool_details_and_tool_ends` | the lines of `FakeClaude/slow.jsonl` give the texts, the tool calls with their ids and details and the tool ends in order, a `thinking` item gives nothing, and a `tool_use` without a detail member, or with a number as `id` and a string as `input`, gives a `ToolCalled` with `null` for them |

`tests/Cade.Tests/Adapters/ClaudeCode/StreamJson/RecordedRunTests.cs` parses two recordings of real runs,
`tests/Cade.Tests/Adapters/ClaudeCode/Recordings/first-real-run.jsonl` and `review-verdict.jsonl` in the same folder.

| Test | What it proves |
|---|---|
| `Real_transcript_yields_one_session_and_one_success` | the recording gives one `SessionStarted` for a `claude-sonnet-5-5` model, one `SessionFinished` with subtype `success` and at least one `ToolCalled` |
| `Recorded_review_run_returns_its_verdict` | `Recordings/review-verdict.jsonl`, parsed with `AnswerKind.Verdict` and folded by an `AgentEventAccumulator`, finishes cleanly and carries the verdict `approve`, the reason `fixture`, `merge_as_is` and no findings |

`tests/Cade.Tests/Application/Prompts/PromptTemplateTests.cs` needs no Docker either. Each test renders a template through a
`TaskPrompt`, a `FixPrompt` or a `ReviewPrompt`.

| Test | What it proves |
|---|---|
| `Renders_all_placeholders` | every placeholder is replaced by its value |
| `Values_are_not_expanded_again` | a `{{repo}}` inside the task body stays as it is |
| `Placeholder_without_value_throws` | a template with `{{owner}}` gives an `InvalidInputException` that names `owner` |
| `Value_without_placeholder_throws` | a template without `{{task}}` gives an `InvalidInputException` that names `task` |
| `Fix_prompt_fills_failure_and_handoff` | `{{failure}}` and `{{handoff}}` are replaced next to the task values |
| `Fix_prompt_without_a_handoff_says_so` | the handoff value is `EarlierHandoff.None` |
| `Review_prompt_fills_its_five_values` | `{{review_skill}}`, `{{size_limit}}`, `{{task}}`, `{{handoff}}` and `{{diff}}` are replaced |
| `Review_prompt_without_a_handoff_says_so` | the handoff value is `EarlierHandoff.None` |

`tests/Cade.Tests/Domain/Agents/AgentTelemetryTests.cs` needs no Docker.

| Test | What it proves |
|---|---|
| `Finished_cleanly_needs_exit_0_and_a_result_without_error` | `FinishedCleanly` is `true` only for `Exited`, exit code 0 and a result that is not an error. Exit code 1, an error result and a timeout give `false` |
| `Missing_result_is_not_clean` | an exit with code 0 and no result gives `false` |

`tests/Cade.Tests/Application/Agents/AgentEventAccumulatorTests.cs` needs no Docker.

| Test | What it proves |
|---|---|
| `First_session_wins_last_result_wins_and_tools_are_counted` | across two calls of `AddRange` the first `SessionStarted` and the last `SessionFinished` are kept, both tool calls are counted, and the exit code and termination are passed on |
| `Verdict_reaches_the_telemetry` | an `AnswerReturned` with a verdict gives `AgentTelemetry.Verdict`, and a run without one gives `null` |
| `Later_verdict_replaces_an_earlier_one` | across two calls of `AddRange` the last verdict is kept |

`tests/Cade.Tests/Domain/Runs/RunIdTests.cs` and
`tests/Cade.Tests/Application/Tasks/Stages/FollowUpTransitionsTests.cs` need no Docker.

| Test | What it proves |
|---|---|
| `Implement_run_id_keeps_its_format` | an implement run is `<task>-<yyyyMMddHHmmss>` and accepts only sequence 1 |
| `Review_and_fix_run_ids_carry_kind_and_sequence` | the ids end in `-review-1` and `-fix-2`, and a sequence below 1 throws |
| `Runs_of_one_attempt_differ_under_a_fixed_clock` | an implement, two verifier, two review and two fix runs at one instant give seven distinct ids |
| `Report_maps_to_the_next_state` | the nine rows of the table above, `Committed` and `Reviewed` giving no failure |
| `Cancelled_run_returns_the_cancelled_result` | the cancel row returns the case `StageResult.Cancelled` |
| `Failed_review_names_its_first_error` | a review without a verdict gives `review 1 failed (the reviewer returned no verdict)` |
| `Failed_run_without_an_error_or_a_result_names_its_exit_code` | without an error and a result line the reason ends in `exit 137` |
| `Saved_record_continues` | a committed run whose record was saved gives no failure, although the record holds an error |

`tests/Cade.Tests/Application/Runs/RunScenarioTests.cs` runs the whole run service in process, over `ScriptedSandboxRuntime`.
The runtime takes its scenarios in order, the last one repeating, and answers a command that holds `--json-schema` with
`review-approve.jsonl` unless a `review-` scenario is queued.

| Test | What it proves |
|---|---|
| `A_fix_run_commits_on_top_of_the_earlier_commit` | the fix run is `Committed`, has kind `Fix` and the id `<task>-<yyyyMMddHHmmss>-fix-1`, its commit has the earlier commit as its only parent, and the git directory of the head run is still there |
| `Continuation_renders_the_fix_prompt_with_the_owner_request` | the prompt is the `continue.md` template with the quoted request and the question paragraph, and the secret of the request is redacted in `Continuation_request_holding_a_secret_is_redacted_in_the_prompt` |
| `A_fix_run_prompt_holds_the_failure_and_the_handoff` | the prompt ends with the failure and the handoff text, and the fix run has its own handoff folder |
| `Fix_and_review_prompts_hold_the_handoff_without_the_token` | a handoff that holds the Claude token reaches the `-p` argument of the fix and the review run as `***` |
| `A_review_run_returns_the_verdict_without_a_workspace` | the run is `Reviewed` with the verdict `approve`, the sandbox spec has no workspace and no handoff, no sidecar starts, the command holds `--json-schema` and the review model and limits, and no workspace or git directory exists |
| `A_review_run_without_a_verdict_is_an_agent_failure` | a session without a verdict ends with `AgentFailed` and the error `the reviewer returned no verdict` |
| `A_review_run_that_asks_for_changes_returns_that_verdict` | the verdict `request_changes` reaches the telemetry |

`tests/Cade.Tests/Application/Runs/RunScenarioDockerTests.cs` carries `[Trait("Category", "Docker")]`.
`A_review_run_in_docker_returns_the_verdict` runs a review run in the fake Claude image, which prints
`review-approve.jsonl` and exits before it touches `/workspace` when `--json-schema` is among its arguments. The test
proves the outcome `Reviewed`, the verdict `approve`, and that neither the container nor the run network is left.

`tests/Cade.Tests/Application/Sandbox/Session/SandboxSessionTests.cs` needs no Docker. The first three cases use a runtime whose
`StartAsync` throws `OperationCanceledException`. The fourth and fifth use a runtime that returns scripted lines. The
sixth uses a runtime whose output stream and removal both throw.

| Test | What it proves |
|---|---|
| `Run_cancelled_during_create_removes_the_container_by_name_with_a_live_token` | when `StartAsync` did not return, `RemoveAsync` gets `cade-run-<RunId>` and a token that is not cancelled |
| `Failing_removal_without_a_handle_does_not_replace_the_original_exception` | when that removal throws `IOException`, the caller still gets `OperationCanceledException` |
| `Failing_removal_after_a_timeout_during_create_is_not_swallowed` | when the timeout fires during `StartAsync` and the removal throws `IOException`, the caller gets the `IOException` |
| `Hanging_sandbox_times_out_and_is_removed` | a runtime whose output never ends gives `TimedOut` with a `null` exit code after the timeout, and `RemoveAsync` runs once by name |
| `Lines_reach_the_callback_in_order` | the callback gets every line in order, stdout and stderr, and the exit code of the runtime is returned with `Exited` |
| `Swallowed_removal_failure_is_logged` | when reading fails and the removal fails too, the read error reaches the caller and exactly one warning names the sandbox and shows the removal message with the secret replaced by `***` |

`tests/Cade.Tests/Adapters/Local/Runs/FileRunOutputStoreTests.cs` needs no Docker. It writes below a temporary directory.

| Test | What it proves |
|---|---|
| `Stdout_goes_to_the_transcript_and_stderr_to_the_log` | stdout lines are in `transcript.jsonl` and stderr lines in `stderr.log`, below the run directory |
| `Each_line_is_on_disk_before_dispose` | a second reader sees each line while the output is still open |

`tests/Cade.Tests/Application/Agents/AgentRunnerTests.cs` carries `[Trait("Category", "Docker")]` and runs the image
`cade/fake-claude:test` ([Fake Claude](testing.md#fake-claude)), so no real token is used. It builds the runner from
`ClaudeCodeCli`, `FileRunOutputStore` and a `SandboxSession` over `DockerSandboxRuntime`.

| Test | What it proves |
|---|---|
| `Successful_run_returns_session_result_and_tool_count` | session id, result subtype, one tool call, exit code 0, termination `Exited`, and the file the fake agent wrote is in the workspace |
| `Transcript_keeps_every_stdout_line` | the transcript has all five stdout lines, the noise line included |
| `Passes_exact_flags_and_environment_names` | the agent received the exact arguments above and all the environment variables named above, those of the image included |
| `Hanging_agent_is_stopped_at_timeout_and_removed` | a hanging agent ends with `TimedOut`, a `null` exit code and the session seen, and the container is gone |
| `Cancelled_run_removes_the_container_and_throws` | cancelling the caller's token during a hanging run throws `OperationCanceledException` and the container is gone |
| `Failing_agent_reports_exit_code_and_error_result` | exit code 1 and a `SessionFinished` with `IsError` and subtype `error_during_execution` |
| `Sandbox_sees_the_sidecar_variable_and_the_project` | with a `postgres:17.11` sidecar the agent sees the variable names `TEST_DATABASE` and `CADE_PROJECT`, and afterwards the sidecar container and the run network are gone |
| `Run_from_context_returns_timed_out` | the overload that takes a `RunContext` returns `TimedOut` for a hanging agent and records the agent on the run with termination `TimedOut` |
| `Review_run_starts_no_sidecars` | a run of `RunKind.Review` with the shape of a review finishes cleanly although its `PreparedRun` lists a sidecar whose image is not on the host, so no sidecar was started |
