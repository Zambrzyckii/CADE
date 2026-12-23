# Telemetry

## Purpose

CADE describes its work as spans and as two metrics, so that one task attempt or one night can be read as a timeline and
each run has a duration and a cost. `Cade.Application` creates both through `System.Diagnostics`, which is part of .NET,
so it needs no package for them. Nothing in CADE listens to them yet. `StartActivity` returns null, no span exists and no
measurement is kept.

## How it works

`Spans` in `src/Cade.Application/Telemetry/Spans.cs` is the only code that starts a span or sets an attribute.
`RunMetrics` in `src/Cade.Application/Telemetry/RunMetrics.cs` holds the two instruments. The `ActivitySource` and the
`Meter` are both named `Cade`, as `Spans.SourceName` and `RunMetrics.MeterName`.

### Spans

One trace is one attempt of a task, or one night of one repository.

```mermaid
flowchart TD
    AT["attempt"] --> ST["stage, one for each round of the task pipeline"]
    ST --> RUN["run, one for each call of RunService"]
    NI["night"] --> RUN
    RUN --> SP["step, one for each run step"]
    SP --> EV["the events environment-ready and first-output on the agent step"]
```

A span lies under the span that is current when it starts. A stage that starts no run has no `run` span under it. A
verifier run of the verification ladder does not go through `RunService`, so it has no span of its own and its time
shows in the stage `verifying`.

| Span | Covers | Attributes at the start | Attributes at the end | Marked failed when |
|---|---|---|---|---|
| `attempt` | `TaskPipeline.RunAsync`, started by `QueueWorker` | `cade.task.id`, `cade.task.attempt`, `cade.repository` | `cade.task.state`, the state the task was left in or `lease_lost` | the lease was lost, or an exception leaves the pipeline |
| `stage <state name>` | `ITaskStage.RunAsync` and the write of its result, in `TaskPipeline` | `cade.task.state` | `cade.task.next_state` | an exception leaves the stage or the write |
| `run <kind name>` | `RunService.RunAsync` once `RunKindDefinition.For` has found the definition of the run, the preparation included | `cade.run.kind` | `cade.run.id`, `cade.run.outcome`, `cade.run.model`, `cade.run.turns`, `cade.run.tool_calls`, `cade.run.cost_usd` | the outcome is neither a success (`RunOutcomes.IsSuccess`) nor `cancelled`, the prompt was oversized, or an exception leaves `RunService` after the span started |
| `step <type name>` | `IRunStep.RunAsync`, in `RunPipeline` | `cade.step` | `cade.run.outcome` when the step ended the run | an exception leaves the step |
| `night` | `NightLoop` from the opened job to its written end | `cade.night`, `cade.repository` | `cade.night.outcome` | the outcome is `failed` or `preflight_failed`, or an exception leaves the night |

A span is marked failed when an exception leaves its work, except an `OperationCanceledException` while the token of that
work is cancelled. While the token is not cancelled, that exception marks the span too, as a timeout of the Docker client
does. The exception itself goes on unchanged.

A `run` span gets the attributes at the end from the report of the run. Without a report, such as after an oversized
prompt or a preparation that threw, it has `cade.run.kind` alone. `cade.run.model` is the model of the agent profile, not
the one the session reports. `cade.run.turns` is there only when the session reported its end, `cade.run.cost_usd` only
when that end holds a cost, and `cade.run.tool_calls` only when the run has an agent result. `cade.night` is the date of
the night as `yyyy-MM-dd`.

`AgentRunner` adds two events to the current span, which is the `RunAgentStep` or the `AnswerStep`. `environment-ready`
comes once the run network and the sidecars are ready, and `first-output` at the first line the sandbox prints on either
channel.

### Metrics

`RunService` records both instruments once for each run, after `RunFinalizer` returned. Both carry the tags
`cade.run.kind` and `cade.run.outcome`.

| Instrument | Unit | Value |
|---|---|---|
| `cade.run.duration` | `s` | the duration that the run record holds |
| `cade.run.cost` | `{USD}` | the cost the session reported, with the bucket boundaries 0.1, 0.25, 0.5, 1, 2, 3 and 5. Nothing is recorded when the cost is unknown |

A run without a report records nothing. A histogram also counts, so the number of runs for each outcome needs no third
instrument. Both are `Histogram<double>`, because the OpenTelemetry SDK never exports a `decimal` instrument.

### What never enters a span

An attribute holds an id, a name of a state, a kind, an outcome, a step or a model, a repository, a date or a number. It
never holds a title, a prompt, a comment, a path or the text of an exception. `Spans` takes ids, enums, numbers, the run step, the
agent profile and the result records, and reads no free text from them. A failed span has the status `Error` and no
description. The reason stays where CADE already writes it, such as `tasks.status_reason`, `runs.error`, `jobs.reason` or
the log, and the ids in the trace lead there.

## Tests

No test reads a span or a measurement. `TaskPipelineTests`, `RunScenarioTests`, `RunPipelineTests` and
`AgentRunnerTests` run the instrumented code with no listener.
