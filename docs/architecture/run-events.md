# Run events

## Purpose

While an agent works, CADE turns what it does into run events, so that a live view can follow a run line by line. Each
event is redacted and then handed to the port `IRunEvents` in `src/Cade.Application/Ports/IRunEvents.cs`.
`NoRunEvents` is the only implementation of the port and does nothing, so no event leaves the worker.

`Publish` of the port takes one event and returns at once. It never throws and never waits for a network, and an event
it cannot send is dropped.

## How it works

`RunEventPublisher` in `src/Cade.Application/Runs/Events/RunEventPublisher.cs` is the only code that builds a run event.
One instance serves one run. `RunService` creates it right after `Run.Start`, with `SecretSet.Redact` of the secrets of
the run, and puts it on the `RunContext`. `AgentRunner` copies it into the `AgentRunRequest`.

A `RunEvent` holds the `RunId`, a number, the time of the `TimeProvider`, `Spans.CurrentTraceParent`, which is `null`
when no span is current, and a `Content`, one of the cases of `RunEventContent`.

### The events

| Case | Published when | Fields |
|---|---|---|
| `TaskRunStarted` | `RunService` starts the run of a task | `Kind`, `Model`, `Task`, `Attempt` |
| `JobRunStarted` | `RunService` starts the run of a job | `Kind`, `Model`, `Job` |
| `Said` | the parser returns `AgentSaid` | `Text` |
| `ToolCall` | the parser returns a `ToolCalled` with a call id | `CallId`, `Tool` and `Detail`, which is empty when the call has none |
| `ToolReturn` | the parser returns `ToolReturned` | `CallId`, `IsError` |
| `Finished` | `RunFinalizer.FinishAsync` has returned | `Outcome`, `Duration`, `Turns`, `CostUsd` |

`Model` is the model of the agent profile, not the one the session reports. `Turns` and `CostUsd` are `null` when the
session reported none. A request for the run of a task holds the `Lease` of the attempt and `RunRequest.Attempt` gives
its number. A request for the run of a job gives `null` there and names its job with `RunRequest.Job`. A request whose
preparation ends without a run publishes nothing, and so does the end of a run whose `FinishAsync` throws.

For each stdout line `AgentRunner` parses once, after the line was written to the run output. It feeds the result to
`AgentEventAccumulator` and then hands each event to `RunEventPublisher.Publish`. Any other kind of `AgentEvent`, and a
`ToolCalled` without a call id, publishes nothing and takes no number.

### Numbers

Every event of a run takes the next number, from 1, before anything can fail. A dropped event keeps its number, so a
gap in the numbers tells a reader that an event is missing.

### Redaction and cut

A text, a detail, a tool name and a call id pass `SecretSet.Redact` first, which replaces the loaded secret values and
then the token patterns of `SecretPatterns`, see [Run records](run-records.md#redaction). Only then `Text.Shorten` cuts
a text and a detail to `RunEventPublisher.TextLimitBytes`, 4096 bytes, and a tool name and a call id to 128 bytes. The
order matters, because a cut through a token leaves a start of it that no pattern finds. The model name comes from the
configuration and is not redacted.

### What never enters an event

- The result of a tool. `ToolReturn` holds only the call and whether it failed.
- A thinking block, which the parser skips.
- Any member of a tool input but the one detail, see [Event stream](agent-run.md#event-stream).
- What the sandbox prints on stderr, which is never parsed.
- A text of the agent that did not pass `SecretSet.Redact`. A secret that is neither loaded nor matches a token pattern
  passes it.

## Failure modes

No failure here changes the outcome of a run, because no method of `RunEventPublisher` lets an exception out.

| Situation | What happens |
|---|---|
| The port throws | The event is dropped. The next event is published as usual |
| `redact` throws, for example `RegexMatchTimeoutException` | The event is dropped and the publisher calls `redact` no more. Every later event of the run but `Finished` takes its number and is dropped, so a pattern that times out holds the output of the agent once and not on every line |
| The first failure of a run | It is logged once as the warning `Run event {Sequence} of run {Run} was dropped after {Failure}`, where `Failure` is the type name of the exception. The exception and its message are not logged, because they can hold the text |
| The logger throws | The exception is ignored |

## Tests

`RecordingRunEvents` in `tests/Cade.Tests/Support/` is the port of these tests. They need no Docker.

| Test | What it proves |
|---|---|
| `RunEventPublisherTests.A_secret_is_gone_before_the_cut` | no eight characters of a token are left in a text, a tool name, a call id or a detail, also when the token lies across the limit of the cut |
| `RunEventPublisherTests.A_failure_drops_the_event_and_keeps_its_number` | a failing redaction and a failing port drop the event without an exception. After a failing port the later events are published, and after a failing redaction only `Finished` is, with `redact` not called again. Each case logs one warning, which holds neither the text of an event nor the message of the exception |
| `RunScenarioTests.Run_events_change_no_outcome` | a run with a port that always throws still ends `Committed`, and a run with a recording port publishes the nine events of the `slow` scenario in order, none of which holds the Claude token or the made-up GitHub token of the scenario |
