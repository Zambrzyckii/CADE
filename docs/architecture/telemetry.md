# Telemetry

## Purpose

CADE describes its work as spans and as two metrics, so that one task attempt or one night can be read as a timeline and
each run has a duration and a cost. `Cade.Application` creates both through `System.Diagnostics`, which is part of .NET,
so it needs no package for them. `Cade.Adapters.OpenTelemetry` exports both over OTLP when
`Cade:Telemetry:OtlpEndpoint` is set. It hands the finished spans to the port `ISpanStore` when
`Cade:Spans:RetentionDays` is above 0, and `Cade.Adapters.Postgres` keeps them in the table `spans`, see
[Where a span goes](#where-a-span-goes). The port `ISpanQueries` reads them back by trace, see
[Reading spans](#reading-spans). The endpoint is empty and the days are 0 by default. Then nothing in CADE listens,
`StartActivity` returns null, no span exists and no measurement is kept.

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
through the database. Each insert into `outbox_actions`, in `TaskSql`, in `PostgresOutboxStore` and in `ItemOutboxSql`, stores
`Spans.CurrentTraceParent` in the column `traceparent`. That is the id of the current span in the W3C format, or null
when no span is current. `Spans.StartDelivery` reads the stored value with `ActivityContext.TryParse` and starts the
span with it as the parent.

| The action is written by | Its delivery lies |
|---|---|
| a transition of a stage in `TaskPipeline` | in the trace of the attempt, under that `stage` span |
| the filing of a finding in a night | in the trace of the night, under `night` |
| the issue intake, an owner command, a label repair, a failure report, the merge observer or an external review round | in a trace of its own |
| the panel, for a command of the owner or an action on an item | in a trace of its own |

A request of the panel has a current activity that nobody records, and the worker would drop a delivery under it. So the
panel clears `Activity.Current` before it writes a command or an action of an item, and the column of that row is null.

A value that is null or cannot be read gives the delivery a trace of its own, and the action runs as it would with any
other value. The column has no `check` constraint, so no value refuses the insert of an action. The dispatcher uses the
column for the span only. Without an endpoint and with 0 kept days no span is current, so the column stays null.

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

With an endpoint or with kept days, `HttpClient` adds a `traceparent` header to a request that `GitHubRepositoryHost` or
`GitHubItemHost` sends while a span is current. The header holds a trace id and a span id and no secret, and CADE does not suppress it.

### The export

`Cade.Adapters.OpenTelemetry` is the only project under `src/` that declares an OpenTelemetry package. `Program.cs`
calls its `AddOpenTelemetryExport` for every command. With an endpoint the method registers one exporter for the spans
of the source `Cade` and one for the metrics of the meter `Cade`, both with OTLP over gRPC and the service name
`cade-worker`. The worker can send to any backend that receives OTLP over gRPC,
see [Setup](../operations/setup.md#telemetry). It sends no instance id, so every process is the same source
`cade-worker` in the backend, also after a restart. The count of a metric starts again from zero with each process. Two
workers that export to one backend cannot be told apart. With kept days the method also registers the exporter for the
store, and the metrics still need an endpoint. With no endpoint and 0 days it registers nothing of the SDK. The adapter
implements no port, because `System.Diagnostics` already separates the core from the exporters.

OpenTelemetry puts its hosted service before the loops of the worker, so it listens before the first attempt after a
start. Spans are sent in batches on a thread of the SDK, so no run waits for the export.

### Where a span goes

With `Cade:Spans:RetentionDays` above 0, `SpanStoreExporter` in
`src/Cade.Adapters.OpenTelemetry/SpanExport/SpanStoreExporter.cs` gets the ended spans of the source `Cade` from a batch
processor of the SDK. The processor queues at most 2048 spans and exports every 5 seconds, or sooner when 512 spans
wait. `SpanRecords.Of` turns each span into a `SpanRecord` of the core.

| Member | Content |
|---|---|
| `TraceId`, `SpanId`, `ParentSpanId` | the ids as lowercase hexadecimal text. `ParentSpanId` is null for a span without a parent |
| `Name` | the name of the span |
| `StartedAt`, `Duration` | when the span started, in UTC, and how long it took |
| `Failed` | true for a span with the status `Error` |
| `Texts`, `Numbers` | the attributes. A number is in `Numbers`, and every other value is in `Texts` as its invariant text |
| `Marks` | one `SpanMark` with a name and a time for each event of the span |

The port is `ISpanStore` in `src/Cade.Application/Ports/ISpanStore.cs`. `StoreAsync` takes one batch and throws when the
batch could not be written. The batch is then dropped and never sent again.

`PostgresSpanStore` in `src/Cade.Adapters.Postgres/Telemetry/PostgresSpanStore.cs` implements the port, and `AddPostgres`
registers it. One call of `StoreAsync` opens one connection and one transaction, and the token of the call covers the
opening of the connection and every statement.

1. With kept days above 0, the first batch of a UTC day and the first batch after a start delete the rows that started
   longer ago than the kept days. The day is that of the `TimeProvider` of the application, and the age of a row is
   counted from `now()` of Postgres.
2. One insert writes the whole batch. A row that already has the same trace id and span id is left alone.
3. The call commits, and only then does the day count as swept.

The columns of the table are in [Database](database.md#spans).

The exporter calls the store on a thread of the pool, so a store that blocks its caller does not hold the thread of the
SDK. The token of the call is cancelled after 3 seconds (`SpanStoreExporter.WriteLimit`), and the exporter waits for
the call at most 4 seconds (`SpanStoreExporter.LeaveAfter`).

A store that throws, or a wait that ran out, drops the batch and starts a pause of 30 seconds
(`SpanStoreExporter.PauseAfterFailure`). One warning names the number of spans of that batch and the type of the
failure, never its message. It reads
`<count> spans were not stored after <failure>. Later batches are dropped for a while without a log line`. A batch that
arrives inside the pause is dropped without a call to the store.

The exporter for the store is added before the one for OTLP. At a stop of the worker the SDK gives the exporters of
spans 5 seconds together, in the order they were added, so the store adds at most those 5 seconds to a stop. A write that
fails or runs out of time starts the pause, and the batches still queued are then dropped without another call. The whole
stop is in [What a stop waits for](worker.md#what-a-stop-waits-for).

These spans are lost without a log line.

- a span that meets a full queue of the SDK
- a batch inside a pause, because the warning counts only the batch that started the pause
- the spans still queued when those 5 seconds run out

### Reading spans

The port is `ISpanQueries` in `src/Cade.Application/Ports/Panel/ISpanQueries.cs`. `PostgresSpanQueries` in
`src/Cade.Adapters.Postgres/Panel/Timelines/PostgresSpanQueries.cs` implements it, and `AddPostgres` registers it. It
writes nothing. The panel calls it for the [timeline](panel.md#the-timeline) of an attempt and of a night.

`ListTracesAsync` takes a `SpanSearch`, which names ids of runs, at most one task and dates of nights. A span that
matches one of them picks its trace.

| The search names | A trace is picked by | Which is the |
|---|---|---|
| a run | a span with that id in `cade.run.id` | `run` span |
| the task | a span with its id in `cade.task.id` | `attempt` span |
| a night | a span with that date in `cade.night`, as `yyyy-MM-dd` | `night` span |

- The answer holds every stored span of each picked trace, ordered by `StartedAt` and then by span id.
- A trace that is picked in more than one way is in the answer once.
- A search that picks nothing gives an empty list, and so does one that names no run, no task and no night.
- The task picks the trace of every one of its attempts whose `attempt` span is stored.
- An `attempt` span is written only when its attempt ends, so a caller names the runs of the task too.
- Two repositories share a date, so a night picks the traces of both, and `cade.repository` of a `night` span tells
  them apart.
- A delivery that has a trace of its own is picked in none of the three ways.
- A row that cannot be read throws `StoredDataException`, see [Database](database.md#spans).

The names that a reader needs are in `src/Cade.Application/Panel/Timelines/`. `SpanKinds.TryOf` splits the name of a
span into its `SpanKind` and the word after it. It refuses a name of no kind, a `stage`, `run`, `step` or `delivery`
without a word, and an `attempt` or `night` with one. `SpanAttributes` holds the names of the attributes and of the two
events that a reader looks for. `Spans` writes the same names on its own, and `SpanKindsTests` keeps the two alike.

## Configuration

| Key | Default | Meaning |
|---|---|---|
| `Cade:Telemetry:OtlpEndpoint` | empty | The address of the OTLP receiver over gRPC, an absolute `http` or `https` URL such as `http://127.0.0.1:4317`. Empty turns the export off |
| `Cade:Spans:RetentionDays` | `0` | A whole number from 0 to 3650. Above 0 the finished spans are handed to `ISpanStore`, and the rows of `spans` that started longer ago than that many days are deleted with the first batch of a UTC day or after a start. 0 keeps no span and deletes no row that exists |

The environment variables are `Cade__Telemetry__OtlpEndpoint` and `Cade__Spans__RetentionDays`. All three commands
register the export, so `enqueue` and `retry` register it too when a variable is set for them.

## Failure modes

| Failure | What happens |
|---|---|
| The endpoint cannot be reached | The spans sent there are lost. Nothing else changes, and the worker writes no log line |
| The endpoint accepts the connection and does not answer | The spans sent there are lost and no run waits for it. The stop of the worker takes some seconds longer, 6.6 instead of 0.5 seconds in a trial |
| The value is not empty and not an absolute `http` or `https` URL, such as `127.0.0.1:4317` | The command prints `Cade:Telemetry:OtlpEndpoint must be empty or an absolute http or https URL.` and exits with code 3 |
| The store throws, or a write takes too long. It is cancelled after 3 seconds and left after 4 | The batch is dropped, one warning is written and the next 30 seconds of batches are dropped. No run, stage or delivery changes |
| A store blocks a call for good | That call keeps one thread of the pool, and each later try that blocks keeps one more |
| The queue of the SDK is full | Further spans are dropped without a log line |
| The worker stops while spans are still queued | The spans that the 5 seconds of the stop do not cover are lost without a log line |
| `Cade:Spans:RetentionDays` is below 0 or above 3650 | The command prints `Cade:Spans:RetentionDays must be from 0 to 3650.` and exits with code 3 |
| `Cade:Spans:RetentionDays` is empty or no whole number | The command says that `Cade:Spans` cannot be read and exits with code 3 |
| The delete of the old rows or the insert of a batch fails | The transaction rolls back, so the batch is lost and the day does not count as swept. The next batch that reaches the store tries the delete again |

The variables `OTEL_*` of the SDK also apply. The endpoint, the protocol, the timeout of the exporter and the service name
that CADE sets win over them.

## Tests

`OutboxDispatcherTests.Delivery_continues_a_readable_trace_and_survives_another` listens to the source `Cade`. It checks
that a delivery continues a readable stored trace, and that it still runs with a value that cannot be read.
`SpanStoreExporterTests` checks the record of a span, a store that throws, never answers or blocks, and the pause.
`RunScenarioTests.Spans_hold_no_token` checks that the records of the spans of two failing runs hold no made-up token,
and `RunScenarioTests.A_failing_span_store_changes_no_outcome` that a run ends the same with a store that throws.
`TaskPipelineTests`, `RunPipelineTests` and `AgentRunnerTests` run the instrumented code and register no listener. No
test reads a measurement.

`PostgresSpanStoreTests` checks that a batch becomes one row for each span and reads back as it was, that a span that
comes twice stays one row, and that old rows go with the first batch of a day and not with the next one of that day.
`WorkerHostTests.Worker_stores_the_spans_of_a_task` runs a task through the worker loops and finds the spans of its trace
in the table, and `WorkerHostTests.A_worker_with_the_store_off_writes_no_span` checks that a worker without the export
leaves the table empty.

`PostgresSpanQueriesTests.Every_trace_the_search_picks_is_read_whole` checks that a search by a task, by a run and by a
night reads each picked trace whole and by start, and that an empty search reads nothing.
`SpanKindsTests.Every_span_the_worker_starts_has_a_kind` checks that `SpanKinds.TryOf` tells the kind of a span from each
start method of `Spans`, that there are six such methods, and that those spans carry the names of `SpanAttributes`.

`OpenTelemetryModuleTests.The_sdk_is_registered_for_an_endpoint_or_a_store` checks that the SDK is registered with an
endpoint or with kept days, and the metrics only with an endpoint.
`OpenTelemetryModuleTests.A_stop_waits_no_longer_than_the_grace` checks that a stop returns with a store that never
answers. `OptionsValidationTests` has a row for an endpoint without a scheme and one for kept days below 0. No test
sends anything over OTLP.
