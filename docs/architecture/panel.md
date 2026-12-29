# Panel

## Purpose

The panel is where the owner sees what CADE does. It also takes four writes of his, which are a command for a task and a
stop, see [Commands and the stop](#commands-and-the-stop), an action of an issue or a pull request, see
[Actions of an item](#actions-of-an-item), and a change of the settings of the agent roles, which is stored as rows of
`role_settings`, see [The save of the settings](#the-save-of-the-settings). `Cade.Panel` in `src/Cade.Panel` is its
application, a second process beside the worker that listens on the loopback address only. It guards itself against
foreign pages in the browser of the owner, reads the run events into memory and serves a JSON API and a SignalR hub.
Behind what it shows is the read side
of CADE, which is the port `IPanelQueries` in `src/Cade.Application/Ports/Panel/IPanelQueries.cs` and the ports
`ISpanQueries`, `IStatisticsQueries`, `ICommandQueries` and `IRepositoryCopyQueries` beside it, what the five return,
the queries in Postgres behind them and the rule that says which run is live. The document of an agent and its pictures
are files of a run, which the panel reads through the port `IAgentDocumentStore`. The settings of the agent roles go
through the port `IRoleSettingsStore`, see [The route of the settings](#the-route-of-the-settings). Its client is an
Angular application in `src/Cade.Panel/Client`.
Its pages [Now](#the-page-now), [Decisions](#the-page-decisions), [Agents](#the-page-agents), [Night](#the-page-night),
[Tasks](#the-page-tasks), [Repositories](#the-page-repositories) and [Statistics](#the-page-statistics) show what happens,
what waits and how it went. The owner opens [a task](#the-page-of-a-task) and [a run](#the-page-of-a-run) from the first
five, and a task also from Repositories. The gear of the top bar opens [Settings](#the-page-settings), where the owner
reads and changes the settings of the agent roles.

## How it works

### The host

`PanelHost.Build` in `src/Cade.Panel/Hosting/PanelHost.cs` builds the whole application from
`WebApplication.CreateEmptyBuilder`, with the folder of the executable as the content root. `Program.cs` calls it, then
`PanelHost.CheckStart`, and runs the host. `CheckStart` validates the options of every section and resolves
`IPanelQueries` once, which builds the data source and reads `postgres.env`. A start that fails on something the owner
can fix prints its message alone and exits with 3, which is `PanelHost.StartFailed` and the code of the worker for it.
The host filters the category `Microsoft.Extensions.Hosting.Internal.Host` below `Critical`, because the host would log
such a start with its stack first. Run the panel from the root of the repository with
`dotnet run --project src/Cade.Panel`.

Kestrel listens on `IPAddress.Loopback` with the port of `Cade:Panel:Port` and on nothing else. The host sets
`PreferHostingUrls(false)`, because the settings `urls` and `preferHostingUrls` together would otherwise replace that
address. A `Kestrel` section of the settings is not read.

`AddPanel` in `src/Cade.Panel/Hosting/PanelServiceCollectionExtensions.cs` calls `AddCadePanel`, `AddFileStorage`,
`AddPostgres` and `AddKafkaRunEventSource`, in this order, and registers `FailureText` and `RunEventReaderService`.
The host also adds
routing and SignalR, and maps the routes of the [API](#the-api) and the [hub](#the-hub). The panel never resolves the store
of `secrets.env`, so it starts without that file. It holds no token and never calls GitHub, so it changes GitHub only
through an outbox action that the worker carries out. It writes to Postgres in four places alone, which are a command and
a stop on the two routes of [Commands and the stop](#commands-and-the-stop), an action on an item on the route of
[Actions of an item](#actions-of-an-item) and the rows of `role_settings` on the route of
[The save of the settings](#the-save-of-the-settings). It applies no migration. `AddPanel` also sets
`ThrowOnBadRequest` of `RouteHandlerOptions` to false, so that a body that cannot be read answers 400 in every environment.

`RunEventReaderService` in `src/Cade.Panel/Hosting/RunEventReaderService.cs` appends every event of
`IRunEventSource.ReadAllAsync` to the `RunEventLog`, see [Run events](run-events.md#reading-the-stream).

### A request

Each request passes these parts in this order. The first four and `IndexPage` are in `src/Cade.Panel/Security/`.

| Part | What it does |
|---|---|
| `ContentSecurityPolicy` | Sets the headers below on every answer, also on a refused one |
| `FailureAnswer` | Catches what the later parts throw, see [A request that fails](#a-request-that-fails) |
| `LoopbackHostCheck` | Answers 403 unless the host of the `Host` header is `127.0.0.1`, `localhost` or `[::1]`, in any case of letters, with a port or without one |
| `SameOriginCheck` | Answers 403 unless the `Origin` header equals `http://` followed by the `Host` header, for a path under `/hub` and for every method but `GET`, `HEAD` and `OPTIONS` |
| Static files | The files of the client folder, but no file with the name `index.html` |
| Routes | the [API](#the-api), the [hub](#the-hub) and `GET /api/health`, which answers 200 with the text `ok` |
| `IndexPage` | Answers every other `GET` whose path is under neither `/api` nor `/hub` with `index.html` |

The host check takes any port, because the owner can reach the panel through a tunnel on another local port. It stops a
foreign domain that is pointed at `127.0.0.1`. The origin check is needed because the rules of CORS do not cover a
WebSocket. It matches the path without regard to case, as the routing does.

The policy is one header line.

```text
default-src 'none'; script-src 'self'; style-src 'self' 'nonce-<nonce>'; img-src 'self' blob:; font-src 'self';
connect-src 'self' ws://<the Host header of the request>; base-uri 'self'; form-action 'none'; frame-ancestors 'none'
```

The nonce is 16 random bytes in base64 and is new for each response. The part with `ws://` is written only for a `Host`
header that passes the host check, so no foreign text enters the header. Every answer also carries
`X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` and `X-Frame-Options: DENY`.

`img-src` allows `blob:` beside `'self'`. A `blob:` picture is one that a script of the page made, and its address names no
other host.

`IndexPage` reads `index.html` for every request, so that a client built anew shows without a restart. It replaces each
`CADE_NONCE` in it with the nonce of the response and sends it with `Cache-Control: no-store`. A path of a file that the
client folder does not hold gets the same page.

### A request that fails

Nothing may leave the pipeline as an exception, because Kestrel would log it as it is and answer with a bare 500 without
the headers above. `FailureAnswer` logs the exception through `FailureText`. When the answer has not started, it drops
what the later parts set, puts the headers of the policy back with the same nonce and answers 500.
When the answer has started, the status is gone already, so it closes the connection and the browser sees an answer that
is not whole. An `OperationCanceledException` or an `IOException` of a request that the browser has ended is no failure
and is not logged.

A path below `/api` gets the 500 as JSON with the one member `error`. For a `StoredDataException` it is the message after
redaction, which names the table and the row that cannot be read. For every other failure it is
`The panel could not answer the request.`. Any other path gets that sentence as one line of text. A path below `/api` that
no route has is 404.

`FailureText` in `src/Cade.Panel/Security/FailureText.cs` is the one way from an exception of the panel to a text that is
logged or answered. It reads the secrets of Postgres with `TryRead` and redacts. `Of` gives the whole exception as
`ToString` writes it, with its type and its stack, and every log line of a failure holds that. `MessageOf` gives the
message alone for the answer of a `StoredDataException`, so no answer holds a stack. When the secrets cannot be loaded,
or the redaction throws, such as on a timeout of a pattern, both return the type name of the exception. Neither throws.
`RunEventReaderService` and the hub call `Of` too.

### The client folder

The client folder is the one of `Cade:Panel:ClientRoot`, or `wwwroot` next to the executable. The project excludes
`Client/` from its default items, so no glob of the build reaches the client or its `node_modules`. A target of
`src/Cade.Panel/Cade.Panel.csproj` runs inside `dotnet publish` only, and only when `Client/package.json` exists. It
calls `npm ci` and `npm run build` in `Client/` and publishes the files under `Client/dist/cade-panel/browser` as
`wwwroot`. `dotnet build` and `dotnet test` never start npm.

### The client

The client uses standalone components and signals, runs without a zone and has no component library and no state
library. `src/index.html` gives the root element the attribute `ngCspNonce="CADE_NONCE"`, so Angular puts the nonce of
the response on every style that it inserts at run time. The build writes the name of the attribute in lower case, which
a browser reads as the same attribute. The global styles are `src/styles.css` and the files beside it, which the build
joins into one stylesheet in the order of `angular.json`. `public/noise.svg` is the grain over the page, and
`public/mark.svg` is the ring of the mark in the top bar. The fonts are installed ones, so the client loads nothing from
another host.

| Folder under `src/app/` | What it holds |
|---|---|
| `api/` | the types of the answers, the read and write requests, the poll, the reader that asks once and the feed |
| `shared/` | the words, the colours of the pills, the roles, the turns, the link back, the rule of a stopped run, the small components, the [command box](#the-command-box), the [stop bar](#the-stop-bar) and the [buttons of an item](#the-buttons-of-an-item) |
| `markdown/` | the components and functions that show a text as [Markdown](#markdown) |
| `now/`, `decisions/`, `agents/`, `night/`, `tasks/`, `task/`, `run/`, `repositories/`, `statistics/`, `settings/` | the page and its parts |

#### Routes

| Path | Page |
|---|---|
| `/now` | Now |
| `/decisions` | Decisions |
| `/agents` | Agents |
| `/night` | Night |
| `/tasks` | Tasks |
| `/tasks/:key` | a task |
| `/runs/:id` | a run |
| `/repositories` | Repositories, with what is picked in [its query](#the-page-repositories) |
| `/statistics/:period` | Statistics |
| `/statistics` | redirects to `/statistics/week` |
| `/settings` | Settings |
| `/` and every other path | redirects to `/now` |

The routes use the view transitions of the router. The first page gets none. For a visitor who asked the system for less
motion there are none at all, and the class `still` on the root element stops every animation.

The router of Angular keeps a component while only a part of its address changes, as on a jump in the history from one
run to another. `PagePerAddress` in `src/app/page-per-address.ts` turns that off, so another task, run or period gets a new
page with a new poll and, for a run, a new follow.

The shell in `src/app/app.ts` is the top bar with seven tabs and a gear, and the page below it. The tab Now carries the
number of [working agents](#the-page-now) and the tab Decisions the number `waiting` of `/api/now`. A number of 0 is not
drawn. The gear is a link to `/settings` and no tab. On the page Settings it is marked as the current page, and no tab has
the line under it. The gear is the icon of Font Awesome Free under the licence CC BY 4.0.

A page with a tab stands under its own tab. A task or a run that was opened from such a page stands under that tab, also
after a reload. One that was opened from another task or run leaves the marked tab as it is, whichever it is, also when
the browser goes back to it after a click on a tab. After a click on the gear it leaves the gear marked in the same way.
In every other case a task stands under Tasks and a run under Now.
That covers an address that is opened directly, and a reload of a page that was opened from a task or a run. Every address
below `/statistics` stands under the tab Statistics, which opens the week.

`fromHere` in `src/app/shared/back-link.ts` gives a link to a task or a run, and the link of a card to Repositories, the
address it was clicked on, with its query, as the state of the new history entry. `cade-back` goes one step back in the
history when that state is there, so the page it returns to still has its own. Otherwise it leads to its `fallback`. Its
words name the page it leads to. They and the marked tab read the path of an address without its query. The fallback of
the page of a task is Tasks. The one of the page of a run is its task, or Agents when the answer names none. A period
that the panel does not know has the week as its fallback.

#### The poll

`polled` in `src/app/api/polled.ts` asks at once and then five seconds after each answer, as long as the page is visible.
It asks again at once when the page becomes visible. A poll fails when the status is neither a success nor 404, when the
answer is no JSON or when none came within ten seconds, and the last good answer then stays. While the last try of any
poll has failed, the shell shows "The panel does not answer. The page shows what it last got."

The answer of a failed poll can be JSON with a text in `error`, as the 500 of [a request that fails](#a-request-that-fails)
is. `readAnswer` in `panel-api.ts` then throws `AnswerFailed` with that text, and `pollError` gives the text of a failing
poll that has one. The shell shows it in place of "The panel does not answer."

A 404 is no failed poll, because `/api/tasks/{key}`, `/api/runs/{id}`, `/api/statistics/{period}` and the
[routes of a list and of an item](#the-routes-of-the-repositories) give it for what the panel does not have.
`polled` returns `value`, `missing` and `refresh`. `missing` is true from a 404 until the next good answer. The last good
answer stays also then, so a page reads `missing` before it shows the value. The poll goes on.

`refresh` asks at once. While an answer is on its way, it asks once more right behind that answer. That answer can be
older than a write that was just taken, so `value` does not take it.

`polled` takes a path, or a function that gives a path or null. With a function it asks a new path at once when the
function gives another string. The poll of the old path stops then, and `value` is empty and `missing` false at once. A
function that gives the same string again starts no request, and one that gives null asks nothing.

`polled` is called where Angular can inject, such as in a field of a component, and the poll ends with that component.

#### The reader that asks once

`readOnce` in `src/app/api/read-once.ts` is for an answer that does not change, such as a
[document of a run](#the-note-of-an-agent). It takes a function that gives a path or null, and it asks when the path is
another string than before. A new object that gives the same path starts no request. It returns `value` and `missing`, and
it is called where Angular can inject.

An answer 404 sets `missing`, and the path is not asked again while it stays. Any other failure, also no answer within ten
seconds, is tried again after the five seconds of the poll, until an answer is there. Such a failure is no failed poll, so
the shell shows no notice for it. When the path changes, `value` is empty and `missing` false at once, the request on its
way is stopped and its late answer is dropped. The request also stops when the component goes.

#### The write

`sendJson` in `src/app/api/panel-api.ts` sends a body as JSON with `POST`, within the same ten seconds as a read. It gives
null for a status of success. For another status whose body holds a text in `error` it gives that text, which is the refusal
of the panel. Everything else throws. The routes are in [Commands and the stop](#commands-and-the-stop),
[Actions of an item](#actions-of-an-item) and [The save of the settings](#the-save-of-the-settings).

#### The feed

`RunFeed` in `src/app/api/run-feed.ts` holds one connection to `/hub/runs` for every follower. The connection is one
WebSocket without the negotiation request of SignalR, because the other transports send requests without an `Origin`,
which the panel refuses. `followOf` calls `Follow` once for a run, however many read it, and the stream is disposed when
its last reader is destroyed or moves to another run. It is called where Angular can inject.

`followOf` takes a signal with a run id, for a reader that stays while its run changes. It follows the run of the signal
and releases the run before when the signal names another one. For null it gives the empty feed.

The `Feed` holds the messages in the order of `seq` and leaves out a number that it already holds. `hasGaps` is true when
the numbers do not run from 1 to the newest. `ended` is true once a `run-finished` came. A stream that completes or fails
without one is followed again after a second, which covers a follower that the log cut off and a connection that was
lost.

`turnsOf` in `src/app/shared/turns.ts` groups the messages into turns. An `agent-said` opens a turn. A `tool-called` adds
a call to the open turn. It opens a turn without a text when there is no turn yet or when its number does not follow the
number before it, because its text can be among the lost events. A `tool-returned` ends the call with its id. `lostBefore`
is true for a turn whose first message does not follow the number before it. A turn and a call carry the number of the
message that brought them. `callsOf` gives every call in order.

`src/app/shared/words.ts` turns the stored words of a state, a run, a night, a finding and a bar of the
[timeline](#the-timeline), and the name of a tool, into what a page shows. It also writes a duration, a time of day, a
cost and a count, and it names the six steps of the line. The names of the stages serve the timeline and the
[page Statistics](#the-page-statistics).
`src/app/shared/tones.ts` gives the colour of the pill of a task, of a run and of a finding.

#### The page Now

`NowPage` in `src/app/now/` shows `/api/now`, which it polls on its own beside the shell. It draws nothing until the first
answer.

| Part | What it shows |
|---|---|
| Title | The number of working agents. "The worker has stopped" when no agent is working, at least one task is in a leased state and every such task is interrupted |
| Line under it | The tasks in `verifying` and in `queued`. With nothing on the line it names the repository of a live night run, or says how a task gets here. For a stopped worker it says to start it |
| Notice | Shown while `brokerConfigured` is true and `liveEvents` is false |
| Rail, `cade-rail` | One pin for each task of `onTheLine` at its `step`, in the colour of its role. A queued pin is grey and an interrupted one red |
| Cards, `cade-agent-card` | One for each task in a leased state and one for each night whose run is live |
| Next in line | The tasks in `queued`, the longest wait first |
| The last night | One row for each line of `lastNights`, with its repository, its word, the number of findings and the cost once it is known |

`workingAgents` in `src/app/shared/working-agents.ts` counts the working agents for the title and for the number on the
tab Now. In `onTheLine` it counts each task that has a live run, and each task in `running`, `fixing` or `reviewing` that
is not interrupted. Postgres decides whether a task is at work, so a task counts also when no event of its run has arrived.
In `lastNights` it counts the live runs.

A panel without the setting of the broker, `Cade:Kafka:BootstrapServers`, has `brokerConfigured` and `liveEvents` false.
The page Now shows no notice, because nothing is broken. Its cards say "No live events". No run is live there, because a
live run is known only through its events.

The role of a task comes from the kind of its live run. A task without one gets it from its state, which is the writer in
`running` and `fixing`, the checks in `verifying`, the reviewer in `reviewing` and CADE otherwise. An epic in `running` is
the exception and gets the planner, because `RunningStage` plans it. `shared/roles.ts` holds this rule, and the track on
the page of a task takes its colour from the same rule.

A card shows the newest three calls of its run, which `cade-term` follows with `followOf`. In their place it says "No live
events" while `liveEvents` is false, that the checks send no live steps in `verifying`, and "Waits for the first step"
while there is no call. `/api/now` names no run for an interrupted task, so its card has no calls and no link to a run, and
it says "The worker stopped while it ran." in place of "Waits for the first step".

A clock counts from the start of the live run, and without one from the time the task entered its state.

#### The page Decisions

`DecisionsPage` in `src/app/decisions/` shows one `cade-decision-card` for each card of `/api/decisions`, in the order of
the answer. Without a card it says "Nothing waits for you." A card holds how long it waits, as of the last poll, and a
link to the task, or to Night for a finding. A finding has no title.

| Kind | What it quotes | What the hint says |
|---|---|---|
| `question` | `text`, or `reason` without one | the answer goes to the issue as a comment |
| `merge` | `reviewReasons` | merge it here or on GitHub, and without `item` merge it on GitHub |
| `split` | nothing, its `children` stand as a numbered list | `/approve` or `/reject` |
| `failure` | `reason`, then `failedRungs`, or `reviewReasons` without them | `/retry` |
| `held-change` | `reason` | there is none |
| `finding` | `text`, with `path` under it | make it a task or reject the finding, and without `item` close the issue or give it the label `agent` |

The hints of `question`, `split` and `failure` speak of the issue, so they show only on a card with a `link`. A task from a
task file has none.

A merge card and a card of a finding whose `item` is not null have the [buttons of its item](#the-buttons-of-an-item)
under the hint, with `item` as their offer. Their main link leads to [Repositories](#the-page-repositories), with `at`,
`list`, `state` set to `open` and `item` of that item in the query, in place of the link to GitHub. A card whose item
the copy does not have keeps the hint and the link of a card without `item`.

A card of a task with `commands` has the [command box](#the-command-box) under its hint and those buttons, without
`open`. When the box or the buttons emit `changed`, the card passes it on and the page calls `refresh` of its poll. On a
card without `item` the main link is its `link`, which opens in a new tab. It leads to the issue, or to the pull request
for a merge. "Open pull request #N" is the text of the main link of a merge card, and "Open the issue" that of every
other card.

#### The page Agents

`AgentsPage` in `src/app/agents/` shows `/api/agents`, one row for each run and for each line of the checks, in the order
of the answer. It draws nothing until the first answer.

Above the table stand tiles with a number each, for all runs, for each role that has a run and for the runs that went
wrong. A press on a tile filters the rows in the browser, by `role` or by `wentWrong`. The choice stays over the polls.
While the chosen role has no run, all rows show.

| Column | What it shows |
|---|---|
| Started | The day and the time of `startedAt` in the time zone of the browser, as "today, 14:02" |
| Agent | The role |
| Task | The title, the issue and the attempt. "The night run" for a run of a job. Empty when the answer names neither |
| Result | A pill with the word of the run |
| Why | `reason`, or that the worker stopped for an interrupted run. The column is there only under "Went wrong" |
| Time | A running clock for a live run, otherwise `durationMs` |
| Cost | `costUsd`, or "open" for a live run |

An unknown time or cost leaves its cell empty. A row leads to its run, and a row of the checks to its task. The link for
the keyboard is in the column Agent, and `followRowLink` in `src/app/shared/row-link.ts` sends a click elsewhere in the
row to it.

#### The page Night

`NightPage` in `src/app/night/` shows `/api/nights`. It draws nothing until the first answer, and without a night it says
"No night has run yet."

The first job of the answer is the newest night, which `cade-night-view` draws in full. The other jobs follow under "Other
night runs" as rows with the night, the repository, the word of the night, the runs, the cost and the findings. A press on
a row opens that job below it in the same form, and a second press closes it. The open row stays over the polls. A time of
day on the page is in the time zone of the browser. The night itself is the date that the answer names.

| Part | What it shows |
|---|---|
| Title | "The night is running" while the job has no outcome and is not interrupted. Otherwise the number of findings, as "Last night found 3 problems" when the night is dated today or yesterday in the time zone of the browser. An older newest night and a job opened from its row read "The night of 22 December found 3 problems". A job with an outcome that started no run and has no finding says that the night did not run |
| Line under it | For a job with an outcome, the repository, the time it ended when it started a run, and the word of the night. Without an outcome, the time it started and the repository, then what the live agent does or "Interrupted" |
| Notice, `cade-notice` | `reason` of the night as it is stored, when the outcome of the job is `failed` and it has one |
| Sky, `cade-sky` | One star for each of the first twelve findings, at the place of its order, joined by lines. The label is the first line of the text, cut off when it is long, with the word of the finding |
| Bar under the stars | How much of the window has passed, from `windowStart` to `windowEnd`, and when the night ran or ended. The duration follows the end, unless the job has no run or its outcome is `failed` |
| Four numbers, `cade-count` | The findings, those with an issue, `runsStarted` and the cost, which reads "open" while it is null. A number counts up when it appears, unless the visitor asked for less motion |
| "How the night goes" or "How the night went" | The `cade-timeline` of the night, with the first heading while the job runs. A night whose `timeline` is null has no such box |
| "What runs" or "What ran" | One `cade-run-row` for each run of the job |
| "Found so far" or "What it found" | Every finding with its whole text and its word. A finding that was filed has the link "Open issue #N" |

#### The page Tasks

`TasksPage` in `src/app/tasks/` shows `/api/tasks`, one row for each task in the order of the answer. It draws nothing
until the first answer. A row leads to its task, and the title is the link for the keyboard.

| Column | What it shows |
|---|---|
| Task | The title |
| Issue | A link to GitHub, or "none" for a task from a task file |
| State | A pill with the word of the state |
| On the line | Six dots, `cade-dots`, for `step` |
| Pull request | A link to GitHub, or "none" |
| Runs | `runs`, the finished ones |
| Cost | `costUsd`. "open" while an agent works on a task without a finished run |
| Changed | The time since `stateSince`, which is the last change of the state, as of the last poll |

#### The page Repositories

`RepositoriesPage` in `src/app/repositories/` shows the [repository copy](repository-copy.md). It has one address,
`/repositories`, and its query says what is picked.

| Key | Value | When it is missing |
|---|---|---|
| `at` | The repository, as `<owner>/<name>`, in any case | The first repository of the answer |
| `list` | `issues` or `pulls` | `issues` |
| `state` | `open` or `closed` | `open` |
| `item` | The number of the picked item | The first row of the list when the list answers, and nothing when that answer has no row |

Another word in `list` or `state` counts as a missing one. For an `at` that the answer does not have, the page shows the
first repository and takes no `item` from the query.

The page keeps the four picks in signals. It takes them from the query when the router brings it to the address, and again
when the router brings another query to the page that is open, which it reads through `ActivatedRoute.queryParamMap`. A
click on a repository or a switch takes `item` away, and a click on a row sets it. A pick is written into the address with
`Location.replaceState`, with the state that the entry of the history already has. The router does not navigate, because a
navigation runs the view transition and scrolls to the top, so one step back leaves the page. The router therefore does
not know of a pick. A click on the tab Repositories can leave the picks in place and take them out of the address.

A pick never moves by itself. The first row is picked when a list answers and nothing is picked yet. A later answer of
that list picks nothing, so a new first row does not move the pick, and an item that left its list stays in the third pane.

| Pane | What it shows |
|---|---|
| `cade-repository-list` | One button for each repository, with its branch, its open issues and pull requests, and the agents that work and the decisions that wait, where there are some |
| `cade-item-list` | When the copy was read and why the last reading failed, the switches between issues and pull requests and between open and closed, the search and the rows |
| `cade-item-pane` | The picked item and what it takes |

A row has the number, the title, the pill, the labels and the time since the last change. The pill of an item with a task
is the pill of that task. Without one it says night finding, rejected finding, merged, closed or not a task. The search
hides each row whose number and title do not hold the typed text, in any case of letters, and a pick does not clear it. A
list that was cut says that only the 500 with the highest numbers are listed.

The third pane shows, in this order, the pill and the age, the title with its repository, number and opener, the text as
[Markdown](#markdown), the labels, for a pull request its facts, the part that decides, the
[command box](#the-command-box) when the item has `commands`, the comment box and a link to GitHub. The facts are its
branches, the first seven characters of its commit, its checks, whether it is a draft, the reasons of the review while
`offer.merge` has some, and its task. The checks are left out for a pull request that another account opened, because
CADE does not read them. An item that the panel answers with 404 reads "Nothing is picked.".

The part that decides of a pull request is headed "Your decision" and holds the
[buttons of an item](#the-buttons-of-an-item). It is left out while they show nothing. The
[stop bar](#the-stop-bar) stands below it while the line of the task has `canStop`.

The part that decides of an issue is headed "In CADE". From top to bottom it holds these.

| When | What |
|---|---|
| The issue has a task | its finished runs, their cost and a link to the task |
| The line of the task has `canStop` | "An agent works on this issue. A close ends its task only when the agent has finished its step. Stop the agent to end it now." and the [stop bar](#the-stop-bar) |
| `takes` holds `reject_finding` | "The night run found this. It becomes a task once you accept it." |
| `takes` holds `start` and not `reject_finding` | "CADE does not work on this issue." |
| The issue is closed and has no task | "You rejected this finding." for a finding, else "This issue is closed." |
| Always | the [buttons of an item](#the-buttons-of-an-item) |

`cade-item-labels` in `item-labels.ts` shows the labels. While `takes` holds `change_labels` it has the link "Change the
labels" under them, or "Add a label" when the item has none. The link opens the picker, which shows each label of
`repositoryLabels` as a chip that is ticked or not, at first those of the item. "Save the labels" sends `change_labels`
with the names that were ticked since the picker opened as `add` and the names that were unticked as `remove`. It is
disabled while both are empty. "Cancel" closes the picker, and so does a save that was taken. Under it stands "CADE
writes its own labels itself, so they are not offered.". A repository without another label reads "This repository has no
label to pick. Make one on GitHub first.". While the offer takes no `change_labels`, the picker is hidden and keeps its
ticks.

`cade-item-comment` in `item-comment.ts` is the comment box, which shows while `takes` holds `comment`. "Comment" is
disabled while the text is blank or while it is on its way. It sends `comment` with the text. A comment that was taken
empties the box, unless the text changed while it was on its way. While the offer takes no `comment`, the box is hidden
and keeps its text.

The page reads `/api/repositories` and `/api/now` by a fixed path, and the list and the item by a path that follows the
picks, see [The poll](#the-poll). It draws nothing until the first answer of `/api/repositories`. While no repository has
a copy, it says that the worker reads them once `Cade:RepositoryCopy:PollSeconds` is above 0. `workingAgentsOf` counts the
agents of a repository by the rule of [working agents](#the-page-now). After an action, a command or a stop that was taken,
the page calls `refresh` of the polls of the item and of the list. The words of the page stand in `item-words.ts` and, for the
buttons of an item, in `src/app/shared/item-action-words.ts`.

#### The page of a task

`TaskPage` in `src/app/task/` shows `/api/tasks/{key}`. It draws nothing until the first answer. An answer 404 shows
"No such task." with the link back.

| Part | What it shows |
|---|---|
| Head | The title, the word of the state as a pill and the repository with the issue. "Open the issue" and "Open pull request" with its number lead to GitHub, each only when the task has one |
| Track | The six steps, `cade-dots`. The mark of the step of the task is red for a task in `needs_human` or an interrupted one, moving for one that moves along the line without the owner and green otherwise |
| Under the head | `reason`, when the task has one |
| Attempts | One box for each entry of `attempts`, the newest first, with one `cade-run-row` for each run and each line of the checks. A box tells when its first run started. Without a run it says "No run to show yet." |
| Timeline | The `cade-timeline` of the attempt, between the heading of its box and the runs. An attempt with a run or a line of the checks and a `timeline` of null says "No timeline was kept for this attempt." |
| Without an attempt | "No agent has started on this task yet." A queued task also gets "It is next in line for a free agent." |
| The task | `spec` as [Markdown](#markdown) |
| The pull request | `pullRequestText` as [Markdown](#markdown) under a label with the number of the pull request. The box is there only when the answer has a text |
| [The conversation](#the-conversation) | "You and the agents", the notes of the task and the reply box |

The page does not read the `question` of an attempt, which stands on the card of [Decisions](#the-page-decisions). The
comment in which CADE asked it is a note of the conversation once it is posted.

#### The conversation

The page of a task ends with "You and the agents", behind the box "The task" and the box "The pull request". The part is
shown when the task has notes, when its [offer of commands](#the-offer-of-commands) takes or shows something, or when its
line has `canStop`. An offer shows something when it has a `sent` or a `retryFrom`.

`cade-thread` in `src/app/task/thread.ts` draws the [notes](#notes-and-what-can-be-stopped), one box each, in the order of
the answer, so the newest stands at the bottom. A box names "You", "CADE" or the role of an agent, such as "Writer", and
the time, such as "at 13:58". A note of an earlier day has the day in front, as "yesterday at 13:58" or
"3 days ago at 13:58". A line of the owner with a command has its word as a chip, which is `/retry`, `/fix`, `/approve` or
`/reject`. An answer has none. A comment of CADE is shown as [Markdown](#markdown), a line of the owner stays plain text
with its line breaks, and an empty text is left out. The box of an [agent](#the-note-of-an-agent) holds its document. The
boxes are tracked by the run of a document, and otherwise by the sender and the time. So a poll that puts a note in front
of a document does not read or draw that document again.

Under the notes stands at most one reply box. The first row of the table that fits decides.

| The task | What the box holds |
|---|---|
| Its offer takes or shows something | the title of the form and the [command box](#the-command-box) with `open` |
| Its line has `canStop` | "An agent works on this task", or "This task waits for an agent" for a queued one, that an agent that works cannot read a message and that you can stop it, and the [stop bar](#the-stop-bar). With `commands` the words add that a retry can then tell it what to do |

The title of the form is the one of the first kind in `takes`, and the one of a rejection for a split. While the offer
takes nothing it is the one of the kind of the sent command, and the one of a retry when the offer only holds a retry back.
The box names "You" as its sender, with "nothing to answer" for the stop and "not sent yet" otherwise. That line is left
out while the sent command is `waiting`, `posted` or `unanswered`.

#### The note of an agent

A note of an agent has the avatar of its role, and its time ends with ", attempt 1" when its run belongs to an attempt.
`cade-agent-document` in `src/app/task/agent-document.ts` fills its box.

| The note | What the box holds |
|---|---|
| `outcome` is `kept` | the document as [Markdown](#markdown), read with [`readOnce`](#the-reader-that-asks-once) from the [route of its run](#the-routes-of-a-document), with the pictures that the answer names |
| `outcome` is `kept` and the route answers 404 | the sentence for a copy that is gone |
| any other `outcome` | that CADE did not keep the document, and the sentence of that outcome |

The sentences of the document and of the box "The pull request" stand in `src/app/shared/document-words.ts`.

| Where | Words |
|---|---|
| Under "You and the agents" | "What CADE and the agents wrote to you and what you sent, the newest at the bottom." |
| A document that is being read | "Reading the document." |
| A copy that is gone | "The document is no longer in the record of the run." |
| A document that was not kept, first sentence, with the role of the note | "The writer left a document that CADE did not keep." |
| `text_too_large` | "Its text is too large." |
| `not_text` | "Its text is no plain text." |
| `linked` | "One of its files is a link." |
| `too_many_pictures` | "It has too many pictures." |
| `picture_too_large` | "One of its pictures is too large." |
| `not_a_picture` | "A file in its pictures folder is no PNG, JPEG, GIF or WebP picture with a plain name." |
| `picture_holds_secret` | "One of its pictures holds a secret." |
| `not_stored` | "CADE could not read or store its files." |
| The label of the box "The pull request" | "The text that CADE wrote for pull request #78.", and "The text that CADE wrote for the pull request." when the line of the task has no number |

#### The page of a run

`RunPage` in `src/app/run/` shows `/api/runs/{id}` and the feed of the run. It draws nothing until the first answer, and
it follows the run only after that answer. The hub ends the stream of a text that is no run id at once, and the client
would otherwise follow it again every second. An answer 404 shows "No such run." with the link back.

The title is the title of the task, or "Night sweep" or "Triage" for a run of the night. A run of a task that the answer
does not name has the word of its role. The line under it says what the run does, from its kind, its issue and, for a
review, its attempt, or for a run of the night its repository. An ended run is told in the past.

`cade-feed` in `src/app/run/feed.ts` shows the turns of `turnsOf`, each as one `cade-turn` of `turn.ts`.

- A turn has the role, the time of day with its seconds, the text of the agent and a line that sums up its calls. A file
  that was read or changed twice counts once in that line.
- The calls fold away. The newest turn of a live run is open, and "Show" and "Hide" decide for a turn from then on. A
  call shows dots while it runs in a live run, and "failed" when it failed.
- A turn with `lostBefore` has the line "Some events were lost here. The run itself went on." before it. When two answers
  in a row have `hasGaps` and no turn has `lostBefore`, that line stands at the end. One answer is not enough, because a
  run can have its row a moment before the panel has its last event.
- The last line is "The agent is working", "The run has ended." or "The worker stopped here.", by the status of the run.
  An interrupted run that [the owner stopped](#shared-by-the-pages) ends with "You stopped it here.".
- The calls of a turn are put into the page when it is first opened. A turn that a new event does not change stays the
  same object, so its component is not drawn again. Both keep a long run usable.

A run with a row of which the panel holds no event, as after its events have left the topic, has no feed. In its place
the page says "The live steps of this run are gone. Its record is at" with `recordPath`. The side stays.

The notice that live events are missing shows while the run is live and `liveEvents` of `/api/now` is false.

| Side | What it shows |
|---|---|
| Time | "Works for" with a running clock, "Finished after" with `durationMs`, or "Interrupted after" with the time to the last event that is held |
| Bar and word | Where the task of the run stands now, from `task` of the answer. A run of the night has none |
| Facts | The result of an ended run, the attempt and the model when known, the tools used and the cost. The tools are `toolCalls` of the row, or the calls of the feed while there is no row. The cost reads "known at the end" while the run has no row, and "not known" for a row without one |
| Stop | The [stop bar](#the-stop-bar), while the run is live, belongs to a task and the line of that task has `canStop`. It names the attempt of that line |
| Links | "See the whole task" or "See the night", and "Open the issue" when the task has one |

#### The page Statistics

`StatisticsPage` in `src/app/statistics/` shows [`/api/statistics/{period}`](#the-statistics-page) and sends the time zone
of the browser as `zone`. It draws nothing until the first answer. The period switch "Today", "7 days" and "30 days" is
three links, to `/statistics/today`, `/statistics/week` and `/statistics/month`. For a period that the panel does not know
the page says "No such period."

| Part | What it shows |
|---|---|
| Tiles | "Spent", "Runs" with how many went wrong, "Pull requests opened", "Median time to a pull request", "A decision waited for you" for the answers to questions and "A merge or a split waited for you". A median that is null shows "no data" |
| Charts | "Spent per day" and "Runs per day", or per hour for today, each a `cade-columns` |
| "By agent" | For each role its runs, those that went wrong, the median of their durations, its share of the money and the amount. A role without a cost, such as the checks, has no meter and no amount |
| "The last 20 pull requests" | How many were merged as they were, one mark for each, the newest on the right, and the count of each kind. A mark is no link. Before the first decided pull request the box says so |
| "Time by stage" | For each stage how often it ran, its median, its share of the time of all stages and its total |

The line under "Spent" and under "Pull requests opened" compares the window with the one in front in percent. When the
window in front holds nothing and this one does, it says so without a number, such as "Nothing yesterday". "By agent" and
"Time by stage" say "Nothing ran in this period." when their list is empty.

`cade-columns` in `columns.ts` draws one column for each slot, with the parts of a slot stacked, three ticks and a tip with
the name and the numbers of the slot. An hour of today is named by the clock of the browser at the start of the slot, and a
day by the calendar of the browser. "Show the table" shows the numbers as a table in place of the chart, and the choice
stays over the polls.

#### The page Settings

`SettingsPage` in `src/app/settings/` shows [`/api/settings`](#the-route-of-the-settings), which it asks with
[the poll](#the-poll), and stores changes with [the save of the settings](#the-save-of-the-settings). It draws nothing
until the first answer. Under the title "Settings" it says "The model and the limits of each agent."

| Part | What it shows |
|---|---|
| Not recorded | While `recorded` is false, "The worker has not recorded its settings yet. Start the worker once, and this page shows them." The table, the outcome and the bar are then not drawn |
| Table | One line for each of `roles`, with the columns "Agent", "Model", "Effort", "Turns in a run", "Budget for a run" and "Time limit" |
| "Agent" | The role and a line about its stored row. "From the worker's file" without a row, and else when the newest row was stored, as "Changed today at 14:05", "Changed yesterday at 14:05" or "Changed 3 days ago". For a row that is not used it adds the `refusal` and "The worker runs this agent with its own file. Save to replace the stored settings." |
| "Model" and "Effort" | A `cade-choice` each. The models are `models` and, when they do not hold it, `fileModel`. The efforts are `efforts` |
| The numbers | A `cade-amount` each for the turns, the budget in USD and the time limit in minutes, which are `timeoutSeconds` divided by 60 and rounded to two decimals |
| Outcome | What became of the last save |
| Bar | "An agent that works now keeps the settings it started with.", "Discard" and "Save changes" |
| "Last changes" | One line for each of `changes`, the newest first, with when it was saved, such as "28 Dec, 14:05", the role, the model, the effort, the turns, the budget and the time limit in minutes. Without a change it says "No change yet. Every agent runs with the worker's own file." |

A field shows the value of the answer. What the owner types or picks is kept apart from the answer as an edit, and the
functions of `settings-edits.ts` keep the edits.

- The page never writes an edit back into its field. So a number that is not finished, such as `1.`, stays as it was
  typed while the page polls.
- A field whose edit reads as the value of the answer has no edit.
- A poll that brings another value for an edited field shows that value and drops the edit. The other edits stay. A
  dropped edit does not come back when the value returns.
- "Discard" is enabled while there is an edit and no save is on its way. It removes every edit and builds the lines
  again, so every field shows the answer.
- While a save is on its way, the lists and the number fields are disabled.
- "Save changes" is enabled while a role has an edit or a row that is not used, and no save is on its way.
- A save holds one entry for each of these roles, with its `basis` of the answer. A field without an edit goes as the
  answer holds it, and edited minutes go as the nearest whole number of seconds. An empty number field goes as null.
- The browser checks no value. The panel refuses what [the rule](role-settings.md#the-rule) does not take.
- An edit and "Discard" remove the outcome of the last save.

| What comes back for a save | What the page does |
|---|---|
| The save is taken | It removes every edit, builds the lines again, asks for the answer again and says "Saved. Runs that start later use these settings." |
| A refusal with a text in `error` | It keeps the edits, asks for the answer again and shows the text |
| No answer, or a failed one without `error` | It keeps the edits and says "The panel did not answer. Try again." |

Until the next answer after a taken save, the fields show the values of the last one. After a refusal for a change from
another page, the next answer brings the values of that page, and the next save carries its `basis`. The words of the
page stand in `settings-words.ts`.

`cade-choice` in `choice.ts` is a button with a list, because a browser gives the list of a `select` no style that every
browser follows.

- The list lies above the page as a popover, under its button, or over it when there is no room below. The table does not
  cut it.
- It opens with a click, Enter, Space and the up and down arrows. A click, Enter and Space pick a name.
- While it is open, the arrows, Home and End move the mark, and a letter moves it to the next name that starts with it.
- Escape, Tab and a click elsewhere close it without a pick.
- The focus stays on the button, which has the role `combobox` and names the marked option to a screen reader.
- The button is as wide as its longest name, so a pick does not move the table.
- A picked name stays until `value` changes, also when `names` no longer holds it.

`cade-amount` in `amount.ts` is a number field with two arrows of its own in place of those of the browser. An arrow
changes the number by one step, as the arrow keys do in the field.

#### Shared by the pages

`cade-run-row` in `src/app/shared/run-row.ts` is the line of one run or of the checks. It takes a `RunLine` and shows the
role, what the run does, its result, its time and its cost, with `reason` under the result when the run went wrong. In
place of the cost a live run has "Watch the agent" and an interrupted one "See what it did", which both lead to the run.
The checks have neither.

The page of a task also gives the row the line of the task. `stoppedByOwner` in `src/app/shared/owner-stop.ts` takes a run
and that line, and says whether the owner stopped the run. It is true for an interrupted run whose attempt is the one of
the line while the line has `stoppedByOwner`. The row of such a run says "You stopped it while it ran" in place of "The
worker stopped while it ran", and the page of the run ends its feed by the same rule. A stopped run counts as interrupted
until its row is saved, so these are the words of that time. A run of the same attempt whose worker died before the stop
reads the same, because the line cannot tell the two apart. The pages Agents and Night give the row no task.

`cade-timeline` in `src/app/shared/timeline.ts` draws the [timeline](#the-timeline) of an attempt or of a night. Stages,
deliveries and the night lie on the first of its three lanes, runs on the second and steps on the third. A bar is placed
in percent of `durationMs`, and one near the end stays inside its lane. A run bar leads to the page of its run, also when
the run has ended, and the link back returns from there. Every other bar can be focused, and the tip of a bar gives its
name, its result, how long it took and where it starts.
The tip of the agent step also tells when the sandbox was ready and when the first output came, and its bar shows both.
"Show the table" shows the bars as rows in place of the lanes, and the choice stays over the polls.
The bars of the lanes and the rows of the table are tracked by their lane, their word and the instant they start, so the
focus stays on its bar when a poll puts another bar in front of it.

`cade-dots` in `src/app/shared/dots.ts` draws the six steps of a task as dots, or with `track` as a track with the name
under each step. The steps before `step` are done, and `current` is the mark of the step itself. The caller sets the
colour. `cade-bar` in `bar.ts` draws the same six steps as a bar.

`roleAtWork` in `src/app/shared/roles.ts` tells who works on a task, from the kind of its live run and otherwise from its
state and the kind of the task, so an epic in `running` has the planner.

#### The command box

`cade-command-box` in `src/app/shared/command-box.ts` takes the key of a task, its
[offer of commands](#the-offer-of-commands) and `open`. A card of Decisions uses it without `open`, the reply box of
[the conversation](#the-conversation) and the third pane of [Repositories](#the-page-repositories) with it. From top to
bottom it shows what became of the sent command, a retry that is held back and what the task takes.

| The offer | What the box shows |
|---|---|
| `sent.state` is `waiting` | the pill "Waits for the worker" |
| `sent.state` is `posted` | the pill "On GitHub, waits for the poller" and the link "Open the comment" |
| `sent.state` is `unanswered` | the pill "CADE has not taken it" and the link |
| `sent.state` is `failed` | the pill "Not sent" and `sent.error` when there is one |
| `retryFrom` is set | that you stopped the attempt, and the time from which Retry is offered |
| `takes` holds `answer`, `retry` or `fix` | the button "Answer", "Retry" or "Request a fix", which opens the form. With `open` the form stands there without a button |
| `takes` holds `approve` and `reject` | "Approve the split", which sends at once, "Reject", which opens the form of the reason, and where an approval goes |

`cade-command-form` in `command-form.ts` is the form of `answer`, `retry`, `fix` and `reject`, a text field with a send
button. Without `open` it has "Cancel", and with `open` it says where the text goes. The form of a rejection always has
"Cancel", and under its buttons what the planner does with the reason. The words that depend on a kind or on the state of a
sent command are in `command-words.ts`.

The client does not judge a text. The panel does, see [How a comment is composed](#how-a-comment-is-composed), and its
refusal stands under the field, or over the buttons for "Approve the split". A send without an answer puts "The panel did
not answer. Try again." in the same place. The buttons of a form and of a split are disabled while their send is on its way.

`commandSender` in `command-form.ts` holds the `form` id, for a form and for "Approve the split". It takes a new id after
every send that was taken. A send that threw keeps its id, so the same request can go out again and gives one comment. A
form that comes back after it went away is created anew, with a new id. "Approve the split" gets a new id, and loses its
refusal, when `sent.since` of the offer changes.

After a send that was taken the box emits `changed`, and it shows nothing that the task takes until the next offer arrives.
A form that a button opened stays over the polls with its text. It closes when the offer names another attempt or takes
other kinds. When the offer took nothing for a while, the form can come back open and empty.

#### The stop bar

`cade-stop-bar` in `src/app/shared/stop-bar.ts` takes the key of a task, an `attempt` and `queued`. It stands in the reply
box of [the conversation](#the-conversation), in the side of [the page of a run](#the-page-of-a-run) and in the third pane
of [Repositories](#the-page-repositories).

It first shows one button, "Stop the agent", or "Stop the task" for a queued task. A click asks before anything is sent.

| The task | The question | The answers |
|---|---|---|
| In a leased state | "Stop attempt N? The agent ends within half a minute, and the task then waits for you." | "Yes, stop it" and "Let it work" |
| Queued | "Stop this task before an agent takes it? It then waits for you." | "Yes, stop it" and "Leave it" |

"Yes, stop it" sends the attempt to `POST /api/tasks/{key}/stop`, see [Commands and the stop](#commands-and-the-stop). The
buttons are disabled while the send is on its way. After a stop that was taken the question closes and the bar emits
`changed`, on which the page calls `refresh` of its poll. A refusal of the panel stands under the buttons, and so does
"The panel did not answer. Try again." for a send without an answer. The question stays open over the polls and closes
when a poll brings another attempt, which also takes the refusal away.

#### The buttons of an item

`cade-item-decision` in `src/app/shared/item-decision.ts` takes the [offer of an item](#what-an-item-takes). The third
pane of [Repositories](#the-page-repositories) uses it, and so do the merge cards and the cards of a finding on
[Decisions](#the-page-decisions). From top to bottom it shows what became of the last action, the
sentence of the `hold` and the buttons. It shows nothing when the offer takes none of the kinds below and has no `hold`
and no `sent`, unless it has to say that a question closed.

| Button | `takes` holds | What a click sends |
|---|---|---|
| "Merge pull request" | `merge` | nothing, it opens the question |
| "Close without a merge" | `close_pull_request` | `close_pull_request` |
| "Give it to CADE", or "Make it a task" on a finding | `start` | `start` |
| "Reject the finding" | `reject_finding` | `reject_finding` |
| "Close the issue" | `close_issue` | `close_issue` |

The question stands in place of the buttons and shows these lines.

1. "Merge pull request #N of the repository into the base branch?"
2. The title.
3. The first seven characters of the commit and the link "See the changes on GitHub".
4. "Its checks passed." or "No check ran on this commit, so nothing checked it."
5. "The gate put it in the category X.", or "CADE did not review this pull request." without a gate.
6. With a gate, "The reviewer read this commit." or "The reviewer read an older commit.", and nothing when no reviewer
   read it.
7. The reasons of the review, one in a line.

"Yes, merge it" sends `merge` with the `head` and the `baseBranch` that the question shows. "Not now" closes it. The
question keeps what the offer and the title held at the click, so a newer answer of the poll changes no line of it. A
newer offer of the same item that takes no `merge`, or that has another head or base branch, closes it. An action of the
item that starts to wait does that too. "The pull request changed while the question was open. Read it again before you
merge." then stands in its place, until the next click on one of the buttons. The question does not close while its own
send is on its way.

| `sent.state` | The pill | With it |
|---|---|---|
| `waiting` | "The action waits for the worker" | the name of the action |
| `done` | "Done on GitHub" | the name, the link "Open the comment" for a comment and "Open on GitHub" otherwise, and "The item shows its new state once the worker has read it again." |
| `failed` | "Not done" | the name and `sent.error` when there is one |

The name of an action is the text of its button, and "Change the labels" and "Comment" for the other two. A `start` reads
"Give it to CADE" also on a finding.

The buttons, the label picker and the comment box each send through an `itemSender` of their own, from
`src/app/shared/item-sender.ts`, which posts to the [action route](#actions-of-an-item). It holds the `form` id and takes a
new one after every send that was taken. A send also takes a new one first when the `sent.since` of the offer is another
than at the send before, and no `sent` counts as a value of its own. So a send without an answer goes out again with its id
while the offer holds the same `sent.since` at both sends. A refusal stands with the part that sent, and a send without an
answer puts "The panel did not answer. Try again." there. The buttons and chips of that part are disabled while its send is
on its way. The comment field is not. After a send that was taken, the part emits `changed`, and the buttons of
`cade-item-decision` stay away until the next offer. Each of the three keeps its sender and what was asked, typed or ticked
for one item, so nothing of it reaches another.

#### A text of an agent

A text of an agent, a reason and a title reach the page through the text binding of Angular only, which is `{{ }}` or
`[textContent]`. That holds for a text that is shown as [Markdown](#markdown) too, with one exception. A block of the
language `mermaid` is drawn as a picture, see [Diagrams](#diagrams). Nothing in the client sets HTML. CI fails when the
sources name `innerHTML`, `outerHTML`, `insertAdjacentHTML` or `bypassSecurityTrust`. It also fails when they name
`DOMParser`, `createContextualFragment`, `srcdoc`, `document.write`, `new Function` or `eval(`.

#### Markdown

The spec of a task, a comment of CADE, the document of an agent and the text of a pull request are Markdown.
`cade-markdown` in `src/app/markdown/markdown.ts` takes the text and shows it as elements. No HTML string is ever built, so
there is nothing to clean.

`marked` runs in a Web Worker only, and the page imports nothing of it, so none of it is in the first bundle.
`readText` in `read-text.ts` hands the text to a worker that runs `reading.ts`, through
[the queue of a worker](#the-queue-of-a-worker). It is another worker than the one of the diagrams. One text has 2 seconds
from the moment the worker gets it, and all texts that wait in one go share 10 seconds. A text over its time, a text that
the 10 seconds leave unread and a text whose worker fails or cannot start is shown as one code block.

Until the first answer `cade-markdown` shows nothing. When its text changes, the blocks on the page stay until the new
ones are there, and a late answer for the older text is dropped. When the component goes, its reading ends. A poll that
brings the same text, run and names of pictures starts no reading.

In the worker, `lex` in `lex.ts` reads the text with `marked.lexer`, with the rules of GitHub Flavored Markdown, and
turns the tokens into the nodes of `nodes.ts`. It makes every decision on the way, and `cade-md-blocks` and
`cade-md-inline` only choose an element for the kind of a node. A single line break counts, as GitHub counts it in an
issue, in a comment and in a pull request. The document of an agent is a file, so the page turns that off for it with the
input `breaks` of `cade-markdown`.

| Token | What the page builds |
|---|---|
| `heading` | `h3` for depth 1, `h4` for depth 2 and `h5` for every deeper one |
| `paragraph` | `p`. A paragraph that holds one picture and nothing else is drawn as that picture alone |
| `text` in a block, as in an item of a tight list | its content, with no element around it |
| `code` | `pre` with `code`. A block of the language `mermaid` is a [diagram](#diagrams) |
| `blockquote` | `blockquote` |
| `list` | `ol` or `ul`. An item of a task list has a tick, which a screen reader reads as "Done" or "Open" |
| `table` | a `table` in a box that scrolls sideways, each cell with the side of its column |
| `hr` | `hr` |
| `html`, as a block or inside a line | its source as text |
| `strong`, `em`, `del`, `codespan`, `br` | `strong`, `em`, `del`, `code`, `br` |
| `link` | the rules of a link below |
| `image` | the rules of a picture below |
| `space`, `def`, `checkbox` | nothing |
| any other | its source as text |

A character reference that `marked` leaves in a text, which is `&lt;`, `&gt;`, `&amp;`, `&quot;`, `&apos;` or `&nbsp;`,
is shown as its character. That happens once and never in code.

At most 12 levels of blocks inside blocks are mapped, `maxDepth`, and at most 12 of inline content inside inline
content. What lies deeper is shown as its source. When `marked` or the mapping throws, also for a stack that ran out,
the whole text is one code block. It is one too, and `marked` never reads it, when `cellBound` in `cells.ts` counts more
than 20,000 table cells that the text could hold, `maxCells`. The same holds when falling quotes would cost `marked` too
much work. A run of lines between blank lines has a fall when one of its lines is not sure to open as many quotes as a
line above it can open. Such a run costs its length times 2 to the power of the most quote marks that one of its lines
can open. `quoteWork` in `quotes.ts` adds up these costs, and more than 1,000,000 is too much, `maxQuoteWork`. These two
checks bound the memory of `marked` as well as its time. Other hostile texts pass them, such as thousands of nested
marks, and the times of the queue end their reading.

`linkOf` in `links.ts` reads the address of a link with `URL`. The character references above are decoded in the address
before that.

- An address with the protocol `https:` is a link that opens in a new tab, with `rel="noopener noreferrer"`. It leads to
  the address as the browser asks for it, so a host of another alphabet shows in its plain form.
- Behind the words stands that address. It is left out when the words are the address. A link around a picture always
  shows its address.
- Any other address is no link. Its words and that address, as the text has it, are shown the same way.

`pictureAddress` in `pictures.ts` shows a picture only when it names a file of the run whose id and names `cade-markdown`
got, with or without a leading `pictures/`. The address of the picture is then `/api/runs/<id>/pictures/<name>`. Any
other picture is a sentence that says it is not shown, with its words. Only the document of an agent has a run, so the
spec, a comment and the text of a pull request show no picture.

#### Diagrams

`cade-diagram` in `src/app/markdown/diagram.ts` shows a block of the language `mermaid`, and `draw` in `mermaid.ts`
hands its text to a Web Worker that runs `drawing.ts`. Mermaid 13 runs in that worker only, and the page imports nothing
of it. It draws flowcharts, sequence diagrams, state diagrams, class diagrams and entity relationship diagrams. The
package of the flowchart also draws a text that starts with `swimlane`. Any other kind fails.

The code of Mermaid is in the files of the worker, so none of it is in the first bundle. The first text of a worker
makes it load `@mermaid-js/mermaid-base`, call `initialize` once and register the five kinds, each with a loader of its
package.

`initialize` gets four settings.

| Setting | What it does |
|---|---|
| `securityLevel: 'stricter'` | A link or a picture address with a scheme or to another host is taken out of the drawing. A relative address and a raster `data:` picture stay |
| `theme: 'dark'` | The dark colours, unless the text chooses another theme |
| `output: { cssVariables: false }` | The colours are written into the drawing itself |
| `useMaxWidth: false` in `flowchart`, `sequence`, `state`, `class` and `er` | The drawing has its width and height in pixels. A text can set this back, and its drawing then has no size of its own |

The texts reach the worker through [the queue of a worker](#the-queue-of-a-worker). One drawing has 5 seconds, which
includes the start of the worker and the loading of Mermaid, and all drawings that wait in one go share 20 seconds. For a
text that Mermaid refuses the worker answers `null`.

The drawing is shown as a picture. `render` of Mermaid gives it as a string of SVG, which the worker sends to the page.
The component makes a `Blob` of the type `image/svg+xml` from the string and shows an `img` with a `blob:` address of
it. A browser runs no script inside a picture and lets it load nothing, and no markup of the drawing enters the page. A
picture that is wider than its column is scaled down to it. The component revokes the address when the block gets
another text and when the component goes.

While a drawing is on its way, the page shows the text of the block as code. A block that cannot be drawn keeps that
text, with the sentence "The diagram could not be drawn, so its text is shown." above it. That happens for a text with a
mistake, for another kind, for a text over a limit, for a drawing over its time, for a text that the 20 seconds leave
undrawn and for a drawing that the browser cannot show.

The files of Mermaid are loaded when a diagram first needs them.

Mermaid refuses a text of more than 50,000 characters, of more than 5,000 edges, 10,000 nodes or 100 levels of nesting,
and a drawing of more than 4,000,000 characters. A text cannot raise these limits or change the security level, but it
can choose its theme, its font and its layout. The limits of Mermaid do not bound the time, and some short texts that
pass every one of them take many seconds, such as a dense graph with the layout `swimlane`. The two times above bound
it, and the page stays usable while the worker draws.

#### The queue of a worker

`workerQueue` in `src/app/markdown/worker-queue.ts` stands between the page and a Web Worker. [Markdown](#markdown) and
[the diagrams](#diagrams) each have a queue and a worker of their own, with their own times.

- A worker gets one text at a time, in the order of the calls.
- One text has its time from the moment the worker gets it, so the time includes the start of the worker.
- All texts that wait in one go share a second time. The sum counts the time that texts spend at the worker and starts
  again at zero when no text is left.
- A text never has more than what is left of the shared time. When that is used up, every text that still waits is
  refused, and the worker does not get it.
- A text whose block is gone or has another text by its turn does not reach the worker either. When that happens to the
  text at the worker, it ends at once.
- A worker that has answered is kept for the next text. A text without an answer ends its worker, and the next text gets
  a new one. That holds for the answer `null`, for a text over its time, for a text whose block has gone or got another
  text and for a worker that cannot start or reports an error.

The builder of Angular bundles each worker apart from the page, and `tsconfig.app.json` leaves `drawing.ts` and
`reading.ts` out. `npm run build` checks these two files and what they import first with `tsc -p tsconfig.worker.json`,
which has the types of a worker. The policy allows a worker, because `script-src` is `'self'`, and a worker runs under
the policy of the answer that carries its script.

The script of a worker is loaded when a text first needs it. A new publish of the panel gives the files new names, so a
page that stayed open over it cannot load a file that it does not have yet. A text that needs such a file gets no answer
until the page is loaded again.

### The read side

`PostgresPanelQueries` in `src/Cade.Adapters.Postgres/Panel/` implements `IPanelQueries`, and `AddPostgres` registers
it. It writes nothing and takes no lock on a row. It is apart from the task queue and the ledgers, so a change of a page
cannot change a rule of the queue. The rows are records in `src/Cade.Application/Panel/` and hold domain types. The
stored spans come through the second port, `ISpanQueries`, see [Reading spans](telemetry.md#reading-spans). The third
port, `IStatisticsQueries`, gives the facts of the Statistics page, see
[What the Statistics page reads](database.md#what-the-statistics-page-reads), and
[the route of the Statistics page](#the-statistics-page) sums them. The fourth port, `ICommandQueries`, gives the command
that was sent for a task, the text of a sent form and the notes of a task, see
[What is read of commands](#what-is-read-of-commands). The fifth port, `IRepositoryCopyQueries`, gives the repositories
and items of the [repository copy](repository-copy.md#the-read-port) and the last [action of an item](#actions-of-an-item).

A read that needs more than one statement and compares their results runs them in one `REPEATABLE READ` transaction, so
all of them see the database as it was at one moment. That is so for the nights, for what waits, for one task and for the
facts of the Statistics page. The evidence of a failed task is read after that transaction has ended.

### The lists

| Method | What it returns | Read from |
|---|---|---|
| `ListActiveAsync` | the tasks in `queued`, in a leased state or in `delivering`, the one that entered its state first comes first | `tasks` and `issues` |
| `ListWaitingAsync` | everything that waits for the owner, the longest wait first, see [What waits for the owner](#what-waits-for-the-owner) | `tasks`, `issues`, `runs`, `decisions` and `findings` |
| `ListRunsAsync` | the runs that started at or after a time, the newest first | `runs`, with `tasks`, `issues` and `jobs` |
| `ListNightsAsync` | the jobs of the newest nights, one for each repository of a night, the newest night first, each with its runs and findings, the oldest first | `jobs`, `runs`, `findings` and `issues` |
| `ListTasksAsync` | the tasks whose state changed last by `tasks.state_since`, the last change first | `tasks`, `issues`, `runs` and `decisions` |
| `ListTasksAmongAsync` | those of the given tasks that exist, in the order of `ListTasksAsync` | `tasks`, `issues`, `runs` and `decisions` |
| `FindTaskAsync` | one task with its text, every run of it, the oldest first, and the text of its pull request, or null | `tasks`, `issues`, `runs`, `decisions` and `outbox_actions` |
| `FindOpenMergeDecisionAsync` | the `merge` decision of a task that has no answer yet, in whatever state the task is, or null | `decisions` and `runs` |
| `FindRunAsync` | one run, or null while it works, because its row is written when it ends | `runs`, with `tasks`, `issues` and `jobs` |
| `EndedAmongAsync` | those of the given runs that have a row | `runs` |

`ListTasksAsync`, `ListTasksAmongAsync` and `ListNightsAsync` send the same number of statements however many rows they
return.
`ListWaitingAsync` sends one more for each task in `needs_human`, through `IRunEvidenceStore.ReadAttemptAsync`.

- `ActiveTaskRow.HasLiveLease` is true while `lease_expires_at` is after the `now()` of the database.
- `NightRow.CostUsd` adds up the costs of the rows in `runs` that belong to the job, and a row without a cost counts as
  zero. `jobs.cost_usd` is not read, because it also holds the budget of every run that reported no cost.
- `TaskRow` counts the runs of its task and adds up the costs that are known. It also tells the kind of the newest run,
  whether the checks of that run failed, the decision of its verdict and whether the task has an open split.
- `RunRow` takes the report of the checks, the verdict, the question and whether there is a split from `runs.result`, see
  [Result document](database.md#result-document). `RunEvidenceCodec` reads the report and the verdict.
- `RunRow.Document` says how the [document of the agent](run-records.md#the-document-of-an-agent) ended, as
  `runs.document` holds it. It is null for a run without a document.
- `TaskDetail.PullRequestText` is the text of the newest done `open_pull_request` action of the task, by
  `outbox_actions.updated_at` and then by its id, and null for a task without one. An update of the pull request is an
  action of the same type. An edit that a person made on GitHub is not read.
- The repository of the run of a task comes from `tasks.repo` and the one of a job from `jobs.repo`.
- `NightRow.IsWindowOver` is true once the end of the window plus the given time limit of a run has passed, by the clock
  of the database. The panel gives the [night run limit](#the-night-run-limit). `ListNightsAsync` counts nights by their
  date, so two repositories of one night count once.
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
| `Merge` | the task is `delivered` and its pull request is open | the task, and of its open `merge` decision the category, the proposal, its time, the reasons of the verdict of its run and `reviewed_sha`, the commit that the reviewer read |
| `Split` | the task is in `awaiting_decision` and has an open `approve_split` decision | the task and the children of the split in the payload of that decision |
| `HeldChange` | the task is in `awaiting_decision` and has no such decision | the task |
| `Finding` | a finding has an open `file_finding` decision | the finding with its repository, the reason of the triage, and its issue once the outbox has created it |

A task carries its state reason. A task without a stored question and a task without a merge decision are still listed. A
task has been waiting since `state_since` and a finding since the `proposed_at` of its decision. An open decision of a
task in another state is not listed, because a closed issue leaves such a row behind.

### What is read of commands

`ICommandQueries` in `src/Cade.Application/Ports/Panel/ICommandQueries.cs` has three reads. `PostgresCommandQueries` in
`src/Cade.Adapters.Postgres/Panel/Commands/` implements them, and `AddPostgres` registers it. It writes nothing and takes
no lock on a row, and each read is one statement. `GET /api/decisions` calls `LastSentAsync` once for the keys of all its
task cards, `GET /api/tasks/{key}` calls `LastSentAsync` and `ListNotesAsync`, and the
[command route](#commands-and-the-stop) calls `LastSentAsync` and `FindCommandTextAsync`.

`LastSentAsync` takes the keys of tasks and answers with at most one `SentCommand` for each of them.

- It is read from the row of `outbox_actions` with the highest `seq` among the rows of the task that count.
- A row counts when its type is `post_command`, its `attempt` is the attempt of the task and its `created_at` is not
  before the `state_since` of the task. So a command of an earlier attempt or waiting period is not read.
- A task without a row that counts is not in the answer.

Each case of `SentCommand` in `src/Cade.Application/Panel/Commands/SentCommand.cs` carries the kind and the number of the
payload, and `ChangedAt`, which is the `updated_at` of the row.

| `status` of the row | Case | What it carries besides |
|---|---|---|
| `pending` | `Waiting` | nothing |
| `done` | `Posted` | `Comment`, the `commentId` of `result` |
| `failed` or `skipped` | `NotSent` | `Error`, the `last_error` of the row |

A stop or another failed action of the attempt skips a row. `Error` is then the error of its last try, or null when it had
none.

`FindCommandTextAsync` takes the key of a task, an attempt and the purpose of a form, which is `form-<id>`.

- It answers with the `text` of the payload of the `post_command` row that has the
  [idempotency key](outbox.md#idempotency-keys) of those three.
- The row is read in every status.
- Without such a row the answer is null.

`ListNotesAsync` takes the key of one task and answers with the notes of every attempt, as `TaskNote` in
`src/Cade.Application/Panel/Commands/TaskNote.cs`.

| Case | One for | `At` | `Text` |
|---|---|---|---|
| `FromCade` | each `done` `post_comment` row of `outbox_actions` whose `task_id` is the task or whose `issue_id` is the issue of the task | the `updated_at` of the row | the `body` of the payload |
| `FromOwner`, which carries the command | each row of `owner_commands` of the task | `commented_at`, a time of GitHub | the `argument`, empty for a command without one |

The notes are ordered by the clock of the database, the oldest first. That is `updated_at` for a note of CADE and
`applied_at` for a line of the owner. So a difference between the clocks of GitHub and of the database cannot put a
reply above its command.

A payload that cannot be read, a command word that no name knows and a `done` `post_command` row without a `commentId`
throw `StoredDataException` with the table and the key of the row.

### Which run is live

The run events of [Run events](run-events.md#reading-the-stream) can be incomplete, and an event can be lost. So Postgres
decides what is live, and an event alone makes nothing live. `LiveRuns.Of` in `src/Cade.Application/Panel/LiveView/LiveRuns.cs`
takes one run of the log, all runs of the log, the runs that have a row, the active tasks and the nights. It answers with
a `RunLiveness`. The first rule that fits decides.

1. A run that has a row is `Ended`.
2. A run whose start the log does not hold is `Interrupted`.
3. A run of a task is `Live` when the task is active in a leased state with a live lease, its attempt is the attempt of
   the start, and no other run of the log for the same task and attempt started later. Otherwise it is `Interrupted`.
4. A run of a job is `Live` when the nights hold the job without an outcome and its `IsWindowOver` is false, so it stays
   live until the end of the window plus the [night run limit](#the-night-run-limit). Otherwise it is `Interrupted`.

A working worker renews the lease of its task, so an expired lease means that nobody works on the task. A worker that
died leaves the task in a leased state, and only the time of the lease tells.

### The night run limit

A night without an outcome counts as running until the end of its window plus the night run limit. `NightRunLimit` in
`src/Cade.Panel/Api/Settings/NightRunLimit.cs` gives it as the longest of `Cade:Panel:NightRunLimitSeconds` and of the
time limits of the sweep and the triage that are [in force](role-settings.md#the-values-in-force). So the key is the
lower bound. A night role without a recorded default adds nothing, also when it has a row.

`/api/now`, `/api/agents`, `/api/nights`, `/api/tasks/{key}` and `/api/runs/{id}` read the limit once for a request,
through `ListDefaultsAsync` and `ListNewestAsync` of `IRoleSettingsStore`. So a saved time limit holds from the next
request. A run keeps the values that it started with. So after a time limit was lowered, the night run limit can be
shorter than the time limit of a run that still works.

### The API

`PanelEndpoints` in `src/Cade.Panel/Api/PanelEndpoints.cs` maps these fourteen `GET` routes and four `POST` routes, which
are the two of [Commands and the stop](#commands-and-the-stop), the one of [Actions of an item](#actions-of-an-item) and
the one of [The save of the settings](#the-save-of-the-settings).
The handler of a `GET` route only reads. It is in the folder of its page
under `src/Cade.Panel/Api/`, for example `NowEndpoints` in `Now/`. The two [routes of a document](#the-routes-of-a-document)
and the three [routes of the repositories](#the-routes-of-the-repositories) belong to no page. `AgentDocumentEndpoints`
in `AgentDocuments/` handles the first two and `RepositoriesEndpoints` in `Repositories/` the other three.
`SettingsEndpoints` in `Settings/` handles the [route of the settings](#the-route-of-the-settings) and the
[save of the settings](#the-save-of-the-settings), and [the page Settings](#the-page-settings) calls both. The log in the
table is the `RunEventLog`.

| Route | Answers | Built from |
|---|---|---|
| `/api/now` | `liveEvents`, `brokerConfigured`, the tasks on the line, the number of things that wait and one line for each repository of the newest night | `ListActiveAsync`, `ListNightsAsync` of one night, `ListWaitingAsync`, the log with `EndedAmongAsync`, `IRunEventSource.IsReachable` and `IsConfigured`, and the [night run limit](#the-night-run-limit) |
| `/api/decisions` | one card for each thing that waits for the owner, the longest wait first, a card of a task with its [offer of commands](#the-offer-of-commands), a merge card and a card of a finding with [what its item takes](#what-an-item-takes) | `ListWaitingAsync`, `ListItemsAmongAsync` and the `LastSentAsync` of both `ICommandQueries` and `IRepositoryCopyQueries` |
| `/api/agents` | the runs of the last seven days with the lines of their checks, the live ones first and then the newest first | `ListRunsAsync`, the log with `EndedAmongAsync`, `ListActiveAsync` and `ListNightsAsync`, `ListTasksAsync` for the task of a run without a row, and the [night run limit](#the-night-run-limit) |
| `/api/nights` | the last fourteen nights with their runs, findings and timeline | `ListNightsAsync`, the log, `ListTracesAsync` and the [night run limit](#the-night-run-limit) |
| `/api/tasks` | the 500 tasks whose state changed last | `ListTasksAsync` |
| `/api/tasks/{key}` | one task with its text, its attempts, each with its timeline, its offer of commands, its [notes](#notes-and-what-can-be-stopped) and the text of its pull request, or 404 | `FindTaskAsync`, the log, `ListTracesAsync`, `LastSentAsync`, `ListNotesAsync` and the [night run limit](#the-night-run-limit) |
| `/api/runs/{id}` | one run with its task and what the log holds of it, or 404 | `FindRunAsync` and the log, `FindTaskAsync` or `ListTasksAsync` for the task, and the [night run limit](#the-night-run-limit) |
| `/api/statistics/{period}` | the numbers of a period, see [The Statistics page](#the-statistics-page), or 404 | `IStatisticsQueries.ReadAsync` |
| `/api/runs/{id}/document` | `text` and `pictures` of the kept copy of the [document of a run](#the-routes-of-a-document), or 404 | `FindRunAsync` and `IAgentDocumentStore.FindCopy` |
| `/api/runs/{id}/pictures/{name}` | the bytes of one picture of that copy, or 404 | `FindRunAsync` and `IAgentDocumentStore.FindPicture` |
| `/api/repositories` | the repositories that have a copy, see [The routes of the repositories](#the-routes-of-the-repositories) | `IRepositoryCopyQueries.ListRepositoriesAsync` and `ListWaitingAsync` |
| `/api/repositories/{owner}/{name}/lists/{list}/{state}` | one list of one repository, or 404 | `ListRepositoriesAsync`, `ListItemsAsync` and `ListTasksAmongAsync` |
| `/api/repositories/{owner}/{name}/items/{number}` | one item with its text, [what it takes](#what-an-item-takes) and its offer of commands, or 404 | `FindItemAsync`, `ListTasksAmongAsync`, `FindOpenMergeDecisionAsync` and the `LastSentAsync` of both `IRepositoryCopyQueries` and `ICommandQueries` |
| `/api/settings` | the values of the five agent roles and their last changes, see [The route of the settings](#the-route-of-the-settings) | `ListDefaultsAsync`, `ListNewestAsync` and `ListChangesAsync` of `IRoleSettingsStore` |

An answer is a record in a folder under `src/Cade.Panel/Api/` whose name ends in `Dto`, made of strings, numbers,
booleans, dates and other such records. A name is written in camelCase and a time in ISO 8601 in UTC. A state, a kind
and an outcome are the words of their name tables. A member without a value is written as `null`. A link to GitHub is
built by `GitHubLinks` from the repository and the number that Postgres holds. A picture of a document is the one answer
that is no such record, because it is sent as its bytes.

`pullRequestText` of `/api/tasks/{key}` is the newest text that CADE sent for the pull request of the task, which is
`TaskDetail.PullRequestText` of [The lists](#the-lists). It is null for a task without one.

### The routes of a document

The two routes serve the copy that CADE keeps of a [document of an agent](run-records.md#the-document-of-an-agent). The
copy stands in the folder `document` beside the file that `runs.record_path` names. So the panel needs no setting for the
data folder of the worker, but it must be able to read that folder. Neither route opens the handoff folder.

`/api/runs/{id}/document` answers `text`, the text of the copy, and `pictures`, the names of its pictures in ordinal
order.

`/api/runs/{id}/pictures/{name}` answers one picture. Its content type is `image/png`, `image/jpeg`, `image/gif` or
`image/webp`, as the first bytes of the file say, and no other. The picture and every 404 of this route carry
`Cross-Origin-Resource-Policy: same-origin`, so that a page of another origin can neither show a picture nor tell from
the answer whether it exists.

Both routes answer 404 in these cases.

- `id` is no run id.
- No row holds the run.
- The `document` of the row is not `kept`.

The route of the text also answers 404 when the text of the copy is not there, cannot be read, is a link, has no byte or
is over the limit of a text.

The route of a picture also answers 404 in these cases.

- `name` is no `PictureName`.
- The file is not there, cannot be read, is a link, has no byte or is over the limit of a picture.
- The first bytes of the file name no format that fits the ending of its name.

### The routes of the repositories

Three routes answer from the [repository copy](repository-copy.md), and `RepositoriesEndpoints` in
`src/Cade.Panel/Api/Repositories/` handles them. [The page Repositories](#the-page-repositories) asks for them.
`{owner}/{name}` names a repository in any case.

`/api/repositories` answers `repositories`, one for each repository that has a copy, in the order of their names.

| Member | Meaning |
|---|---|
| `repository`, `branch` | The repository as the copy spells it and its base branch |
| `openIssues`, `openPullRequests` | How many open items of each kind the copy holds |
| `decisionsWaiting` | How many of the things that [wait for the owner](#what-waits-for-the-owner) belong to the repository |
| `readAt`, `failedAt`, `failure` | When the last reading started, and when and why a reading failed, or null |

`/api/repositories/{owner}/{name}/lists/{list}/{state}` answers `items` and `cut`. `list` is `issues` or `pulls`, and
`state` is `open` or `closed`, where `closed` holds the merged pull requests too. The items come by number, the highest
first, at most `RepositoriesEndpoints.ItemsListed`, which is 500. `cut` is true when the copy holds more.

| Member of an item of a list | Meaning |
|---|---|
| `number`, `title`, `labels`, `changedAt` | As the copy holds them |
| `kind`, `state` | The words of `RepositoryItemKindNames` and `RepositoryItemStateNames` |
| `finding` | True for an issue of a finding |
| `task` | The line of the task of the item, as `/api/tasks` has it, or null |

`/api/repositories/{owner}/{name}/items/{number}` answers one item.

| Member | Meaning |
|---|---|
| `line` | The item as a list has it |
| `repository`, `url` | The repository and the address of the item on GitHub |
| `text` | The text of the item |
| `author` | The login of the account that opened it |
| `openedBy` | `cade` for a pull request with a task and for an issue of a finding. Otherwise `you` when the owner of the copy opened it and `other` when not |
| `pullRequest` | `headBranch`, `baseBranch`, `head`, `draft` and `checks`, which is a word of `CommitChecksStatusNames` or null when the checks of the head are not read. It is null for an issue and for a pull request that was never read with its detail |
| `repositoryLabels` | The labels of the repository without the six labels of CADE, compared without regard to case. `line.labels` holds every label of the item |
| `offer` | [What the item takes](#what-an-item-takes) |
| `commands` | [The offer of commands](#the-offer-of-commands) of the task of the item, or null |

All three routes answer 404 when `{owner}/{name}` is no `RepositoryId`. The route of a list also answers 404 for another
word in `{list}` or `{state}` and for a repository without a copy. The route of an item answers 404 when the copy has no
such item.

### The route of the settings

`/api/settings` answers the values that each agent role runs with, see [Role settings](role-settings.md), and
`SettingsEndpoints` in `src/Cade.Panel/Api/Settings/` handles it. This route only reads, and
[The save of the settings](#the-save-of-the-settings) has the route that stores a change.

| Member | Meaning |
|---|---|
| `recorded` | True when the database holds the defaults of all five roles, which the worker [records at its start](role-settings.md#the-start-of-the-worker) |
| `roles` | One entry for each role, in the order writer, reviewer, planner, sweep and triage. Empty while `recorded` is false |
| `models` | `RoleValueChecks.OfferedModels` |
| `efforts` | `RoleValueChecks.EffortLevels` |
| `changes` | The last `SettingsWords.ChangesListed` rows of all roles, which is 20, the newest first |

| Member of an entry of `roles` | Meaning |
|---|---|
| `role` | The stored word of the role, as `AgentRoleNames` gives it |
| `model`, `effort`, `maxTurns`, `maxBudgetUsd`, `timeoutSeconds` | [The values in force](role-settings.md#the-values-in-force), from the default of the role and its newest row |
| `basis`, `changedAt` | The id and the time of the newest row of the role, also when that row is not used. Null without a row |
| `fileModel` | The model of the default of the role |
| `refusal` | Null unless the newest row breaks [the rule](role-settings.md#the-rule). Then it is the sentence of the first broken value |

The sentence of `refusal` reads `The {role}'s {noun} {rule}.`, such as
`The reviewer's model must be one of the offered models.`. `{rule}` is the clause of the rule. The nouns are `model`,
`effort`, `number of turns`, `budget in USD` and `time limit in seconds`, and `SettingsWords` holds them.

An entry of `changes` is one stored row with `id`, `role`, the five values and `changedAt`. It holds the values as they
are stored, also when the rule refuses them.

### The save of the settings

`POST /api/settings` stores new values for one or more agent roles, and `SettingsEndpoints` handles it too. It writes
rows of `role_settings`, see [Role settings](role-settings.md#the-save). The panel has no sign-in, so every program of
the machine that reaches the port can send it. The route needs the own origin and host, see [A request](#a-request). A
refusal of the route has the body `{"error": "<words>"}`.

The body is `{"roles": [...]}` with one entry for each role that the sender saves.

| Member of an entry | Meaning |
|---|---|
| `role` | The stored word of the role |
| `basis` | The id of the newest row of the role that the sender read, which is the `basis` of the [route of the settings](#the-route-of-the-settings). Null or absent for a role without a row |
| `model`, `effort` | The model and the effort level |
| `maxTurns`, `maxBudgetUsd`, `timeoutSeconds` | The turns, the budget and the time limit as numbers |

The route gives the first of these eight answers that fits. A refusal stores nothing, whatever the other roles of the
body hold.

| Step | Case | Status | `error` |
|---|---|---|---|
| 1 | no body, no `roles`, an empty list, an entry that is null, a `role` that is no stored word or a role twice | 400 | `This request did not come from a page of the panel.` |
| 2 | one of the five values of a role is null or absent | 400 | such as `The writer's budget in USD is missing.` |
| 3 | `maxTurns` or `timeoutSeconds` is no whole number or does not fit an `int` | 400 | such as `The writer's number of turns must be a whole number of at most 2147483647.` |
| 4 | the database does not hold the defaults of all five roles | 409 | `The worker has not recorded its settings yet. Start the worker once, then save again.` |
| 5 | a value breaks [the rule](role-settings.md#the-rule) of a row, with the model of the default of its role | 400 | such as `The writer's budget in USD must be above 0.` |
| 6 | every role of the body holds its values in force already and none has a row that is not used | 204 | none, and nothing is stored |
| 7 | `RecordAsync` returns `Outdated` | 409 | `The writer's settings changed after this page read them. Check them and save again.` |
| 8 | `RecordAsync` returns `Written` | 204 | none |

`SettingsDrafts` holds steps 1 to 3 and reads no database. Each of the steps 2, 3 and 5 goes through the roles in the
order of the body, and inside a role through the values in the order of the rule. A step goes through every role before
the next step starts. The sentences of these three steps have the form of `refusal`.

Step 6 drops each role whose values equal its values in force, unless its newest row is not used. `RecordAsync` gets the
other roles, each with the `basis` of the body. So the `basis` of a dropped role is not compared with anything.

A body that is not empty and is no JSON, or that holds a word where a number belongs, gets 400 without an `error`. A
content type that is not JSON gets 415. The framework gives both answers.

### Runs without a row

`HeldRuns` in `src/Cade.Panel/Api/Runs/HeldRuns.cs` judges the runs of the log against Postgres with
[the rule for a live run](#which-run-is-live). It reads the log first, then the active tasks and the nights, and
`EndedAmongAsync` last, so a run that has ended in between is not shown as live. `/api/agents`, `/api/nights` and
`/api/tasks/{key}` read the rows of the runs after that, and a run that has a row is shown from its row. For that
`/api/nights` reads the nights a second time and answers from that read. `/api/nights` and `/api/tasks/{key}` read the
spans after those rows. `/api/runs/{id}` reads the row last.

- A run without a row has the status `live` or `interrupted`, the kind and the model of its start, and `null` where only
  a row knows the value.
- A run whose start the log does not hold is interrupted. Its kind and role come from the form of its id, and its start
  time is the one of the first event that is held. It names no task, job, attempt or model.
- The task of such a run is looked for among the active tasks and then among the 500 tasks whose state changed last. When
  neither holds it, the task is `null`.
- `/api/agents` leaves out a run of the log that started more than seven days ago.
- `/api/nights` adds the runs of a job without a row, live or interrupted, to the runs of that job. A run whose start the
  log does not hold names no job, so no night lists it.

### The rules of the answers

The role of a run is `writer` for the kinds `implement` and `fix`, `reviewer` for `review`, `planner` for `plan`, and
`sweep` and `triage` for theirs. `verdict` is the approval of the verdict of a review. `asked` is true for a run that
holds a question and `proposedSplit` for one that holds a split. `wentWrong` is `RunOutcome.WentWrong` for a run with a
row, true for an interrupted run and false for a live one.

A run that holds the report of its checks is followed by a line with the role `checks`. Its id is the one of the
verifier run, or the id of the run with `/checks` when the report has none. It starts at `verifiedAt`, its outcome is
`passed` or `failed`, and its reason is the first failed rung with its summary. Its kind, model, duration, cost, turns
and tool calls are `null`.
The report and `verifiedAt` are written together, so a run that holds a report without `verifiedAt` is broken data and
throws `StoredDataException`.

The `step` of a task is its place on the line of the pages, from 0 for the queue to 5 for the delivery, and 6 once the
task left the line.

| State | Step |
|---|---|
| `queued` | 0 |
| `running`, `fixing`, `awaiting_answer` | 1 |
| `verifying` | 2 |
| `reviewing` | 3 |
| `gated` | 4 |
| `delivering`, and `delivered` with an open pull request | 5 |
| `closed`, and `delivered` otherwise | 6 |
| `awaiting_decision` | 1 with an open split, otherwise 4 |
| `needs_human` | By the newest run of the task. 0 without one, 2 when it holds a failed report, 5 when it is a review that approved, 3 when it is another review and 1 otherwise |

- `waitsFor` is the kind of the card that Decisions shows for the task, or `null`.
- A task in `onTheLine` of `/api/now` names its `kind` with the word of `TaskKindNames`, as a task line does.
- `stateSince` of a task is the time of the last change of its state, from `tasks.state_since`. A renewal of the lease
  does not move it, and neither does a change of the merge state alone.
- `interrupted` of a task is true in a leased state without a live lease.
- A task has one entry in `attempts` for each attempt that has a run, and one for its current attempt when that is above
  0. The newest attempt comes first, and its runs and checks stand in the order of their start. `question` is the one of
  the newest run of the attempt that holds one.
- `who` of a card is the role of the run that asked for a question, `reviewer` for a merge, `planner` for a split,
  `triage` for a finding and `cade` for a failure and a held change. A question card without a stored question has
  `cade` too.
- `path` of a card is the file that a finding names, and `null` for every other card.
- A night has no cost while it has no outcome. A run gets its row only when it ends, so the sum of an open night would
  leave out the run that works. A night is interrupted when it has no outcome and its `IsWindowOver` is true.
- `hasGaps` of a run is true when a number is missing from its events. It is also true when the run has a row and the
  log holds events of it without `run-finished`, which is what a broker leaves that was away until the run had ended.
  The worker publishes that event after it saved the row, so both can hold for a moment at the end of a run.

### The timeline

Each attempt of `/api/tasks/{key}` and each night of `/api/nights` has the member `timeline`, which is null when nothing
can be drawn. `TimelineBars` in `src/Cade.Panel/Api/Timelines/TimelineBars.cs` shapes it from the stored spans and from
what still runs. `/api/tasks/{key}` calls `ListTracesAsync` once, with the ids of all runs of the task and the id of the
task. `/api/nights` calls it once, with the runs and the dates of the nights that it lists.

A timeline has `startedAt`, which is the start of its earliest bar, `durationMs`, which reaches to its latest end, and
`bars` in the order of their start.

| Member of a bar | Meaning |
|---|---|
| `lane` | `stage`, `run`, `step`, `delivery` or `night` |
| `word` | The stored name of the state, the kind, the step or the action, and `night` for a night |
| `role` | The role that the bar belongs to, or null |
| `startMs`, `durationMs` | Where the bar starts after `startedAt` and how long it is, both in milliseconds and never negative |
| `failed` | True for a piece that failed, by the rule below |
| `stopped` | True for a stopped stage, by the rule below |
| `open` | True for the piece that still runs |
| `run` | The id of the run, on a bar of the lane `run` |
| `readyMs`, `firstOutputMs` | The events `environment-ready` and `first-output` of the agent step, counted from the start of its bar |

- A span becomes a bar by its name. An `attempt` span and a span with a name that `SpanKinds` does not know become none.
- A run has the role of its kind. A step has the role of the `run` span that is its parent, and none when that span is
  not stored, which is so while its run works. The stage `verifying` has `checks`. Every other stage, a delivery and a
  night have none, and neither has a word that the panel does not know.
- A bar is failed when its span is failed and it is no stopped stage. A `verifying` stage is failed too when its
  `cade.task.next_state` is `fixing` or `needs_human`, and a step when its `cade.run.outcome` is an outcome that went wrong,
  which `RunOutcomes.WentWrong` says. A state or an outcome that its name table does not know fails nothing.
- A stage is stopped when its span is failed, it has no `cade.task.next_state` and its trace holds an `attempt` span whose
  `cade.task.state` is `lease_lost`, which is `Spans.LeaseLost`. A stop of the owner takes the lease and so does the reaper,
  and no stored fact tells the two apart later, so the stage of a lease that ran out reads the same. A stage span that
  [is not marked failed](telemetry.md#spans) after a stop is no stopped stage. The client writes "Stopped" as the
  result of a stopped stage and does not draw it as wrong.
- A trace belongs to an attempt when it holds the `attempt` span with its number or a `run` span of one of its runs. So
  the trace of a worker that died, which has no `attempt` span, is found once one of its runs has a row.
- A trace belongs to a night when it holds a `night` span with its date and its repository or a `run` span of one of its
  runs. The repository is compared without regard to case, because `jobs.repo` is in lower case and the span carries the
  configured spelling.
- A line of the checks is no run. Its time shows as the stage `verifying`.

A span is stored with the next batch after it ends, so the piece that still runs is drawn from the rows and the log. A
piece that has just ended is for a few seconds neither open nor stored, and the answers of that time have no bar for it.
An open bar ends at the moment of the answer.

- An attempt has open bars only when it is the current one of a task in a leased state with a live lease. One lies on
  `stage`, is named after the state and starts at `stateSince`. One lies on `run` for each run of the attempt that has no
  row and is `live`, from its start.
- A night has open bars while it has no outcome and is not interrupted. One lies on `run` for each `live` run of its job,
  and one on `night` starts with the earliest of the other bars. Without another bar there is none.
- A run can end between two reads, so its span is stored while its line is still `live`. Only the stored bar is drawn.
- An interrupted run without a stored span has no bar.

An attempt without stored spans, such as one from before the store was on or older than the kept days, has the timeline
null unless it has open bars, and its runs are listed as for every attempt. A night without a stored span and without a
live run has none either.

### The Statistics page

`/api/statistics/{period}` answers the numbers of a period, which is `today`, `week` or `month`, and 404 for any other
one. [The page Statistics](#the-page-statistics) asks for it. `StatisticsEndpoints` in `src/Cade.Panel/Api/Statistics/`
builds the `StatisticsWindow` of the period and reads the facts since its `Before`. `StatisticsSums` turns both into the
answer.

The query `zone` names the time zone of the browser, such as `Europe/Warsaw`. Without it, and for a name that
`TimeZoneInfo.TryFindSystemTimeZoneById` does not find, the zone is UTC.

The window of a period runs from a midnight of the zone until now. `today` starts at the last midnight, `week` six
midnights earlier and `month` 29 earlier. The window in front has the same number of calendar days. A day starts at its
first instant, so after the gap when the zone skips its midnight, and at the first of the two when it passes midnight
twice. `today` has one slot for each real hour from its midnight to the next, the hours to come too, so a day on which
the clocks move by an hour has 23 or 25 slots. `week` and `month` have one slot for each day.

| Member | Holds |
|---|---|
| `period` | the name of the period |
| `slots` | `from`, `costUsd`, `wentWell` and `wentWrong` of each slot, the earliest first |
| `totals`, `before` | `costUsd`, `runs`, `wentWrong`, `pullRequests`, `toPullRequestMs`, `answerWaitMs` and `decisionWaitMs` of the window and of the window in front |
| `roles` | `role`, `runs`, `wentWrong`, `medianMs` and `costUsd`, in the order writer, reviewer, planner, checks, sweep, triage |
| `stages` | `state`, `times`, `medianMs` and `totalMs`, in the order running, verifying, reviewing, fixing, gated |
| `pullRequests` | `number` and `decision`, which is `as-is`, `changed` or `closed` |

The table says what each number counts. `totals` and `before` count by the same rules.

| Number | Rule |
|---|---|
| A run | A row of `runs`, placed by its start. A check is no run |
| Went wrong | A run whose outcome is neither a success nor `cancelled`, which is `RunOutcome.WentWrong` |
| `runs` and `wentWrong` of the totals, `wentWell` and `wentWrong` of a slot | Counts of the runs that started in the window or in the slot. `wentWell` counts every run that did not go wrong, a cancelled one too |
| `costUsd` | The sum of the reported costs of those runs. A run without a cost counts as nothing |
| `pullRequests` of the totals | The pull requests whose opening lies in the window, each counted once, see [What the Statistics page reads](database.md#what-the-statistics-page-reads) |
| `toPullRequestMs` | The median of the opening minus `tasks.created_at`, over those pull requests |
| `answerWaitMs` | The median over the answers the owner gave in the window, each from `askedAt` of the question to `commented_at` of the answer |
| `decisionWaitMs` | The median over the merges and splits decided in the window, each from `proposed_at` to `decided_at` |
| `roles` | One row for each role with a run in the window, with its runs, those that went wrong, the median of their durations and their cost. One more row `checks` when a run has a report of its checks whose `verifiedAt` lies in the window. It counts those reports and, as went wrong, those that did not pass. Its cost is zero, and its median is over the spans of the stage `verifying` that started in the window, null without one |
| `stages` | One row for each stage with a span that started in the window |
| `pullRequests` of the answer | The last twenty decided ones, the oldest first. The period does not change them |

A median is in whole milliseconds and null when nothing was counted. The median of an even count is the mean of the two
in the middle.

### The hub

`RunEventsHub` in `src/Cade.Panel/Api/Runs/RunEventsHub.cs` is mapped to `/hub/runs`. Its one method `Follow` takes a run id
and streams `RunEventMessageDto`, first the events that the log holds and then each new one, see
`RunEventLog.FollowAsync` in [Run events](run-events.md#reading-the-stream). A member that an event does not have is left
out.

The stream of a text that is no run id ends at once. The stream of a follower that the log cut off because it fell behind
ends without an error, and the follower can call `Follow` again. A browser that cancels the stream or closes the
connection ends the follow. The end of the run does not end the stream.

SignalR logs what a stream throws as it is, and a hub filter does not see it. `Follow` therefore catches the exception
itself, logs what `FailureText` returns and ends the stream. The browser gets no detail, and `EnableDetailedErrors` stays
off.

### Commands and the stop

Two routes write a command or a stop, and `CommandEndpoints` in `src/Cade.Panel/Api/Commands/CommandEndpoints.cs` handles
both. A command is an [outbox action](outbox.md). The worker posts it as a comment of the owner, and the issue poller
applies it as it applies a comment typed on GitHub, see [Intake](intake.md#owner-commands). A stop is one call of
`ITaskQueue.StopAsync`, see [Task queue](task-queue.md#stop). The panel has no sign-in, so every program of the machine
that reaches the port can send both.

| Route | Body | When it succeeds |
|---|---|---|
| `POST /api/tasks/{key}/commands` | `attempt`, `kind`, `text` and `form` | 204, also when the same form is sent again with the same text before the task moves |
| `POST /api/tasks/{key}/stop` | `attempt` | 204 |

`attempt` is the attempt that the sender saw. `kind` is a word of `OwnerCommandKindNames`. `form` is a UUID in the form `D`
that names the filled in form, and an absent `text` counts as an empty one. Both routes need the own origin and host, see
[A request](#a-request). A refusal of a route has the body `{"error": "<words>"}`.

| Request | Case | Status | `error` |
|---|---|---|---|
| command | no attempt, a `kind` that is no stored word or a `form` that is no UUID | 400 | `This request did not come from a page of the panel.` |
| command | no task has the key | 404 | none |
| command | another attempt, or a kind that the task does not take now | 409 | `The task does not take this command now.` |
| command | another form while the sent command is `waiting` or `posted` | 409 | `The task does not take this command now.` |
| command | `CommandText.Compose` refuses the text | 400 | its reason, see [How a comment is composed](#how-a-comment-is-composed) |
| command | the task moved on between the read and the write | 409 | `The task does not take this command now.` |
| command | the same form with another text, while the task has not moved | 409 | `Your first text was already taken, so this one was not sent.` |
| stop | no attempt | 400 | `This request did not come from a page of the panel.` |
| stop | `Missing` | 404 | none |
| stop | `NotApplicable` | 409 | `There is nothing to stop. The task is no longer in work, or it is in a newer attempt.` |
| both | a body that is no JSON | 400 | none, the framework answers |
| both | a content type that is not JSON | 415 | none, the framework answers |

The command route reads the task with `FindTaskAsync`, checks the attempt and the kind, looks at the command that was sent
before, composes the comment and calls `IOutboxStore.EnqueueForTaskAsync` with the attempt and the state that it read. The
action has the type `post_command`, a `PostCommandPayload` and the purpose `form-<id>`, so a form that is sent again while
the task has not moved writes nothing new. The route then reads the stored text with `FindCommandTextAsync`. It answers 204
when that text is the comment it composed, and 409 otherwise. Before the write the route clears `Activity.Current`, see
[Telemetry](telemetry.md#the-delivery-belongs-to-the-attempt).

While the `state` of the sent command is `waiting` or `posted`, see [The offer of commands](#the-offer-of-commands), the
route takes no other form. A form that is stored already still reaches the write. Once the state is `unanswered` or
`failed`, a new form is taken. Two requests at the same instant with two form ids can both find nothing on its way, and both
are written. The later one then gets no reply.

#### How a comment is composed

`CommandText.Compose(kind, text)` in `src/Cade.Application/Intake/Commands/CommandText.cs` trims the text and gives the
comment as `CommandDraft.Ready`, or `CommandDraft.Refused` with a reason.

| Kind | An empty text | The comment |
|---|---|---|
| `answer` | refused with `Write the answer first.` | the text |
| `retry` | allowed | `/retry`, or `/retry <text>` |
| `fix` | refused with `Say what to fix first.` | `/fix <text>` |
| `approve` | the text is not read | `/approve` |
| `reject` | refused with `A rejection needs a reason.` | `/reject <text>` |

Then three checks follow in this order.

1. A comment that holds `OutboxMarker.Prefix` is refused with `The text cannot hold a marker of CADE.`
2. A comment over `OwnerComment.MaxTextBytes`, 8 KiB, is refused with `The text is too long. A comment takes 8 KiB.`
3. `OwnerComment.Parse` must read the comment as the asked kind with the same text. An answer that it reads as anything
   else is refused with `An answer cannot start with a slash, because CADE would read it as a command.` Any other mismatch
   is refused with `CADE would not read this text as the command you chose.`

#### The offer of commands

A card of `/api/decisions` and the answer of `/api/tasks/{key}` carry `commands`, a `CommandOfferDto`. It is null for a
finding and for a task without an issue, which takes no command. `CommandOffer` in
`src/Cade.Panel/Api/Commands/CommandOffer.cs` fills it.

| Member | What it holds |
|---|---|
| `attempt` | the attempt of the task, which a write sends back |
| `takes` | the words of the kinds that the task takes now, in the order `answer`, `retry`, `fix`, `approve`, `reject` |
| `number` | the issue or the pull request that a command goes to by `OwnerCommandKinds.ListeningNumber`, and the issue for a task that reads no comments now |
| `sent` | the newest command of the attempt and the waiting period, see [What is read of commands](#what-is-read-of-commands), or null |
| `retryFrom` | the time from which `retry` is offered, while a stop holds it back, and null otherwise |

`OwnerCommandKinds.Takes` says which kind a state takes. `OwnerCommandSql.Fits` reads the same rule in the transaction
that applies a command.

| Kind | The task takes it when |
|---|---|
| `answer` | it is in `awaiting_answer` |
| `retry` | it is in `needs_human` |
| `fix` | it is `delivered` and its pull request is open |
| `approve` and `reject` | it is in `awaiting_decision` with an open split |

A task that the owner stopped takes no `retry` during `OwnerStop.RetryWait`, one minute from `state_since`, because the old
run can still save its record. The wait holds in the panel only. The poller applies a `/retry` typed on GitHub without it.

`sent` carries the `kind`, a `state`, `since`, an `error` and a `url`. `since` is the `ChangedAt` of the command. While the
state is `waiting` or `posted`, `takes` is empty.

| The action | `state` | `error` | `url` |
|---|---|---|---|
| `pending` | `waiting` | null | null |
| `done` for less than `CommandOffer.PollerWait`, three minutes | `posted` | null | the comment |
| `done` for three minutes or more | `unanswered` | null | the comment |
| `failed` or `skipped` | `failed` | the `last_error` of the row, or null | null |

The `url` is built by `GitHubLinks.CommentOf` from the repository, the number in the payload and the id of the comment. It
is under `pull` for a `fix` and under `issues` for every other kind.

#### Notes and what can be stopped

`notes` of `/api/tasks/{key}` are what CADE wrote for the task, the comments of the owner that it applied and one note for
each run of the task that left a [document](run-records.md#the-document-of-an-agent). `ConversationNotes` in
`src/Cade.Panel/Api/Tasks/` puts them together. Each note has `who`, which is `cade`, `you` or `agent`, `at`, `command`,
`text` and `document`. `command` is the word of the kind for a line of the owner and null for every other note. `document`
is null for a note of CADE and of the owner.

A note of an agent stands for a run row whose `document` holds a word. Its `at` is the start of the run plus its duration,
and its `text` is empty. Its `document` holds `role`, which is the role of the kind of the run, `run`, which is the id of
the run, `attempt`, and `outcome`, which is the stored word.

The order of the notes follows three rules.

- The notes of CADE and of the owner keep the order of `ListNotesAsync`. That order comes from the clock of the database
  and can differ from the times that the notes show.
- A note of an agent stands before the first of them whose `at` is later than its own, and at the end when there is none.
- Two notes of agents with the same place keep the order of their runs, which is by their start and then by their id.

The line of a task, `TaskLineDto`, has `canStop`, which is `OwnerStop.Takes` of its state, so true for `queued` and the
leased states. It has `stoppedByOwner`, which is `OwnerStop.IsStopped` of its state and `reason`, so true for a task in
`needs_human` with the reason `OwnerStop.Reason`. `/api/tasks`, `/api/tasks/{key}` and `/api/runs/{id}` carry the line.

### Actions of an item

One route writes an action of an item, and `ItemActionEndpoints` in
`src/Cade.Panel/Api/ItemActions/ItemActionEndpoints.cs` handles it. An item is an issue or a pull request of the
[repository copy](repository-copy.md). The route stores one [outbox action](outbox.md#actions-of-an-item), and the worker
carries it out on GitHub. The panel has no sign-in, so every program of the machine that reaches the port can send one.

| Route | Body | When it succeeds |
|---|---|---|
| `POST /api/repositories/{owner}/{name}/items/{number}/actions` | `kind`, `text`, `add`, `remove`, `head`, `baseBranch` and `form` | 204, also when the same form is sent again with the same content |

`{owner}/{name}` names a repository in any case. `form` is a UUID in the form `D` that names the filled in form. The route
needs the own origin and host, see [A request](#a-request). A refusal of the route has the body `{"error": "<words>"}`.

`kind` is a word of `ItemActionKindNames`. A field that the kind does not read is ignored.

| `kind` | Type of the action | What the route reads beside it |
|---|---|---|
| `merge` | `merge_pull_request` | `head` and `baseBranch`, which must be those of the copy |
| `close_pull_request` | `close_pull_request` | nothing |
| `close_issue` | `close_issue_silently` | nothing |
| `reject_finding` | `close_issue_silently` | nothing |
| `comment` | `post_owner_comment` | `text`, which `OwnerCommentText.Compose` trims and checks |
| `change_labels` | `change_labels` | `add` and `remove`, the names of labels |
| `start` | `start_issue` | nothing |

| Case | Status | `error` |
|---|---|---|
| a `form` that is no UUID | 400 | `This request did not come from a page of the panel.` |
| no `kind`, or a word that is no kind | 400 | `The panel knows no such action.` |
| `{owner}/{name}` is no `RepositoryId`, or the copy has no such item | 404 | none |
| the item does not take the kind, and the copy does not show it as open | 409 | `The copy no longer shows this item as open.` |
| the item does not take the kind, and another action of it waits | 409 | `Another action waits for this item.` |
| the item does not take the kind for another reason | 409 | `The item does not take this now.` |
| a merge whose `head` or `baseBranch` is not that of the copy | 409 | `The pull request changed since the page showed it. Look at it again.` |
| an empty comment | 400 | `Write the comment first.` |
| a comment that holds `OutboxMarker.Prefix` | 400 | `The text cannot hold a marker of CADE.` |
| a comment above 8 KiB | 400 | `The text is too long. A comment takes 8 KiB.` |
| a comment that `OwnerComment.Parse` does not read as a `PlainComment` | 400 | `CADE would read this text as a command. A command goes through the form of its task.` |
| no name in `add` and none in `remove` | 400 | `Tick a label to add or to remove first.` |
| a name that `OwnerLabel` refuses, such as a label of CADE | 400 | `'<name>' is no label that the page can change.` |
| a name that the repository does not have | 400 | `The repository has no label '<name>'.` |
| a name in both lists | 400 | `'<name>' cannot be added and removed at once.` |
| the copy stopped showing the item as open between the read and the write | 409 | `The copy no longer shows this item as open.` |
| another action of the item was written between the read and the write | 409 | `Another action waits for this item.` |
| the same form with another content | 409 | `Your first request was already taken, so this one was not sent.` |
| a body that is no JSON | 400 | none, the framework answers |
| a content type that is not JSON | 415 | none, the framework answers |

Names of labels are compared without regard to case.

The route reads the item from the copy, its task and its last action. A form that is stored already passes although the
item takes nothing by now, which `FindSentAsync` finds by the key of the action. Its body is still checked, so a merge
that is sent again after the head or the base branch moved gets 409, and labels that the repository lost since get 400.
The key is `OutboxKeys.ForItem` of the item as the copy spells it, the type and the purpose `form-<id>`. Before the write
the route clears `Activity.Current`, as the route of the commands does.

#### What an item takes

The answer of an item carries `offer`, an `ItemOfferDto`, and so do some cards. `ItemOffer` in
`src/Cade.Panel/Api/ItemActions/ItemOffer.cs` fills it from the row of the copy, the task of the item and its last action.
The worker checks again against GitHub, so these rules only keep away a button whose action would be refused.

| Member | What it holds |
|---|---|
| `repository`, `number`, `kind`, `title` | the item |
| `finding` | true for an issue of a finding |
| `takes` | the words of the kinds that the item takes now |
| `hold` | a word of `ItemHoldNames` that says why the item takes no `merge` or no `start`, or null |
| `merge` | for an open pull request that was read with its detail the facts below, else null |
| `sent` | the last action of the item, see below, or null |

`merge` has `head`, `baseBranch`, `checks`, `gate`, `reviewReasons`, `readThisCommit` and `changesUrl`, the address of the
files of the pull request on GitHub. `gate` is the category of the open `merge` decision of the task and `reviewReasons`
are its reasons. `readThisCommit` says whether the reviewer read the head. A pull request whose task has no open `merge`
decision has no gate, no reasons and a null `readThisCommit`, which is null too when the decision names no commit.

1. An item that is not open takes nothing, and so does an item whose last action waits.
2. An open pull request takes `comment` and `change_labels`. It takes `close_pull_request` unless
   `PullRequestHolds.HeldByCade` is true for the state of its task. It takes `merge` when it has no `hold`.
3. The `hold` of an open pull request is the first of `cade_works`, for such a task, `other_account`, when the owner of the
   copy did not open it, `draft`, `checks_failed`, `checks_running` and `checks_not_read`.
4. An open night finding takes `start`, `reject_finding`, `comment` and `change_labels`. It is an open issue without a task
   and without the label `agent`, whose finding still waits for the answer of the owner.
5. Any other open issue takes `close_issue`, `comment` and `change_labels`. It takes `start` when it has no task, the owner
   of the copy opened it and it does not carry the label `agent`.
6. The `hold` of an open issue without a task is `labelled` when it carries the label `agent`, else `other_account` when
   another account opened it, and else null. An issue with a task has no `hold`.
7. An item whose task is in `awaiting_answer` takes no `comment`.

`sent` carries the `kind`, a `state`, `since`, an `error` and a `url`. It is the newest action of the item while that waits,
and for `ItemOffer.SentShownFor`, one hour, after it ended. `since` is the last write of its row. The `kind` comes from the
type, and `close_issue_silently` reads as `reject_finding` on an issue of a finding and as `close_issue` otherwise.

| The action | `state` | `error` | `url` |
|---|---|---|---|
| `pending` | `waiting` | null | null |
| `done` | `done` | null | the comment for a comment, and else the item |
| `failed` or `skipped` | `failed` | the `last_error` of the row, or null | null |

A merge card of `/api/decisions` carries `item`, the offer of its pull request, and a card of a finding that of its issue.
`item` is null for every other card and for a card whose item the copy does not have. The repository of a card is matched
without regard to case. A merge card takes the decision of its item from the list of what waits.

## Configuration

The panel reads `panelsettings.json` next to the executable and then the environment, so a `Cade__...` variable wins
over the file. The command line is read before the file, so it overrides no key that the file holds. A value that
`PanelHost.Build` is given wins over all of them, which only the tests use.

| Key | Default | Meaning |
|---|---|---|
| `Cade:Panel:Port` | `18080` | The port on the loopback address, from 1024 to 65535 |
| `Cade:Panel:NightRunLimitSeconds` | `1800` | The lower bound of the [night run limit](#the-night-run-limit), above 0. A test compares it with the timeouts of the worker |
| `Cade:Panel:ClientRoot` | empty | The folder of the built client. Empty means `wwwroot` next to the executable, and a relative path starts there too |

The panel also reads `Cade:Postgres:ConnectionString`, `Cade:Kafka:BootstrapServers`, the three keys of `Cade:Storage`
and the section `Logging`, which mean what they mean for the worker, see
[Configuration](../operations/configuration.md#settings). Of the storage it needs only the database password file.
`SharedValuesTests` keeps the connection string equal to the one of the worker and the port equal to `PANEL_PORT` of
`deploy/cade.env`.

## Failure modes

| Situation | What happens |
|---|---|
| A value of `Cade:Panel` breaks its rule | The panel prints the line of this section alone and exits with code 3, because Kestrel reads these options while the host is built. The other sections show on the next start |
| A value breaks its rule in another section that the panel reads | The panel prints one line for each such section and exits with code 3 |
| `panelsettings.json` is no JSON or cannot be read, or `postgres.env` is missing or cannot be used | The panel prints the message alone and exits with code 3 |
| The port is taken | The panel prints the message of Kestrel, which says that the address is already in use, and exits with code 3 |
| The database is away | The panel starts, and `/api/health` still answers `ok`, because neither asks the database. Every other route of the API answers 500 with `The panel could not answer the request.` |
| The reading of the run events ends with an exception | `RunEventReaderService` logs what `FailureText` returns and reads again after five seconds |
| The copy of a kept document is gone from the folder of its run or cannot be read | The [route of the file](#the-routes-of-a-document) answers 404, and the [note of the agent](#the-note-of-an-agent) says that the document is no longer in the record |
| A read of a document fails with another status than 404 or gets no answer within ten seconds | The note says "Reading the document." and the client [asks again](#the-reader-that-asks-once) five seconds later |
| A write is refused | The status and the `error` of [Commands and the stop](#commands-and-the-stop), of [Actions of an item](#actions-of-an-item) or of [The save of the settings](#the-save-of-the-settings), and nothing is written |
| No worker runs | A command is written and stays `waiting` until a worker runs its action or a stop skips it. A stop changes the task at once. An [action of an item](#actions-of-an-item) is written and waits too, and a worker that takes it after more than ten minutes refuses it. A [save of the settings](#the-save-of-the-settings) is stored for the runs that a worker starts later, and on a database where no worker recorded its values it gets 409 |
| A request throws, such as one for a file of the client folder that cannot be read | 500 with the headers of the panel, or a closed connection when the answer has started, see [A request that fails](#a-request-that-fails) |
| No broker is named | `brokerConfigured` and `liveEvents` of `/api/now` are false, no event ever comes and the page Now shows no notice |
| The named broker does not answer | `liveEvents` of `/api/now` is false and `brokerConfigured` true, the page Now shows its notice and the log stays without new events, see [Run events](run-events.md#failure-modes) |
| A stream of the hub throws | The panel logs the redacted text and ends the stream |
| A follower of the hub falls `RunEventLog.FollowerBacklog` events behind | Its stream ends after what was buffered for it |
| A poll of the client fails or gets no answer within ten seconds | The shell shows its notice, with the text of the panel when the answer holds one, and the page keeps the last answer |
| A poll of the client is answered 404 | `missing` is true and the shell shows no notice. The page of a task or a run says that there is none, and the page Statistics that there is no such period |
| The panel refuses a command of the client with a text in `error` | The [command box](#the-command-box) shows that text, and an open form keeps what was typed |
| A command of the client gets no answer within ten seconds, or a failed one without `error` | The box says "The panel did not answer. Try again." and the same request can go out again with its `form` id. When the first send had written the command after all, a send of that id writes nothing while the task has not moved. It answers 204 with the same text and 409 with another one. A form that comes back, and "Approve the split" after another `sent.since`, send a new id |
| The panel refuses an action of the client with a text in `error` | The [part that sent it](#the-buttons-of-an-item) shows that text. The question of a merge stays open while the offer still matches it, the comment box keeps its text and the picker its ticks |
| An action of the client gets no answer within ten seconds, or a failed one without `error` | The part says "The panel did not answer. Try again." and the same request can go out again. A send at the same `sent.since` keeps the `form` id. When the first send had written the action after all, such a send answers 204 with the same content and 409 with another one. A send after another `sent.since` has a new id |
| The panel refuses a stop of the client with a text in `error` | The [stop bar](#the-stop-bar) shows that text under its buttons, and the question stays open |
| A stop of the client gets no answer within ten seconds, or a failed one without `error` | The stop bar says "The panel did not answer. Try again." and the stop can be sent again |
| The panel refuses a save of the Settings page with a text in `error` | [The page](#the-page-settings) shows that text and keeps the edits |
| A save of the Settings page gets no answer within ten seconds, or a failed one without `error` | The page says "The panel did not answer. Try again." and keeps the edits. When the save was stored after all, the next answer shows its values |
| The stream of a run ends before its `run-finished` | The client follows the run again after a second |
| A worker of the client gives no answer in time, fails or cannot start | A text of [Markdown](#markdown) shows as one code block, and a [diagram](#diagrams) as its text under a sentence |
| The events of an ended run have left the topic | Its page shows the side and the path of its record |
| The client folder holds no `index.html` | A page request answers 503 with a line that names `dotnet publish` |
| The client folder does not exist at the start | Its files are not served until a restart, also when it is built later. A page request then gets the new `index.html`, and a request for one of its files gets that page too, so the browser shows nothing |
| Kestrel refuses a request itself, such as one without a `Host` header in HTTP/1.1 or with user info in it | It answers 400 without the headers of the panel |

A stored word that the code does not know, a time or a document that cannot be read and a value that its type refuses
throw `StoredDataException` with the table and the key of the row. The whole list fails, not only that row, and the
route answers 500 with the message. The words in the name of a span are the exception. A name or a word that the panel
does not know fails no answer, see [The timeline](#the-timeline).

A payload of an open split that cannot be read is reported as the table `runs` with the id of the plan run, not as the
row of the decision, because the payload is the split that the run recorded.

## Tests

| Test | What it proves |
|---|---|
| `LiveRunsTests.Postgres_decides_what_is_live` | each of the four rules and each part of a match, with rows built by hand and no database |
| `PanelHostTests.A_foreign_host_is_refused` | `127.0.0.1` and `localhost` get 200, and a foreign host and a host that only starts with `127.0.0.1` get 403 |
| `PanelHostTests.The_hub_and_a_write_need_the_own_origin` | a path under `/hub` in any case and a `POST` get 403 without the own origin, a `GET` outside the hub needs none, and the own origin is not refused |
| `PanelHostTests.Every_answer_carries_the_policy` | the health answer, the page, a script, two refused requests and a failed one carry the headers, and the policy holds no `unsafe`. The page holds the nonce of its own header and never the placeholder, also under `/index.html`, a foreign host gets no script, and the failed request gets 500 with its one line |
| `PanelHostTests.The_policy_has_exactly_this_value` | the health answer carries the whole policy as one line, with its nonce and the `ws://` address of its `Host` header |
| `PanelCompositionTests.The_panel_starts_without_the_secrets_file` | the panel starts and answers with `Cade:Storage:SecretsFile` on a path that does not exist |
| `PostgresPanelQueriesTests.Everything_that_waits_is_listed_once` | one task or finding of each case is listed once and in the order of its wait, and tasks in the other states, a merged task, a closed task with an open split and a decided filing are not. A held change with an open `merge` decision is not a split, and a question comes from the current attempt |
| `PostgresPanelQueriesTests.A_run_row_carries_its_document` | each run row of a task carries how its document ended, and a run without a document carries null |
| `PostgresPanelQueriesTests.A_task_carries_the_newest_text_of_its_pull_request` | the text comes from the done `open_pull_request` action that ended last and not from a pending one, and a task without such an action has null |
| `PostgresRepositoryCopyQueriesTests` | what the read port gives of items, their tasks, their checks and their findings, see [Repository copy](repository-copy.md#tests) |
| `RepositoriesEndpointTests.A_long_list_is_cut_at_500` | of 501 open issues the list holds 500, the highest number first, and `cut` is true |
| `RepositoriesEndpointTests.An_unknown_word_or_repository_is_not_found` | another state, another list and a repository without a copy get 404, and the known words get 200 |
| `RepositoriesEndpointTests.An_item_says_who_opened_it` | an issue of the owner is `you`, one of another account `other`, and an issue of a finding and a pull request with a task are `cade` |
| `RepositoriesEndpointTests.A_repository_counts_its_waiting_decisions` | two waiting tasks count for their repository, although they spell it in another case, and not for the other one |
| `ItemOfferTests.A_pull_request_of_the_owner_takes_a_merge_with_passed_or_no_checks` | with checks `passed` and `none` it takes `merge`, `close_pull_request`, `comment` and `change_labels` and has no `hold` |
| `ItemOfferTests.A_pull_request_is_held_by_its_first_reason` | a held task, another account, a draft and checks that failed, run or are not read each give their `hold` and no `merge`, and only the held task takes no `close_pull_request` |
| `ItemOfferTests.An_open_finding_takes_start_and_reject` | it takes `start`, `reject_finding`, `comment` and `change_labels`, and no `close_issue` |
| `ItemOfferTests.A_finding_with_the_label_or_with_an_answer_takes_no_reject` | a finding with the label `agent` is `labelled` and takes no `start`, and an answered one takes `close_issue` and `start` |
| `ItemOfferTests.An_issue_of_the_owner_without_a_task_takes_start` | it takes `start` and `close_issue` |
| `ItemOfferTests.An_issue_with_the_label_or_of_another_account_takes_no_start` | neither takes `start`, and their holds are `labelled` and `other_account` |
| `ItemOfferTests.An_issue_whose_task_waits_for_an_answer_takes_no_comment` | the kinds lack `comment` |
| `ItemOfferTests.A_closed_item_and_an_item_with_a_waiting_action_take_nothing` | neither takes a kind |
| `ItemOfferTests.A_sent_action_is_shown_for_an_hour` | a failure of 59 minutes ago is in `sent`, one of 61 minutes ago is not, and the kinds are back both times |
| `ItemActionEndpointTests.A_click_becomes_one_outbox_action` | a form sent twice, and once more after the action is done and the issue closed, answers 204 three times and writes one `close_issue_silently` with its item, no task and no `traceparent` |
| `ItemActionEndpointTests.The_same_form_with_another_text_is_refused` | it gets 409, and the stored text stays the first one |
| `ItemActionEndpointTests.A_merge_of_another_commit_is_refused` | another head and another base branch get 409 and write nothing |
| `ItemActionEndpointTests.A_merge_stores_the_commit_and_the_base_of_the_copy` | the payload holds both |
| `ItemActionEndpointTests.A_kind_that_the_item_does_not_take_is_refused` | a merge of a draft, a kind on a closed item and a second kind while the first waits get 409, each with its sentence |
| `ItemActionEndpointTests.A_comment_that_reads_as_a_command_or_holds_a_marker_is_refused` | `/retry` and a marker get 400 with their sentence and write nothing |
| `ItemActionEndpointTests.A_label_of_CADE_an_unknown_label_and_a_label_in_both_lists_are_refused` | each gets 400 with its sentence and writes nothing |
| `ItemActionEndpointTests.An_unknown_kind_a_bad_form_and_an_unknown_item_are_refused` | they get 400, 400 and 404 |
| `ItemActionEndpointTests.The_origin_rule_holds_for_the_action_route` | a foreign origin gets 403 and writes nothing |
| `ItemActionEndpointTests.An_item_answer_carries_its_offer` | a pull request with a delivered task takes `merge` with the gate and `readThisCommit`, and so it does once the task is in `needs_human` |
| `ItemActionEndpointTests.A_card_carries_what_its_item_takes` | the merge card of a pull request in the copy takes `merge`, and the one of a pull request that is not there has no `item` |
| `CommandOfferTests.A_state_offers_what_the_design_names` | each state offers its kinds, and a merged pull request, an epic without an open split and a running task offer none |
| `CommandOfferTests.A_task_without_an_issue_gets_no_offer` | there is no offer and no kind |
| `CommandOfferTests.A_retry_waits_a_minute_after_a_stop` | 59 seconds after a stop there is no `retry` and `retryFrom` is set, and at 60 seconds `retry` is offered |
| `CommandOfferTests.A_sent_command_hides_the_form_until_the_poller_had_its_time` | a `waiting` command and one posted 2 minutes 59 ago leave `takes` empty, and after 3 minutes or a failure the kinds are back |
| `CommandOfferTests.A_fix_goes_to_the_pull_request` | the number is the pull request and the link of the comment is under `pull` |
| `CommandEndpointTests.A_command_becomes_one_outbox_action` | a form sent twice answers 204 twice and writes one `post_command` with its key, its payload and no `traceparent` |
| `CommandEndpointTests.The_same_form_with_another_text_is_refused` | a form that is sent again with another text gets 409, and the stored text stays the first one |
| `CommandEndpointTests.Another_form_waits_while_a_command_is_on_its_way` | while a command is `waiting` or was posted two and a half minutes ago, another form gets 409 and writes nothing, and `takes` is empty. After `CommandOffer.PollerWait` another form gets 204 and writes a second action |
| `CommandEndpointTests.A_command_the_task_does_not_take_is_refused` | an older attempt, a kind of another state and a task without an issue get 409 and write nothing |
| `CommandEndpointTests.A_text_the_poller_would_misread_writes_nothing` | an empty answer and the answer `/retry` get 400 with their reason |
| `CommandEndpointTests.A_request_that_no_page_sends_is_refused` | an unknown kind and a form that is no UUID get 400 |
| `CommandEndpointTests.A_stop_parks_the_task_once` | the first stop answers 204 and parks the task, the second answers 409 |
| `CommandEndpointTests.A_stop_of_another_attempt_changes_nothing` | the row of the task stays as it was |
| `CommandEndpointTests.A_write_needs_the_own_origin_and_host` | both routes refuse a foreign origin, a missing origin and a foreign host and write nothing, and take the own ones |
| `CommandEndpointTests.A_body_that_is_no_json_or_names_no_attempt_answers_400` | both routes answer 400 and write nothing, also for a task at attempt 0 |
| `CommandEndpointTests.The_answers_carry_the_offer_and_the_notes` | the card and the task carry the offer with a `waiting` command, the task also its note and `canStop` |
| `PostgresCommandQueriesTests.The_sent_command_is_the_newest_of_the_attempt_and_the_waiting_period` | of two commands of the attempt and the waiting period the newer one is read, and a command of an earlier attempt and one written before `state_since` are not, although each of them has a higher `seq` |
| `PostgresCommandQueriesTests.A_task_without_a_command_is_not_in_the_answer` | a task whose only action is a comment has no entry |
| `PostgresCommandQueriesTests.A_failed_or_skipped_command_is_not_sent` | both statuses are read as `NotSent`, and the failed one carries its error |
| `PostgresCommandQueriesTests.A_posted_command_carries_the_id_of_its_comment` | a `done` row is read as `Posted` with the `commentId` of its result |
| `PostgresCommandQueriesTests.Notes_are_what_cade_posted_and_what_the_owner_sent_in_order` | a comment of the task, a command and a comment under the issue come in the order of the database clock, although the command was written before the first comment, and a pending comment is not listed |
| `TimelineAnswerTests.An_attempt_shows_its_stages_runs_steps_and_deliveries` | the bars come by start with their offsets and lengths in milliseconds, the timeline starts with the first stage and not with the `attempt` span, a run and its steps have its role, a failed delivery, a `verifying` stage that led to `fixing` and a step that found a secret are failed, and the id of the run and the two events of the agent step are on their bars |
| `TimelineAnswerTests.A_running_attempt_shows_its_finished_stages_and_the_open_one` | the stored bars of a task in `reviewing` are followed by one open bar of that stage, which is longer on a second read, and a `verifying` stage that led to `reviewing` is not failed. `TimelineBars` draws a live run as one open bar with its id, and only the stored bar once the span of the run is stored |
| `TimelineAnswerTests.An_attempt_without_spans_has_no_timeline` | a task and an earlier attempt without spans have null, and the attempt that has spans does not give its bars to another |
| `TimelineAnswerTests.A_trace_without_its_attempt_span_is_found_through_its_run` | the trace is drawn, a trace without a run of the task is not, a step without a stored run and an unknown run kind have no role, and a span of an unknown name is no bar |
| `TimelineAnswerTests.A_night_is_found_whatever_the_case_of_its_repository` | the night span with another spelling of the repository is drawn, and those of another repository and of another date are not |
| `StatisticsAnswerTests.The_sums_are_what_the_rows_say` | the totals of a week, its two slots with runs, the rows of the roles with their medians, the rows of the stages and the decided pull requests, the oldest first, are what the seeded rows say, and a failed check is in the row `checks` and not in the totals |
| `StatisticsAnswerTests.A_day_ends_at_midnight_of_the_zone` | a run at 23:30 UTC belongs to the day before in UTC and to the day itself in `Europe/Warsaw` |
| `StatisticsAnswerTests.An_unknown_zone_counts_in_utc` | a zone that does not exist gives the slots and the totals of UTC |
| `StatisticsAnswerTests.The_route_answers_a_period_and_knows_no_other` | `week` answers 200 with no run on an empty database, and `year` answers 404 |
| `SettingsEndpointTests.Without_a_start_of_the_worker_no_role_is_shown` | on an empty database `recorded` is false and `roles` is empty, and `models` and `efforts` are still filled |
| `SettingsEndpointTests.The_answer_shows_the_file_until_a_row_exists` | five roles come in their order, each with the values and the model of its default and no `basis`, `changedAt` or `refusal` |
| `SettingsEndpointTests.The_answer_shows_the_newest_row_of_a_role` | the planner has the values, the id and the time of its second row and keeps the model of its default as `fileModel`, and `changes` holds both rows, the newest first |
| `SettingsEndpointTests.A_row_that_breaks_the_rule_is_shown_as_not_used` | a row with a model that is not offered leaves the reviewer the values of its default, with the id and the time of the row and the sentence of the refusal |
| `SettingsEndpointTests.A_save_stores_one_row_for_each_changed_role` | a save of the writer with another budget and of the sweep with its values in force answers 204 and stores one row, of the writer, which the route of the settings shows with its id as `basis` |
| `SettingsEndpointTests.A_refused_value_stores_nothing` | a broken or missing value of the writer gets 400 with its sentence, and the valid change of the reviewer before it is not stored either |
| `SettingsEndpointTests.A_body_that_no_page_sends_is_refused` | `{}`, an empty list, the role `checks` and the writer twice get 400 and write nothing |
| `SettingsEndpointTests.A_save_before_the_worker_recorded_its_values_is_refused` | on a database without defaults a save gets 409 and writes nothing |
| `SettingsEndpointTests.A_save_from_an_old_page_is_refused` | a save with a null `basis` for a role that has a row gets 409, and that row stays the only one |
| `SettingsEndpointTests.The_same_save_sent_twice_stores_one_row` | both sends answer 204, and one row is stored |
| `SettingsEndpointTests.The_model_of_the_file_is_taken_though_no_list_offers_it` | a model that only the default of the writer names is stored |
| `SettingsEndpointTests.A_save_replaces_a_row_that_is_not_used` | a save of the values in force over a row that breaks the rule stores a second row, and the route of the settings shows no refusal |
| `SettingsEndpointTests.The_origin_rule_holds_for_the_settings_route` | a save with the origin of the panel stores a row, and one with a foreign origin gets 403 and stores none |
| `NightRunLimitTests.The_floor_holds_without_values` | without values of the night roles the limit is the lower bound of 30 minutes |
| `NightRunLimitTests.A_longer_time_limit_of_a_night_role_wins` | the limit is 60 minutes with a sweep of 3600 seconds and a triage of 1200, and 120 minutes once the triage has 7200 |
| `NightRunLimitTests.A_shorter_time_limit_leaves_the_floor` | with 60 seconds for both the limit stays 30 minutes |
| `SettingsEndpointTests.A_raised_time_limit_keeps_a_night_from_reading_as_interrupted` | a night without an outcome whose window ended an hour ago is interrupted, and no longer once a row gives the sweep 7200 seconds. `/api/now`, `/api/agents`, `/api/tasks/{key}` and `/api/runs/{id}` then answer 200, the last two for a stored task and its run |
| `RoleWordsTests.Every_run_kind_has_the_role_word_of_its_agent_role` | the word that the pages give a run kind is the stored word of its agent role |
| `AgentDocumentEndpointTests.A_kept_document_is_served_with_its_pictures` | the document route answers the text and the name of the picture, and the picture route the bytes as `image/png` with `nosniff` and `Cross-Origin-Resource-Policy: same-origin` |
| `AgentDocumentEndpointTests.A_document_that_was_not_kept_is_not_served` | both routes answer 404 for a run whose `document` is null or `linked`, although the copy is there, and the 404 of the picture route carries the resource policy |
| `AgentDocumentEndpointTests.Only_a_picture_name_is_served` | another ending, upper case, the text, the record and two encoded ways out of the folder get 404 with the resource policy |
| `AgentDocumentEndpointTests.A_file_that_is_no_picture_is_not_served` | a text file under the name of a picture gets 404 with the resource policy, and so does a link to a PNG outside the copy |
| `AgentDocumentEndpointTests.A_run_that_does_not_exist_is_not_found` | a word that is no run id and a run id without a row get 404 on both routes, on the picture route with the resource policy |
| `AgentDocumentEndpointTests.The_handoff_folder_is_never_served` | a run whose files stand only under `handoff` gets 404 on both routes, on the picture route with the resource policy |
| `ConversationNotesTests.A_run_without_a_document_gives_no_note` | two notes of CADE and a run without a document give the two notes alone |
| `ConversationNotesTests.A_note_of_an_agent_stands_before_the_first_later_note` | the note of an agent has the time at which its run ended and stands before the first later note of CADE, or at the end |
| `ConversationNotesTests.The_order_of_the_other_notes_is_kept` | two notes of CADE whose times run backwards keep their order, behind the note of the agent |

The tests of the host, `CommandEndpointTests`, `TimelineAnswerTests`, `AgentDocumentEndpointTests`,
`RepositoriesEndpointTests`, `ItemActionEndpointTests`, `SettingsEndpointTests` and the last of the
`StatisticsAnswerTests` in the table start a panel through `PanelFixture` in `tests/Cade.Tests/Support/Panel/` on a free
port with a trial database. The other `StatisticsAnswerTests` call `StatisticsEndpoints.StatisticsAsync` on a trial
database with a `FixedClock`, because the panel runs on the clock of the system. All of them need `cade-postgres` and
carry the Postgres trait. `CommandOfferTests`, `ItemOfferTests`, `ConversationNotesTests`, `RoleWordsTests` and
`NightRunLimitTests` need no database. The fixture passes `urls` and `preferHostingUrls` that would move the listener,
so every test with it depends on `PreferHostingUrls(false)`. The fixture names no broker, so no test of the panel draws
a live run. No test covers an answer that has started or a request that the browser ends, which would need a route made
for the test.

The client has no tests. CI builds it, see [Testing](testing.md#the-client-of-the-panel).
