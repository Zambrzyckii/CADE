# Agent run

## Purpose

This page describes how the worker runs one Claude Code session in the sandbox and turns its output into events. The
agent runs as `claude -p --output-format stream-json`. The code is in `src/Apss.Worker/Agent/`. `PromptRenderer`
builds the prompt, `AgentRunner` starts the sandbox with it ([Sandbox runtime](sandbox-runtime.md)) and reads the
lines, and `StreamJsonParser` gives each line a meaning.

## How it works

### Event stream

Claude Code prints one JSON object per line. `StreamJsonParser.Parse(string line)` reads one such line and returns a
list of `AgentEvent` values. The list is empty for every line the parser does not model. The parser keeps no state
between lines, so the caller feeds it one line at a time.

| Event | Built from | Fields |
|---|---|---|
| `SessionStarted` | `type` `system` with `subtype` `init` | `session_id`, `model`, `claude_code_version` (optional) |
| `ToolCalled` | each `tool_use` item in `message.content` of a `type` `assistant` line | `name` |
| `RunFinished` | `type` `result` | `session_id`, `subtype`, `is_error`, `num_turns`, and optional `total_cost_usd`, `duration_ms`, `stop_reason` |

One assistant line can carry several tool calls, so it yields one `ToolCalled` per `tool_use` item, in the order of
the items. Items of other types, such as `text`, are skipped.

`subtype` of a result is kept as the string Claude Code sends. The documented values are `success`,
`error_max_turns`, `error_during_execution` and `error_max_budget_usd`. The parser does not map them, so a new value
from a later Claude Code version still arrives as a `RunFinished`.

A line yields an event only when its required fields are present with the right JSON type.

| Event | Required fields |
|---|---|
| `SessionStarted` | `session_id` and `model`, both strings |
| `ToolCalled` | `name`, a string |
| `RunFinished` | `session_id` and `subtype` strings, `is_error` boolean, `num_turns` integer |

An optional field that is missing or has another type becomes `null`. `total_cost_usd` is read as `decimal` from the
JSON text, so the value does not depend on the machine's culture.

#### What is ignored

The worker needs three facts about a run, which are that the session started, which tools were called and how the
run ended and what it cost. Everything else is ignored, which keeps the parser small and means a new event type or a new field in a
later Claude Code version does not break it.

- Lines of any other `type`, such as `stream_event`, and `system` lines of any other `subtype`.
- Text, tool inputs and tool results inside assistant and user lines. Only the tool name is read.
- Lines that are not JSON, are cut off, or whose root is not an object. Claude Code can write such noise, and
  `Parse` never throws on it.
- Lines that are valid JSON but hold a string the parser cannot read, such as the escape `\ud800`, a lone
  surrogate. The line yields no event and `Parse` does not throw.

#### The result is found by type

`RunFinished` comes from the line whose `type` is `result`, wherever that line is in the stream. The parser never
looks at the position of a line, so a caller finds the result by searching the parsed events for `RunFinished` and
not by taking the last one. This follows section 6.6 of the design, which says the runner looks the result up by
type and does not assume that it is the last line.

### Prompt

The prompt comes from the template `harness/prompts/task.md`. `PromptRenderer.Render(template, values)` replaces
each placeholder of the form `{{name}}`, where `name` matches `[a-z_]+`, with the value of the same name.

| Placeholder | Meaning |
|---|---|
| `{{repo}}` | The repository the agent works in |
| `{{branch}}` | The branch of the workspace |
| `{{project_instructions}}` | The project's rules, inlined from `harness/projects/<project>/CLAUDE.md` |
| `{{task}}` | The text of the task |

`RunOnce` ([Overview](overview.md)) fills them like this.

| Placeholder | Value |
|---|---|
| `{{repo}}` | `<owner>/<name>` exactly as given in `--repo` |
| `{{branch}}` | `AgentRefs.ForTask(task.Id)`, which is `agent/<task id>` |
| `{{project_instructions}}` | The whole text of `harness/projects/<project>/CLAUDE.md`, where `<project>` is the repository name in lower case |
| `{{task}}` | `TaskFile.Body`, which is the whole task file including its title line |

The renderer does not read files. The caller passes the template text and one value per placeholder. The rules of
a project reach the agent as part of the prompt and not as a file in the workspace, as
[ADR 0016](../decisions/0016-project-instructions-inlined-in-prompt.md) records.

The renderer makes one pass over the template. Text inside a value is never scanned again, so a task that contains
Angular's `{{title}}` reaches the agent unchanged. `Render` throws `InvalidOperationException` in two cases, a
placeholder in the template without a value and a value whose placeholder is not in the template. Both mean that
the template and the caller disagree, and a prompt with a hole in it must not start a run.

### Runner

`AgentRunner.RunAsync(AgentRunRequest, CancellationToken)` runs one session and returns an `AgentRunResult`. It
uses `ISandboxRuntime` and does not know Docker.

