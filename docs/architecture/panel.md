# Panel

## Purpose

The panel is where the owner sees what CADE does. It only reads. `Cade.Panel` in `src/Cade.Panel` is its application, a
second process beside the worker that listens on the loopback address only. It guards itself against foreign pages in
the browser of the owner, reads the run events into memory and answers `/api/health`. CADE also holds its read side,
which is the port `IPanelQueries` in `src/Cade.Application/Ports/IPanelQueries.cs`, the rows that the port returns, the
queries in Postgres behind it and the rule that says which run is live. No route serves them yet, and there is no client
yet.

## How it works

### The host

`PanelHost.Build` in `src/Cade.Panel/Hosting/PanelHost.cs` builds the whole application from
`WebApplication.CreateEmptyBuilder`, with the folder of the executable as the content root. `Program.cs` calls it,
validates the options of every section, resolves `IPanelQueries` once, which builds the data source and reads
`postgres.env`, and runs. A start that fails on something the owner can fix prints its message alone and exits with 3,
the code of the worker for it. The host filters the category `Microsoft.Extensions.Hosting.Internal.Host` below
`Critical`, because the host would log such a start with its stack first. Run the panel from the root of the repository
with `dotnet run --project src/Cade.Panel`.

Kestrel listens on `IPAddress.Loopback` with the port of `Cade:Panel:Port` and on nothing else. The host sets
`PreferHostingUrls(false)`, because the settings `urls` and `preferHostingUrls` together would otherwise replace that
address. A `Kestrel` section of the settings is not read.

`AddPanel` in `src/Cade.Panel/Hosting/PanelServiceCollectionExtensions.cs` calls `AddCadePanel`, `AddFileStorage`,
`AddPostgres` and `AddKafkaRunEventSource`, in this order, and registers `FailureText` and `RunEventReaderService`.
The host also adds
routing and SignalR, which has no hub yet. The panel never resolves the store of `secrets.env`, so it starts without
that file. It writes nothing to Postgres and applies no migration.

