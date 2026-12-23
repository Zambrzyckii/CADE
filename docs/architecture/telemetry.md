# Telemetry

## Purpose

CADE describes its work as spans and as two metrics, so that one task attempt or one night can be read as a timeline and
each run has a duration and a cost. `Cade.Application` creates both through `System.Diagnostics`, which is part of .NET,
so it needs no package for them. `Cade.Adapters.OpenTelemetry` exports both over OTLP when
`Cade:Telemetry:OtlpEndpoint` is set, see [Configuration](#configuration). It is empty by default. Then nothing in CADE
listens, `StartActivity` returns null, no span exists and no measurement is kept.

## How it works

`Spans` in `src/Cade.Application/Telemetry/Spans.cs` is the only code that starts a span or sets an attribute.
`RunMetrics` in `src/Cade.Application/Telemetry/RunMetrics.cs` holds the two instruments. The `ActivitySource` and the
`Meter` are both named `Cade`, as `Spans.SourceName` and `RunMetrics.MeterName`.

### Spans

One trace is one attempt of a task, or one night of one repository, with the deliveries of the actions it wrote. An
action that was written while no span was current gets a trace of its own, see
[The delivery belongs to the attempt](#the-delivery-belongs-to-the-attempt).

```mermaid
flowchart TD
    AT["attempt"] --> ST["stage, one for each round of the task pipeline"]
    ST --> RUN["run, one for each call of RunService"]
    NI["night"] --> RUN
    RUN --> SP["step, one for each run step"]
    SP --> EV["the events environment-ready and first-output on the agent step"]
    ST -. "through the outbox row" .-> DE["delivery, one for each try of an action"]
    NI -. "through the outbox row" .-> DE
```

A span lies under the span that is current when it starts. A `delivery` span is the exception. It continues the trace
stored with its action when that value can be read, and else starts a trace of its own. A stage that starts no run has no
`run` span under it. A verifier run of the verification ladder does not go through `RunService`, so it has no span of its
own and its time shows in the stage `verifying`.

| Span | Covers | Attributes at the start | Attributes at the end | Marked failed when |
|---|---|---|---|---|
| `attempt` | `TaskPipeline.RunAsync`, started by `QueueWorker` | `cade.task.id`, `cade.task.attempt`, `cade.repository` | `cade.task.state`, the state the task was left in or `lease_lost` | the lease was lost, or an exception leaves the pipeline |
| `stage <state name>` | `ITaskStage.RunAsync` and the write of its result, in `TaskPipeline` | `cade.task.state` | `cade.task.next_state` | an exception leaves the stage or the write |
| `run <kind name>` | `RunService.RunAsync` once `RunKindDefinition.For` has found the definition of the run, the preparation included | `cade.run.kind` | `cade.run.id`, `cade.run.outcome`, `cade.run.model`, `cade.run.turns`, `cade.run.tool_calls`, `cade.run.cost_usd` | the outcome is neither a success (`RunOutcomes.IsSuccess`) nor `cancelled`, the prompt was oversized, or an exception leaves `RunService` after the span started |
| `step <type name>` | `IRunStep.RunAsync`, in `RunPipeline` | `cade.step` | `cade.run.outcome` when the step ended the run | an exception leaves the step |
| `night` | `NightLoop` from the opened job to its written end | `cade.night`, `cade.repository` | `cade.night.outcome` | the outcome is `failed` or `preflight_failed`, or an exception leaves the night |
| `delivery <type name>` | `OutboxDispatcher.DispatchOnceAsync` from the claimed action to the end of the call | `cade.delivery.type`, `cade.delivery.id`, `cade.delivery.try`, and for the action of a task `cade.task.key` and `cade.task.attempt` | `cade.delivery.result`, one of `done`, `retry` and `failed` | the result is `retry` or `failed`, or an exception leaves the delivery after the span started |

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

### The delivery belongs to the attempt

The outbox dispatcher runs in its own loop, so no span of the attempt is current when it runs an action. The link goes
through the database. Each insert into `outbox_actions`, in `TaskSql` and in `PostgresOutboxStore`, stores
`Spans.CurrentTraceParent` in the column `traceparent`. That is the id of the current span in the W3C format, or null
when no span is current. `Spans.StartDelivery` reads the stored value with `ActivityContext.TryParse` and starts the
span with it as the parent.

| The action is written by | Its delivery lies |
|---|---|
| a transition of a stage in `TaskPipeline` | in the trace of the attempt, under that `stage` span |
| the filing of a finding in a night | in the trace of the night, under `night` |
| the issue intake, an owner command, a label repair, a failure report, the merge observer or an external review round | in a trace of its own |

A value that is null or cannot be read gives the delivery a trace of its own, and the action runs as it would with any
other value. The column has no `check` constraint, so no value refuses the insert of an action. The dispatcher uses the
column for the span only. Without an endpoint no span is current, so the column stays null.

`cade.delivery.id` is the `id` of the action's row in `outbox_actions`. Every delivery span has it, so a trace leads to
the row. Its `last_error` holds the error of the last try that was recorded and is null once the action is done. The
reason of an exception that left the delivery and marked it failed is in the worker log only. `cade.delivery.try` is the
number of the try, starting at 1. Each try has a span of its own, so the retries of an action with a stored value show
in one trace. `cade.task.key` is the number of the task in the database, while `cade.task.id` of an `attempt` span is
its slug. The action of an issue or of a finding has no task, so its span has neither `cade.task.key` nor
`cade.task.attempt`.

The result is set after `IOutboxClaim.CompleteAsync` or `IOutboxClaim.FailAsync` returned. When that call ends with an
exception instead, such as when the database fails during the write, the span has no `cade.delivery.result` and is marked
failed. A stop of the worker ends the delivery with an `OperationCanceledException`, which leaves the span without a result
and does not mark it failed. An action whose payload cannot be read is failed inside `PostgresOutboxStore`, so it has no
span.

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

An attribute holds an id, a name of a state, a kind, an outcome, a result, a step or a model, a repository, a date or a
number. It never holds a title, a prompt, a comment, a path or the text of an exception. `Spans` takes ids, enums,
numbers, the run step, the agent profile, the outbox action and the result records, and reads no free text from them. It
never reads the payload of an action. The stored `traceparent` only sets the parent of a span and is no attribute. A
failed span has the status `Error` and no description. The reason stays where CADE already writes it, such as
`tasks.status_reason`, `runs.error`, `jobs.reason`, `outbox_actions.last_error` or the log, and the ids in the trace
lead there. For a delivery this holds only in part, see
[The delivery belongs to the attempt](#the-delivery-belongs-to-the-attempt).

With the export on, `HttpClient` adds a `traceparent` header to a request that `GitHubRepositoryHost` sends while a span
is current. The header holds a trace id and a span id and no secret, and CADE does not suppress it.

### The export

`Cade.Adapters.OpenTelemetry` is the only project under `src/` that declares an OpenTelemetry package. `Program.cs` calls
its `AddOpenTelemetryExport` for every command. With an endpoint the method registers one exporter for the spans of the
source `Cade` and one for the metrics of the meter `Cade`, both with OTLP over gRPC and the service name `cade-worker`.
It sends no instance id, so every process is the same source `cade-worker` in the dashboard, also after a restart. The
count of a metric starts again from zero with each process. Two workers that export to one dashboard cannot be told
apart.
The adapter implements no port, because `System.Diagnostics` already separates the core from the exporter.

OpenTelemetry puts its hosted service before the loops of the worker, so it listens before the first attempt after a
start. Spans are sent in batches on a thread of the SDK, so no run waits for the export.

### The dashboard

`deploy/compose.yaml` defines `cade-dashboard`, the Aspire dashboard from the image
`mcr.microsoft.com/aspire/dashboard:17.0.1`, which receives the export and shows it on a web page. It sits in the compose
profile `view`, so `docker compose up` starts it only when the profile or the service is named. CADE sends to it and reads
nothing from it, and works the same without it. [Setup](../operations/setup.md#the-telemetry-dashboard) has the commands.

| Item | Value |
|---|---|
| Page | `127.0.0.1:18888`, behind a login token that the log of the container prints |
| OTLP over gRPC | `127.0.0.1:4317`, which is port 18889 in the container, without authentication |
| Data | the volume `cade-dashboard-data` at `/home/app`. `ASPIRE_DASHBOARD_DATA_DIRECTORY` is `/home/app/dashboard-data` and `ASPIRE_DASHBOARD_PERSISTENCE_MODE` is `Resume` |
| Network | `cade-telemetry`, which no sandbox joins |
| Labels | `cade.role` is `telemetry`, `telemetry-network` and `telemetry-data` for the container, the network and the volume |
| Restart policy | `unless-stopped` |
| Memory limit | 512 MiB |

Both ports are published on the loopback address only. Any program on the PC can send telemetry to the OTLP port.
`scripts/check-egress.sh` checks that a sandbox has no route to the dashboard, see [Egress proxy](egress-proxy.md#tests).

By default the dashboard would send data about its own use to Microsoft. `ASPIRE_DASHBOARD_TELEMETRY_OPTOUT` is `true` in
`deploy/compose.yaml`, which switches that off.

## Configuration

| Key | Default | Meaning |
|---|---|---|
| `Cade:Telemetry:OtlpEndpoint` | empty | The address of the OTLP receiver over gRPC, an absolute `http` or `https` URL such as `http://127.0.0.1:4317`. Empty turns the export off |

The environment variable is `Cade__Telemetry__OtlpEndpoint`. All three commands register the export, so `enqueue` and
`retry` register it too when the variable is set for them.

## Failure modes

| Failure | What happens |
|---|---|
| The endpoint cannot be reached | The spans are lost. Nothing else changes, and the worker writes no log line |
| The endpoint accepts the connection and does not answer | The spans are lost and no run waits for it. The stop of the worker takes some seconds longer, 6.6 instead of 0.5 seconds in a trial |
| The value is not empty and not an absolute `http` or `https` URL, such as `127.0.0.1:4317` | The command prints `Cade:Telemetry:OtlpEndpoint must be empty or an absolute http or https URL.` and exits with code 3 |

The variables `OTEL_*` of the SDK also apply. The endpoint, the protocol, the timeout of the exporter and the service name
that CADE sets win over them.

## Tests

`OutboxDispatcherTests.Delivery_continues_a_readable_trace_and_survives_another` listens to the source `Cade`. It checks
that a delivery continues a readable stored trace, and that it still runs with a value that cannot be read. No other test reads
a span, and none reads a measurement. `TaskPipelineTests`, `RunScenarioTests`, `RunPipelineTests` and `AgentRunnerTests`
run the instrumented code and register no listener.

`OpenTelemetryModuleTests.Export_is_registered_only_with_an_endpoint` checks that the export is registered with an
endpoint and not without one. `OptionsValidationTests` has a row for an endpoint without a scheme. No test exports
anything. `scripts/check-egress.sh` probes the dashboard from a probe run network when the container `cade-dashboard`
exists.