The runner starts the container with this command, where `MaxBudgetUsd` and `MaxTurns` are formatted with
`CultureInfo.InvariantCulture`.

```text
claude -p <prompt> --output-format stream-json --verbose --model <Model> --max-turns <MaxTurns> --max-budget-usd <MaxBudgetUsd> --permission-mode bypassPermissions
```

| Setting | Value |
|---|---|
| Container name | `apss-run-<RunId>` |
| Label | `apss.run-id=<RunId>` |
| Environment | `CLAUDE_CODE_OAUTH_TOKEN`, `HTTPS_PROXY`, `HTTP_PROXY`, `https_proxy` and `http_proxy` (the last four are `ProxyUrl`), `NO_PROXY` and `no_proxy` (`localhost,127.0.0.1`) |
| Workspace | `Workspace.Path`, mounted at `/workspace` |
| Harness | `HarnessHostPath`, mounted at `/harness` read-only |
| Network, memory, CPU | `Network`, `MemoryBytes` and `Cpus` of `AgentRunnerOptions` |

The sandbox image adds `DISABLE_UPDATES` and `CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC` to the environment
([Sandbox image](sandbox-image.md)).

```mermaid
sequenceDiagram
    participant C as Caller
    participant A as AgentRunner
    participant S as ISandboxRuntime
    participant P as StreamJsonParser
    C->>A: RunAsync(request)
    A->>A: open transcript and stderr files
    A->>S: StartAsync(spec)
    loop each output line
        S-->>A: OutputLine
        alt stdout
            A->>A: write the line to the transcript
            A->>P: Parse(line)
            P-->>A: events
        else stderr
            A->>A: write the line to the stderr file
        end
    end
    A->>S: WaitAsync(handle)
    S-->>A: exit code
    A->>S: RemoveAsync(handle)
    A-->>C: AgentRunResult
```

The transcript file gets every stdout line, including noise that is not JSON, and the stderr file gets every
stderr line. Both writers flush after each line, so the files are complete up to the last line even when the worker
stops. The runner writes a line before it parses it. An existing file at either path is overwritten, and the
directory of both paths must exist.

From the events the runner keeps the first `SessionStarted`, the last `RunFinished` and the number of `ToolCalled`
events. The runner takes the result line by type and never assumes it is the last line of the stream.

`AgentRunResult` holds these fields.

| Field | Meaning |
|---|---|
| `Session` | The first `SessionStarted`, or `null` when none was seen |
| `Finished` | The last `RunFinished`, or `null` when none was seen |
| `ToolCalls` | The number of `ToolCalled` events |
| `ExitCode` | The exit code of the container, or `null` after a timeout |
| `TimedOut` | `true` when the run was stopped at `Timeout` |
| `Duration` | Time from the start of `RunAsync` to its end, measured with the `TimeProvider` |

#### Timeout and cleanup

Starting the container, reading the output and waiting for the exit run under one token. It is linked to the
caller's token and is cancelled after `AgentRunnerOptions.Timeout`. A cancellation counts as a timeout only when
the timeout source is cancelled and the caller's token is not. The result then has `TimedOut` set and `ExitCode`
`null`, and it keeps the session and tool count seen so far. When the caller's token is cancelled, the
`OperationCanceledException` reaches the caller.

`RemoveAsync` runs in a `finally` block after every run, a successful one included, and gets
`CancellationToken.None`. Docker.DotNet throws at once for a token that is already cancelled, and the container of
a timed-out or cancelled run would stay behind.

When `StartAsync` throws, the runner has no `SandboxHandle`. The cancellation may have hit `CreateContainerAsync` after
the daemon created `apss-run-<RunId>` and before the call returned, so the container exists and nobody holds its id. The
runner then removes the container by its name, which Docker accepts in place of the id, and
`DockerSandboxRuntime.RemoveAsync` ignores a container that does not exist. Any other failure of this removal, such as a
daemon or socket error, is ignored too while the run did not time out, so the exception of `StartAsync` is the one the
caller sees. After a timeout during `StartAsync` the run returns a `TimedOut` result and nothing else would report the
failure, so a removal failure is thrown then. A container whose creation was still in flight at the daemon when the
removal arrived is not covered, and the name `apss-run-<RunId>` then shows it in `docker ps -a`.

`Program` passes the token of a `CancellationTokenSource` that `Console.CancelKeyPress` (Ctrl+C) and SIGTERM cancel.
Both handlers keep the process alive, so the `finally` block above runs, the container is removed and `RunOnce` writes a
record with `OrchestratorError`. `Program` removes both handlers before the source is disposed, and a handler that is
already running ignores `ObjectDisposedException`, so a late signal never breaks the process.

## Configuration

`AgentRunnerOptions` holds the settings that are the same for every run.

