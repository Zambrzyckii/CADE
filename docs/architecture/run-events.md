# Run events

## Purpose

While an agent works, CADE turns what it does into run events, so that a live view can follow a run line by line. Each
event is redacted and then handed to the port `IRunEvents` in `src/Cade.Application/Ports/IRunEvents.cs`.
`KafkaRunEvents` in `src/Cade.Adapters.Kafka` sends the events to Kafka when `Cade:Kafka:BootstrapServers` names servers.
The setting is empty by default. Then the port is `NoRunEvents`, which does nothing, and no event leaves the worker.

`Publish` of the port takes one event and returns at once. It never throws and never waits for a network, and an event
it cannot send is dropped.

## How it works

`RunEventPublisher` in `src/Cade.Application/Runs/Events/RunEventPublisher.cs` is the only code that builds a run event
from what happens in a run. `RunEventCodec.TryRead` of the Kafka adapter only reads a written one back.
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

### The producer

`AddKafkaRunEvents` replaces the default of the port only for a valid list of servers. `KafkaRunEvents` holds one
producer of `Confluent.Kafka` for the life of the process, and building it waits for no broker. `Publish` hands the event
to the queue of the producer and returns. Every message goes to the topic `cade.run-events` of `RunEventTopic`, with the
run id as its key. It carries the header `traceparent` when the event has one.

| Setting of the producer | Value |
|---|---|
| `QueueBufferingMaxKbytes` | 4096, so a broker that is away costs a bounded amount of memory |
| `QueueBufferingMaxMessages` | 10000 |
| `MessageTimeoutMs` | 30000, after which a message that was not delivered is given up |
| `Acks` | `Leader` |

The lines and the errors of the client go to the log at the level `Debug`, so they do not show at the default level.

### The wire format

The value of a message is one JSON object in UTF-8, written by `RunEventCodec`. There are five types, and the start has
two forms, one for a task and one for a job.

```json
{"v":1,"type":"run-started","run":"fix-readme-20261224101500","seq":1,"at":"2026-12-24T10:15:00.120+00:00","kind":"implement","model":"claude-sonnet-5-6","task":"fix-readme","attempt":1}
{"v":1,"type":"run-started","run":"playground-sweep-20261224-20261224010003-sweep-1","seq":1,"at":"2026-12-24T01:00:03.000+00:00","kind":"sweep","model":"claude-sonnet-5-6","job":17}
{"v":1,"type":"agent-said","run":"fix-readme-20261224101500","seq":2,"at":"2026-12-24T10:15:04.000+00:00","text":"I read the readme first."}
{"v":1,"type":"tool-called","run":"fix-readme-20261224101500","seq":3,"at":"2026-12-24T10:15:09.000+00:00","call":"toolu_01","tool":"Bash","detail":"dotnet test"}
{"v":1,"type":"tool-returned","run":"fix-readme-20261224101500","seq":4,"at":"2026-12-24T10:15:14.000+00:00","call":"toolu_01","failed":false}
{"v":1,"type":"run-finished","run":"fix-readme-20261224101500","seq":5,"at":"2026-12-24T10:15:41.000+00:00","outcome":"committed","durationMs":41000,"turns":7,"costUsd":0.42}
```

`v` is the version of the format and `seq` the number of the event. `kind` and `outcome` are the words of `RunKindNames`
and `RunOutcomeNames`. A time has milliseconds and an offset, and `durationMs` is in whole milliseconds. `turns` and
`costUsd` are left out when unknown.

`RunEventCodec.TryRead` gives false for a version or a type it does not know, for a word of a kind or an outcome it does
not know, and for a value that is no such JSON. It takes the trace parent from its caller, because the value holds none.

### The broker

