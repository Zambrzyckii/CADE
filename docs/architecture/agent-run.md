# Agent run

## Purpose

This page describes how the output of Claude Code, which runs in the sandbox as `claude -p --output-format
stream-json`, is turned into events the worker can use. The code is in `src/Apss.Worker/Agent/`. The sandbox
runtime hands over raw lines ([Sandbox runtime](sandbox-runtime.md)) and the parser gives them a meaning.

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

## Decisions

- [ADR 0005. Unmodified `claude -p` with a subscription token](../decisions/0005-unmodified-claude-cli-in-print-mode.md)