| Field | Meaning |
|---|---|
| `Image` | Sandbox image reference, which must exist locally |
| `Network` | Docker network of the sandbox |
| `ProxyUrl` | Egress proxy, set in the four proxy variables |
| `HarnessHostPath` | Host directory mounted at `/harness` |
| `Model` | Value of `--model` |
| `MaxTurns` | Value of `--max-turns` |
| `MaxBudgetUsd` | Value of `--max-budget-usd` |
| `MemoryBytes` | Memory limit in bytes |
| `Cpus` | CPU limit |
| `Timeout` | Time after which the run is stopped |

`AgentRunRequest` holds what differs per run, which is `RunId`, `Prompt`, `Workspace`, `OAuthToken`,
`TranscriptPath` and `StderrPath`.

## Failure modes

| Situation | What happens |
|---|---|
| The agent runs past `Timeout` | The container is removed, and the result has `TimedOut` `true` and `ExitCode` `null`. |
| The caller cancels | The container is removed, by name when `StartAsync` returned no handle, and `OperationCanceledException` is thrown. |
| The agent exits with a non-zero code | Not an error. `ExitCode` holds the code and `Finished` holds the result line when the agent printed one. |
| The agent prints no result line | `Finished` is `null`. |
| The image is missing or the network does not exist | `StartAsync` throws, as described in [Sandbox runtime](sandbox-runtime.md), and the exception reaches the caller. |

## Tests

`tests/Apss.Tests/Agent/StreamJsonParserTests.cs` needs no Docker and carries no trait, so it belongs to the
"everything else" category of [Testing](testing.md).

| Test | What it proves |
|---|---|
| `Init_line_becomes_SessionStarted` | an init line gives a `SessionStarted` with session id, model and version |
| `Assistant_tool_uses_become_ToolCalled_in_order` | text items are skipped and each `tool_use` item gives a `ToolCalled` in order |
| `Result_line_becomes_RunFinished` | a full result line gives a `RunFinished` with cost, duration and stop reason |
| `Result_without_optional_fields_has_nulls` | a result without cost, duration and stop reason gives `null` for each |
| `Noise_and_unknown_lines_yield_nothing` | an empty line, text, a cut-off line, an unknown type, a non-object root and a result without required fields give an empty list |

`tests/Apss.Tests/Agent/PromptRendererTests.cs` needs no Docker either.

| Test | What it proves |
|---|---|
| `Renders_all_placeholders` | every placeholder is replaced by its value |
| `Values_are_not_expanded_again` | a `{{title}}` inside a value stays as it is |
| `Placeholder_without_value_throws` | a placeholder with no value gives an `InvalidOperationException` |
| `Value_without_placeholder_throws` | a value with no placeholder gives an `InvalidOperationException` |

`tests/Apss.Tests/Agent/AgentRunnerCleanupTests.cs` needs no Docker. It uses a runtime whose `StartAsync` throws
`OperationCanceledException`.

| Test | What it proves |
|---|---|
| `Run_cancelled_during_create_removes_the_container_by_name_with_a_live_token` | with no handle, `RemoveAsync` gets `apss-run-<runId>` and a token that is not cancelled |
| `Failing_removal_without_a_handle_does_not_replace_the_original_exception` | when that removal throws `IOException`, the caller still gets `OperationCanceledException` |
| `Failing_removal_after_a_timeout_during_create_is_not_swallowed` | when the timeout fires during `StartAsync` and the removal throws `IOException`, the caller gets the `IOException` |

`tests/Apss.Tests/Agent/AgentRunnerTests.cs` carries `[Trait("Category", "Docker")]` and runs the image
`apss/fake-claude:test` ([Fake Claude](testing.md#fake-claude)), so no real token is used.

| Test | What it proves |
|---|---|
| `Successful_run_returns_session_result_and_tool_count` | session id, result subtype, one tool call, exit code 0, no timeout, and the file the fake agent wrote is in the workspace |
| `Transcript_keeps_every_stdout_line` | the transcript has all five stdout lines, the noise line included |
| `Passes_exact_flags_and_environment_names` | the agent received the exact arguments above and all the environment variables named above, those of the image included |
| `Hanging_agent_is_stopped_at_timeout_and_removed` | a hanging agent ends with `TimedOut`, a `null` exit code and the session seen, and the container is gone |
| `Cancelled_run_removes_the_container_and_throws` | cancelling the caller's token during a hanging run throws `OperationCanceledException` and the container is gone |
| `Failing_agent_reports_exit_code_and_error_result` | exit code 1 and a `RunFinished` with `IsError` and subtype `error_during_execution` |

## Decisions

- [ADR 0005. Unmodified `claude -p` with a subscription token](../decisions/0005-unmodified-claude-cli-in-print-mode.md)
- [ADR 0016. Project instructions inlined into the prompt](../decisions/0016-project-instructions-inlined-in-prompt.md)