`deploy/compose.yaml` defines `cade-kafka`, one Kafka broker in KRaft mode from the image `apache/kafka:4.4.0`. One
process is both the broker and the controller. It sits in the compose profile `view`, so `docker compose up` starts it
only when the profile or the service is named, and CADE runs the same without it.
[Setup](../operations/setup.md#the-run-event-broker) has the commands.

| Item | Value |
|---|---|
| Address | `127.0.0.1:9092`, without authentication or encryption |
| Topic | `cade.run-events` with one partition. The broker creates it on its first use |
| Retention | 168 hours |
| Memory | a limit of 1 GiB for the container, with a Java heap of 256 to 512 MiB |
| Data | the volume `cade-kafka-data` at `/var/lib/kafka/data` |
| Network | `cade-events`, which no sandbox joins |
| Labels | `cade.role` is `events`, `events-network` and `events-data` for the container, the network and the volume |
| Restart policy | `unless-stopped` |
| Health check | `nc -z 127.0.0.1 9092` in the container every 5 seconds, up to 24 tries |

The health check only opens the port. A check with a tool of Kafka would start a Java process, whose memory counts
against the limit. Any program on the PC can read and write the topic. `scripts/check-egress.sh` checks that a sandbox
has no route to the broker, see [Egress proxy](egress-proxy.md#tests).

The broker removes old messages one segment file at a time, and a file goes only when its newest message is older than
168 hours. A message is therefore kept for at least that long and can stay for longer.

The volume holds the topic, so a removed container loses no event. Removing the volume loses every event that the broker
held. Tasks and runs in Postgres are not affected, and the next event creates the topic again. The image also declares
the volumes `/etc/kafka/secrets` and `/mnt/shared/config`, which CADE does not use. Docker creates two anonymous volumes
for them with each new container, and removing the container leaves them behind.

A tool of Kafka that runs through `docker exec` is a second Java process inside the limit of 1 GiB, and it inherits the
heap settings of the broker. Give it a small heap, as in this command that lists the topics.

```bash
docker exec -e KAFKA_HEAP_OPTS=-Xmx128m cade-kafka /opt/kafka/bin/kafka-topics.sh --bootstrap-server localhost:9092 --list
```

## Configuration

| Key | Default | Meaning |
|---|---|---|
| `Cade:Kafka:BootstrapServers` | empty | The brokers that the producer connects to first, a list of `host:port` entries with commas, such as `127.0.0.1:9092`. Empty turns the publishing off |

The environment variable is `Cade__Kafka__BootstrapServers`. A value that is not empty must be such a list. Each entry has
a host and a port from 1 to 65535, without a scheme or a space. An IPv6 address stands in brackets. The command otherwise
prints `Cade:Kafka:BootstrapServers must be empty or a list of host:port entries with commas.` and exits with code 3.

## Failure modes

No failure here changes the outcome of a run, because no method of `RunEventPublisher` lets an exception out.

| Situation | What happens |
|---|---|
| The port throws | The event is dropped. The next event is published as usual |
| `redact` throws, for example `RegexMatchTimeoutException` | The event is dropped and the publisher calls `redact` no more. Every later event of the run but `Finished` takes its number and is dropped, so a pattern that times out holds the output of the agent once and not on every line |
| The first failure of a run | It is logged once as the warning `Run event {Sequence} of run {Run} was dropped after {Failure}`, where `Failure` is the type name of the exception. The exception and its message are not logged, because they can hold the text |
| The logger throws | The exception is ignored |

The producer drops events too, and `Publish` of `KafkaRunEvents` never throws and never waits.

| Situation | What happens |
|---|---|
| No broker answers | The events wait in the queue of the producer, within its limits |
| The queue is full | `Produce` throws and the event is dropped |
| A message is not delivered in 30 seconds, or the broker refuses it | The delivery report holds an error and the event is dropped |
| Anything else fails in `Publish` | The event is dropped |
| The first drop of a run | It is logged once as the warning `A run event of run {Run} was not sent to Kafka after {Failure}. Later ones of the run are not logged`, where `Failure` is the error code of the client or the type name of the exception. The content of an event and the message of an exception are never logged |
| A drop of a run that was logged before | Nothing is logged. The producer remembers the newest 256 runs it logged, so a late delivery report logs nothing twice |
| The process stops | The producer sends what is queued for at most two seconds and is then disposed. An event still queued after that is lost. A producer that does not close cleanly is logged as the warning `The Kafka producer did not close cleanly after {Failure}`, where `Failure` is the type name of the exception |
| The library of the client does not load | This can happen only when servers are named. `cade worker` stops at its start, because the producer is built when the port is resolved, and the loops of the worker resolve it through `RunService` as the host starts. `enqueue` and `retry` resolve no `RunService` |

## Tests

`RecordingRunEvents` in `tests/Cade.Tests/Support/` is the port of the tests of the core. No test here needs Docker or a
broker.

| Test | What it proves |
|---|---|
| `RunEventPublisherTests.A_secret_is_gone_before_the_cut` | no eight characters of a token are left in a text, a tool name, a call id or a detail, also when the token lies across the limit of the cut |
| `RunEventPublisherTests.A_failure_drops_the_event_and_keeps_its_number` | a failing redaction and a failing port drop the event without an exception. After a failing port the later events are published, and after a failing redaction only `Finished` is, with `redact` not called again. Each case logs one warning, which holds neither the text of an event nor the message of the exception |
| `RunScenarioTests.Run_events_change_no_outcome` | a run with a port that always throws still ends `Committed`, and a run with a recording port publishes the nine events of the `slow` scenario in order, none of which holds the Claude token or the made-up GitHub token of the scenario |
| `KafkaModuleTests.Publishing_is_registered_only_with_servers` | the port is `KafkaRunEvents` with servers and `NoRunEvents` with an empty value |
| `KafkaModuleTests.A_broker_that_is_away_holds_no_caller` | with no broker at the address, 20000 events are published without an exception in less than two seconds, and the disposal takes less than five. The full queue is logged in one warning, which does not hold the text of an event |
| `RunEventCodecTests.Every_content_survives_the_wire` | each content is written as its line of the wire format and read back, and the line reads as the same event. A finish without turns and cost leaves both out |
| `RunEventCodecTests.A_reader_skips_what_it_does_not_know` | a later version, an unknown type, an unknown outcome, a value that is no JSON, an invalid run id, a duration that does not fit and a lone surrogate are not read |