`RunEventReaderService` in `src/Cade.Panel/Hosting/RunEventReaderService.cs` appends every event of
`IRunEventSource.ReadAllAsync` to the `RunEventLog`, see [Run events](run-events.md#reading-the-stream). Nothing reads
the log yet.

### A request

Each request passes these parts in this order. The first four and `IndexPage` are in `src/Cade.Panel/Security/`.

| Part | What it does |
|---|---|
| `ContentSecurityPolicy` | Sets the headers below on every answer, also on a refused one |
| `FailureAnswer` | Catches what the later parts throw, see [A request that fails](#a-request-that-fails) |
| `LoopbackHostCheck` | Answers 403 unless the host of the `Host` header is `127.0.0.1`, `localhost` or `[::1]`, in any case of letters, with a port or without one |
| `SameOriginCheck` | Answers 403 unless the `Origin` header equals `http://` followed by the `Host` header, for a path under `/hub` and for every method but `GET`, `HEAD` and `OPTIONS` |
| Static files | The files of the client folder, but no file with the name `index.html` |
| Routes | `GET /api/health` answers 200 with the text `ok` |
| `IndexPage` | Answers every other `GET` whose path is under neither `/api` nor `/hub` with `index.html` |

The host check takes any port, because the owner can reach the panel through a tunnel on another local port. It stops a
foreign domain that is pointed at `127.0.0.1`. The origin check is needed because the rules of CORS do not cover a
WebSocket. It matches the path without regard to case, as the routing does.

The policy is one header line.

```text
default-src 'none'; script-src 'self'; style-src 'self' 'nonce-<nonce>'; img-src 'self'; font-src 'self';
connect-src 'self' ws://<the Host header of the request>; base-uri 'self'; form-action 'none'; frame-ancestors 'none'
```

The nonce is 16 random bytes in base64 and is new for each response. The part with `ws://` is written only for a `Host`
header that passes the host check, so no foreign text enters the header. Every answer also carries
`X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` and `X-Frame-Options: DENY`.

`IndexPage` reads `index.html` for every request, replaces each `CADE_NONCE` in it with the nonce of the response and
sends it with `Cache-Control: no-store`. A path of a file that the client folder does not hold gets the same page.

### A request that fails

Nothing may leave the pipeline as an exception, because Kestrel would log it as it is and answer with a bare 500 without
the headers above. `FailureAnswer` logs the exception through `FailureText`. When the answer has not started, it drops
what the later parts set, puts the headers of the policy back with the same nonce and answers 500 with one line of text.
When the answer has started, the status is gone already, so it closes the connection and the browser sees an answer that
is not whole. An `OperationCanceledException` or an `IOException` of a request that the browser has ended is no failure
and is not logged.

`FailureText` in `src/Cade.Panel/Security/FailureText.cs` is the one way from an exception of the panel to a logged
text. It reads the secrets of Postgres with `TryRead` and returns the redacted message. When they cannot be loaded, or
the redaction throws, such as on a timeout of a pattern, it returns the type name of the exception. It never throws.
`RunEventReaderService` uses it too.

### The client folder

The client folder is the one of `Cade:Panel:ClientRoot`, or `wwwroot` next to the executable. The project excludes
`Client/` from its default items, so no glob of the build reaches what will be there. A target of
`src/Cade.Panel/Cade.Panel.csproj` runs inside `dotnet publish` only, and only when `Client/package.json` exists. It
calls `npm ci` and `npm run build` in `Client/` and publishes the files under `Client/dist/cade-panel/browser` as
`wwwroot`. `dotnet build` and `dotnet test` never start npm.

### The read side

`PostgresPanelQueries` in `src/Cade.Adapters.Postgres/Panel/` implements the port, and `AddPostgres` registers it. It
writes nothing and takes no lock on a row. It is apart from the task queue and the ledgers, so a change of a page cannot
change a rule of the queue. The rows are records in `src/Cade.Application/Panel/` and hold domain types.

A read that needs more than one statement and compares their results runs them in one `REPEATABLE READ` transaction, so
all of them see the database as it was at one moment. That is so for the nights, for what waits and for one task. The
evidence of a failed task is read after that transaction has ended.

### The lists

| Method | What it returns | Read from |
|---|---|---|
| `ListActiveAsync` | the tasks in `queued`, in a leased state or in `delivering`, the one that entered its state first comes first | `tasks` and `issues` |
| `ListWaitingAsync` | everything that waits for the owner, the longest wait first, see [What waits for the owner](#what-waits-for-the-owner) | `tasks`, `issues`, `runs`, `decisions` and `findings` |
| `ListRunsAsync` | the runs that started at or after a time, the newest first | `runs`, with `tasks`, `issues` and `jobs` |
| `ListNightsAsync` | the jobs of the newest nights, one for each repository of a night, the newest night first, each with its runs and findings, the oldest first | `jobs`, `runs`, `findings` and `issues` |
| `ListTasksAsync` | the tasks that changed last, the last change first | `tasks`, `issues`, `runs` and `decisions` |
| `FindTaskAsync` | one task with its text and every run of it, the oldest first, or null | the same |
| `FindRunAsync` | one run, or null while it works, because its row is written when it ends | `runs`, with `tasks`, `issues` and `jobs` |
| `EndedAmongAsync` | those of the given runs that have a row | `runs` |

`ListTasksAsync` and `ListNightsAsync` send the same number of statements however many rows they return.
`ListWaitingAsync` sends one more for each task in `needs_human`, through `IRunEvidenceStore.ReadAttemptAsync`.

- `ActiveTaskRow.HasLiveLease` is true while `lease_expires_at` is after the `now()` of the database.
- `TaskRow` counts the runs of its task and adds up the costs that are known. It also tells the kind of the newest run,
  whether the checks of that run failed, the decision of its verdict and whether the task has an open split.
- `RunRow` takes the report of the checks, the verdict, the question and whether there is a split from `runs.result`, see
  [Result document](database.md#result-document). `RunEvidenceCodec` reads the report and the verdict.
- The repository of the run of a task comes from `tasks.repo` and the one of a job from `jobs.repo`.
- `NightRow.IsWindowOver` is true once the end of the window plus the given time limit of a run has passed, by the clock
  of the database. `ListNightsAsync` counts nights by their date, so two repositories of one night count once.
- `NightFinding.DuplicateOfIssue` is the issue that a duplicate repeats. A duplicate of another finding gives the issue
  of that finding, or the issue that the other finding repeats. It is empty when neither is there. A chain of more
  duplicates is not followed.

### What waits for the owner

`WaitingItem` in `src/Cade.Application/Panel/WaitingItem.cs` has six cases, and a task stands in the list at most once.
The state of a task picks the case. `Merge` also needs an open pull request, and an open `approve_split` decision
separates `Split` from `HeldChange`.

| Case | Listed when | It carries |
|---|---|---|
| `Question` | the task is in `awaiting_answer` | the task, and the question of the newest run of the current attempt that holds one, with its time and the kind of that run |
| `Failure` | the task is in `needs_human` | the task, and the failed rungs and the reasons of the reviewer of the current attempt, read with `IRunEvidenceStore.ReadAttemptAsync` |
| `Merge` | the task is `delivered` and its pull request is open | the task, and of its open `merge` decision the category, the proposal, its time and the reasons of the verdict of its run |
| `Split` | the task is in `awaiting_decision` and has an open `approve_split` decision | the task and the children of the split in the payload of that decision |
| `HeldChange` | the task is in `awaiting_decision` and has no such decision | the task |
| `Finding` | a finding has an open `file_finding` decision | the finding with its repository, the reason of the triage, and its issue once the outbox has created it |

A task carries its state reason. A task without a stored question and a task without a merge decision are still listed. A
task has been waiting since `state_since` and a finding since the `proposed_at` of its decision. An open decision of a
task in another state is not listed, because a closed issue leaves such a row behind.

### Which run is live

The run events of [Run events](run-events.md#reading-the-stream) can be incomplete, and an event can be lost. So Postgres
decides what is live, and an event alone makes nothing live. `LiveRuns.Of` in `src/Cade.Application/Panel/LiveRuns.cs`
takes one run of the log, all runs of the log, the runs that have a row, the active tasks and the nights. It answers with
a `RunLiveness`. The first rule that fits decides.

1. A run that has a row is `Ended`.
2. A run whose start the log does not hold is `Interrupted`.
3. A run of a task is `Live` when the task is active in a leased state with a live lease, its attempt is the attempt of
   the start, and no other run of the log for the same task and attempt started later. Otherwise it is `Interrupted`.
4. A run of a job is `Live` when the nights hold the job without an outcome and its `IsWindowOver` is false, so it stays
   live until the end of the window plus the time limit of a run. Otherwise it is `Interrupted`.

A working worker renews the lease of its task, so an expired lease means that nobody works on the task. A worker that
died leaves the task in a leased state, and only the time of the lease tells.

## Configuration

The panel reads `panelsettings.json` next to the executable and then the environment, so a `Cade__...` variable wins
over the file. The command line is read before the file, so it overrides no key that the file holds. A value that
`PanelHost.Build` is given wins over all of them, which only the tests use.

| Key | Default | Meaning |
|---|---|---|
| `Cade:Panel:Port` | `18080` | The port on the loopback address, from 1024 to 65535 |
| `Cade:Panel:NightRunLimitSeconds` | `1800` | The longest time limit of a run of the night, above 0. A test compares it with the timeouts of the worker. Nothing uses it yet |
| `Cade:Panel:ClientRoot` | empty | The folder of the built client. Empty means `wwwroot` next to the executable, and a relative path starts there too |

The panel also reads `Cade:Postgres:ConnectionString`, `Cade:Kafka:BootstrapServers`, the three keys of `Cade:Storage`
and the section `Logging`, which mean what they mean for the worker, see
[Configuration](../operations/configuration.md#settings). Of the storage it needs only the database password file.
`SharedValuesTests` keeps the connection string equal to the one of the worker and the port equal to `PANEL_PORT` of
`deploy/cade.env`.

## Failure modes

| Situation | What happens |
|---|---|
| A value breaks its rule, in `Cade:Panel` or in another section that the panel reads | The panel prints one line for each such section and exits with code 3 |
| `panelsettings.json` is no JSON or cannot be read, or `postgres.env` is missing or cannot be used | The panel prints the message alone and exits with code 3 |
| The port is taken | The panel prints the message of Kestrel, which says that the address is already in use, and exits with code 3 |
| The database is away | The panel starts, and `/api/health` still answers `ok`, because neither asks the database |
| The reading of the run events ends with an exception | `RunEventReaderService` logs what `FailureText` returns and reads again after five seconds |
| A request throws, such as one for a file of the client folder that cannot be read | 500 with the headers of the panel, or a closed connection when the answer has started, see [A request that fails](#a-request-that-fails) |
| No broker is named or none answers | The log stays without new events, see [Run events](run-events.md#failure-modes) |
| The client folder holds no `index.html` | A page request answers 503 with a line that names `dotnet publish` |
| The client folder does not exist at the start | Its files are not served until a restart, also when it is built later. A page request then gets the new `index.html`, and a request for one of its files gets that page too, so the browser shows nothing |
| Kestrel refuses a request itself, such as one without a `Host` header in HTTP/1.1 or with user info in it | It answers 400 without the headers of the panel |

A stored word that the code does not know, a time or a document that cannot be read and a value that its type refuses
throw `StoredDataException` with the table and the key of the row. The whole list fails, not only that row.

A payload of an open split that cannot be read is reported as the table `runs` with the id of the plan run, not as the
row of the decision, because the payload is the split that the run recorded.

## Tests

| Test | What it proves |
|---|---|
| `LiveRunsTests.Postgres_decides_what_is_live` | each of the four rules and each part of a match, with rows built by hand and no database |
| `PanelHostTests.A_foreign_host_is_refused` | `127.0.0.1` and `localhost` get 200, and a foreign host and a host that only starts with `127.0.0.1` get 403 |
| `PanelHostTests.The_hub_and_a_write_need_the_own_origin` | a path under `/hub` in any case and a `POST` get 403 without the own origin, a `GET` outside the hub needs none, and the own origin is not refused |
| `PanelHostTests.Every_answer_carries_the_policy` | the health answer, the page, a script, two refused requests and a failed one carry the headers, and the policy holds no `unsafe`. The page holds the nonce of its own header and never the placeholder, also under `/index.html`, a foreign host gets no script, and the failed request gets 500 with its one line |
| `PanelCompositionTests.The_panel_starts_without_the_secrets_file` | the panel starts and answers with `Cade:Storage:SecretsFile` on a path that does not exist |
| `PostgresPanelQueriesTests.Everything_that_waits_is_listed_once` | one task or finding of each case is listed once and in the order of its wait, and tasks in the other states, a merged task, a closed task with an open split and a decided filing are not. A held change with an open `merge` decision is not a split, and a question comes from the current attempt |

The tests of the host start a panel through `PanelFixture` in `tests/Cade.Tests/Support/` on a free port with a trial
database, so they need `cade-postgres` and carry the Postgres trait. The fixture passes `urls` and `preferHostingUrls`
that would move the listener, so every test depends on `PreferHostingUrls(false)`. No test covers an answer that has
started or a request that the browser ends, which would need a route made for the test.
